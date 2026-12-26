using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch.Creation;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.PrivilegedAccess;
using AdMng.Core.Schema;
using AdMng.Core.Security;

namespace AdMng.Core.Batch.Copying;

/// <summary>
/// The default <see cref="IUserCopyReader"/>: one base read of the template (the fixed attributes and the schema-marked
/// candidates), the ranged <c>memberOf</c>, the groups in batches and the primary group and Domain Users by SID. Stateless.
/// </summary>
/// <param name="time">The clock that tells a past expiry date from a future one.</param>
public sealed class UserCopyReader(TimeProvider time) : IUserCopyReader
{
    private static readonly string[] FixedAttributes =
    [
        Attr.ObjectClass, Attr.Cn, Attr.Name, Attr.SamAccountName, Attr.UserPrincipalName, Attr.SamAccountType, Attr.ObjectSid,
        Attr.UserAccountControl, Attr.AccountExpires, Attr.LogonHours, Attr.AdminCount, Attr.Manager, Attr.PrimaryGroupId,
        Attr.NtSecurityDescriptor,
    ];

    private static readonly string[] GroupAttributes = [Attr.Name, Attr.SamAccountName, Attr.ObjectSid, Attr.GroupType, Attr.AdminCount];

    private readonly TimeProvider _time = time ?? throw new ArgumentNullException(nameof(time));

    public async Task<UserCopyTemplate> ReadAsync(IDirectoryReader reader, string templateDn, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentException.ThrowIfNullOrWhiteSpace(templateDn);
        var schema = reader.Schema;
        if (schema.Attributes.Count == 0)
        {
            return Unusable(templateDn, UserCopyIssueCodes.SchemaNotLoaded, "The schema is not loaded: the copied attributes are unknown.");
        }

        var requested = FixedAttributes.Concat(UserCopyPolicy.AttributesToRead(schema)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var entry = await reader.GetAsync(templateDn, requested, cancellationToken).ConfigureAwait(false);
        if (entry is null)
        {
            return Unusable(templateDn, UserCopyIssueCodes.TemplateNotFound, "The template does not exist.");
        }

        var uac = (UserAccountControl)(entry.GetInt32(Attr.UserAccountControl) ?? 0);
        if (!IsPerson(entry, uac))
        {
            return Unusable(entry.DistinguishedName, UserCopyIssueCodes.TemplateKindNotSupported, "Only a user or inetOrgPerson can be copied.");
        }

        var issues = new List<ValidationIssue>();
        var kind = entry.Kind;
        var (attributes, skipped) = await ReadAttributesAsync(reader, entry, kind, cancellationToken).ConfigureAwait(false);

        var forbidden = PasswordChangeRights.IsForbidden(entry.GetBytes(Attr.NtSecurityDescriptor));
        if (forbidden is null)
        {
            issues.Add(Warning(UserCopyIssueCodes.PermissionsNotReadable, "The permissions of the template cannot be read."));
        }

        var flags = new UserCopyFlags(
            Disabled: uac.HasFlag(UserAccountControl.AccountDisable),
            PasswordNeverExpires: uac.HasFlag(UserAccountControl.DontExpirePassword),
            CannotChangePassword: forbidden == true,
            SmartCardRequired: uac.HasFlag(UserAccountControl.SmartcardRequired),
            NotDelegated: uac.HasFlag(UserAccountControl.NotDelegated));
        var refused = uac & UserCopyPolicy.RefusedFlags;
        issues.AddRange(Names(refused).Select(name => Info(UserCopyIssueCodes.FlagNotCopied, "An account option is not copied.", name)));

        DateTimeOffset? expires = null;
        DateTimeOffset? expired = null;
        if (AdConvert.FromFileTime(entry.GetString(Attr.AccountExpires)) is { } date)
        {
            if (date > _time.GetUtcNow())
            {
                expires = date;
            }
            else
            {
                expired = date;
                issues.Add(Info(UserCopyIssueCodes.TemplateExpired, "The template has expired: the date is not copied."));
            }
        }

        if (entry.GetInt32(Attr.AdminCount) == 1)
        {
            issues.Add(Warning(UserCopyIssueCodes.TemplateAdminCount, "The template is protected by AdminSDHolder."));
        }

        var memberships = await ReadGroupsAsync(reader, entry, issues, cancellationToken).ConfigureAwait(false);
        return new UserCopyTemplate
        {
            DistinguishedName = entry.DistinguishedName,
            Kind = kind,
            Name = entry.GetString(Attr.Cn) ?? entry.Dn.Name,
            SamAccountName = entry.GetString(Attr.SamAccountName) ?? string.Empty,
            UserPrincipalName = entry.GetString(Attr.UserPrincipalName),
            Attributes = attributes,
            Skipped = skipped,
            Flags = flags,
            RefusedFlags = refused,
            PermissionsReadable = forbidden is not null,
            ExpiresAt = expires,
            ExpiredAt = expired,
            Groups = memberships.Groups,
            PrimaryGroup = memberships.Primary,
            DomainUsersDn = memberships.DomainUsersDn,
            IsDomainUsersMember = memberships.IsDomainUsersMember,
            Issues = issues,
        };
    }

    /// <summary>A user or inetOrgPerson: no computer, contact, managed service account or trust account.</summary>
    private static bool IsPerson(DirectoryObject entry, UserAccountControl uac) =>
        entry.Kind is ObjectKind.User or ObjectKind.InetOrgPerson
        && (entry.GetInt32(Attr.SamAccountType) ?? SamAccountType.UserObject) == SamAccountType.UserObject
        && (uac & (UserAccountControl.InterdomainTrustAccount | UserAccountControl.WorkstationTrustAccount | UserAccountControl.ServerTrustAccount)) == 0;

    private static async Task<(IReadOnlyList<UserCopyAttribute> Attributes, IReadOnlyList<UserCopySkipped> Skipped)> ReadAttributesAsync(
        IDirectoryReader reader, DirectoryObject entry, ObjectKind kind, CancellationToken cancellationToken)
    {
        var schema = reader.Schema;
        var allowed = new HashSet<string>(schema.GetAllowedAttributes(CreationNames.ClassChainOf(kind)), StringComparer.OrdinalIgnoreCase);
        var self = entry.DistinguishedName;
        var attributes = new List<UserCopyAttribute>();
        var skipped = new List<UserCopySkipped>();
        var marked = schema.Attributes
            .Where(a => a.IsCopiedOnDuplicate && !UserCopyPolicy.IsHandled(a.LdapName))
            .OrderBy(a => a.LdapName, StringComparer.OrdinalIgnoreCase);
        foreach (var definition in marked)
        {
            var name = definition.LdapName;
            if (!entry.TryGet(name, out var held))
            {
                // Absent on the template, or never requested (secret or binary).
                continue;
            }

            if (UserCopyPolicy.Judge(definition, allowed, schema) is { } reason)
            {
                skipped.Add(new UserCopySkipped(name, reason));
                continue;
            }

            IReadOnlyList<string> values;
            if (held.Name.Contains(";range=", StringComparison.OrdinalIgnoreCase))
            {
                var all = new List<string>();
                await foreach (var value in reader.GetAllValuesAsync(self, name, cancellationToken).ConfigureAwait(false))
                {
                    all.Add(value);
                }

                values = all;
            }
            else
            {
                values = PipelineValues.Read(entry, name);
            }

            // A value that points at the template itself (assistant, manager) would point at the new account's template.
            if (definition.Syntax == AttributeSyntax.DistinguishedName)
            {
                values = [.. values.Where(v => !Ldap.DistinguishedName.AreEqual(v, self))];
            }

            if (values.Count > 0)
            {
                attributes.Add(new UserCopyAttribute(name, values));
            }
        }

        return (attributes, skipped);
    }

    private static async Task<Memberships> ReadGroupsAsync(
        IDirectoryReader reader, DirectoryObject template, List<ValidationIssue> issues, CancellationToken cancellationToken)
    {
        var memberOf = new List<string>();
        await foreach (var dn in reader.GetAllValuesAsync(template.DistinguishedName, Attr.MemberOf, cancellationToken).ConfigureAwait(false))
        {
            memberOf.Add(dn);
        }

        var domainSid = template.ObjectSid is { } sid && sid.LastIndexOf('-') is var dash and > 0 ? sid[..dash] : null;
        var primaryRid = template.GetInt64(Attr.PrimaryGroupId) is { } rid and > 0 and <= uint.MaxValue ? (uint?)rid : null;
        var domainUsers = domainSid is null ? null : await FindBySidAsync(reader, domainSid, WellKnownRids.DomainUsers, cancellationToken).ConfigureAwait(false);
        var primary = primaryRid == WellKnownRids.DomainUsers
            ? domainUsers
            : domainSid is null || primaryRid is not { } other
                ? null
                : await FindBySidAsync(reader, domainSid, other, cancellationToken).ConfigureAwait(false);
        if (primary is null)
        {
            issues.Add(Warning(UserCopyIssueCodes.PrimaryGroupNotRead, "The primary group of the template cannot be read."));
        }

        var isMember = domainUsers is not null && memberOf.Any(m => Ldap.DistinguishedName.AreEqual(m, domainUsers.DistinguishedName));
        var wanted = memberOf
            .Where(m => !IsSame(m, domainUsers?.DistinguishedName) && !IsSame(m, primary?.DistinguishedName))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var groups = new List<UserCopyGroup>();
        foreach (var chunk in wanted.Chunk(DistinguishedNameBatch.Size))
        {
            await foreach (var group in reader.SearchAsync(DistinguishedNameBatch.Search(reader, chunk, GroupAttributes), cancellationToken).ConfigureAwait(false))
            {
                groups.Add(ToGroup(group, domainSid, isPrimary: false));
            }
        }

        var missing = wanted.Count - groups.Count;
        if (missing > 0)
        {
            issues.Add(Warning(UserCopyIssueCodes.GroupNotRead, "Groups of the template cannot be read.", missing.ToString(CultureInfo.InvariantCulture)));
        }

        groups.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));
        return new Memberships(
            groups,
            primary is null ? null : primary with { IsPrimary = true },
            domainUsers?.DistinguishedName,
            isMember);
    }

    private static async Task<UserCopyGroup?> FindBySidAsync(IDirectoryReader reader, string domainSid, uint rid, CancellationToken cancellationToken)
    {
        var search = new DirectorySearch
        {
            BaseDn = reader.Info.DefaultNamingContext,
            Scope = SearchScope.Subtree,
            Filter = LdapFilter.EqualBinary(Attr.ObjectSid, AdConvert.SidToBytes(string.Create(CultureInfo.InvariantCulture, $"{domainSid}-{rid}"))),
            Attributes = GroupAttributes,
        };
        await foreach (var group in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
        {
            return ToGroup(group, domainSid, isPrimary: false);
        }

        return null;
    }

    private static UserCopyGroup ToGroup(DirectoryObject entry, string? domainSid, bool isPrimary)
    {
        var sam = entry.GetString(Attr.SamAccountName);
        var sid = entry.ObjectSid;
        return new UserCopyGroup
        {
            DistinguishedName = entry.DistinguishedName,
            Name = sam ?? entry.Dn.Name,
            Sid = sid,
            IsPrivileged = PrivilegedGroupCatalog.Match(sid, sam, domainSid, rootDomainSid: null) is not null || entry.GetInt32(Attr.AdminCount) == 1,
            IsPrimary = isPrimary,
        };
    }

    private static bool IsSame(string dn, string? other) => other is not null && Ldap.DistinguishedName.AreEqual(dn, other);

    /// <summary>The Windows names (<c>ADS_UF_*</c> without the prefix) of the refused account options that are set.</summary>
    private static IEnumerable<string> Names(UserAccountControl flags) =>
        new (UserAccountControl Flag, string Name)[]
        {
            (UserAccountControl.Script, "SCRIPT"),
            (UserAccountControl.HomeDirRequired, "HOMEDIR_REQUIRED"),
            (UserAccountControl.PasswordNotRequired, "PASSWD_NOTREQD"),
            (UserAccountControl.EncryptedTextPasswordAllowed, "ENCRYPTED_TEXT_PWD_ALLOWED"),
            (UserAccountControl.MnsLogonAccount, "MNS_LOGON_ACCOUNT"),
            (UserAccountControl.TrustedForDelegation, "TRUSTED_FOR_DELEGATION"),
            (UserAccountControl.UseDesKeyOnly, "USE_DES_KEY_ONLY"),
            (UserAccountControl.DontRequirePreauth, "DONT_REQ_PREAUTH"),
            (UserAccountControl.TrustedToAuthForDelegation, "TRUSTED_TO_AUTH_FOR_DELEGATION"),
        }
        .Where(f => flags.HasFlag(f.Flag))
        .Select(f => f.Name);

    private static UserCopyTemplate Unusable(string dn, string code, string message) => new()
    {
        DistinguishedName = dn,
        Issues = [new ValidationIssue(IssueSeverity.Error, code, message)],
    };

    private static ValidationIssue Warning(string code, string message, params string[] arguments) =>
        new(IssueSeverity.Warning, code, message) { Arguments = arguments };

    private static ValidationIssue Info(string code, string message, params string[] arguments) =>
        new(IssueSeverity.Info, code, message) { Arguments = arguments };

    private sealed record Memberships(IReadOnlyList<UserCopyGroup> Groups, UserCopyGroup? Primary, string? DomainUsersDn, bool IsDomainUsersMember)
    {
        public override string ToString() => $"Memberships ({Groups.Count} groups)";
    }
}
