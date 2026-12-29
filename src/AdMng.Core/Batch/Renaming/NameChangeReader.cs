using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Model;
using AdMng.Core.Schema;

namespace AdMng.Core.Batch.Renaming;

/// <summary>
/// One base read of the account of a surname change (docs/dev/p3-wizards.md 6), with <c>proxyAddresses</c> completed when
/// the server answers it in ranges. Memory only, reads only, on the window's DC.
/// </summary>
public static class NameChangeReader
{
    private static readonly string[] FixedAttributes =
    [
        Attr.ObjectClass, Attr.Cn, Attr.Name, Attr.GivenName, Attr.Sn, Attr.Initials, Attr.DisplayName, Attr.SamAccountName,
        Attr.SamAccountType, Attr.UserPrincipalName, Attr.Mail, Attr.ProxyAddresses, Attr.UserAccountControl, Attr.AdminCount,
        Attr.ServicePrincipalName, Attr.HomeDirectory, Attr.ProfilePath, Attr.ScriptPath,
    ];

    /// <summary>
    /// The account at <paramref name="distinguishedName"/>. An account that cannot be changed (absent, not a user or
    /// inetOrgPerson) has an error issue (<see cref="NameChangeAccount.CanChange"/>), not an exception.
    /// </summary>
    /// <param name="reader">The session.</param>
    /// <param name="distinguishedName">The account.</param>
    /// <param name="extraAttributes">The attributes the naming rules name (<see cref="NameChangeRules.ReferencedAttributes"/>).</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <exception cref="DirectoryException">A read failed.</exception>
    public static async Task<NameChangeAccount> ReadAsync(
        IDirectoryReader reader, string distinguishedName, IReadOnlyList<string> extraAttributes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentException.ThrowIfNullOrWhiteSpace(distinguishedName);
        ArgumentNullException.ThrowIfNull(extraAttributes);
        var extra = extraAttributes
            .Where(a => !SecretAttributes.IsSecret(a, reader.Schema) && !reader.Schema.IsBinary(a))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var requested = FixedAttributes.Concat(extra).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var entry = await reader.GetAsync(distinguishedName, requested, cancellationToken).ConfigureAwait(false);
        if (entry is null)
        {
            return new NameChangeAccount
            {
                DistinguishedName = distinguishedName,
                Issues = [new ValidationIssue(IssueSeverity.Error, IssueCodes.NotFound, "The account does not exist.")],
            };
        }

        var control = (UserAccountControl)(entry.GetInt32(Attr.UserAccountControl) ?? 0);
        var proxy = entry.GetStrings(Attr.ProxyAddresses);
        if (entry.TryGet(Attr.ProxyAddresses, out var values) && values.Name.Contains(";range=", StringComparison.OrdinalIgnoreCase))
        {
            var all = new List<string>();
            await foreach (var value in reader.GetAllValuesAsync(entry.DistinguishedName, Attr.ProxyAddresses, cancellationToken).ConfigureAwait(false))
            {
                all.Add(value);
            }

            proxy = all;
        }

        return new NameChangeAccount
        {
            DistinguishedName = entry.DistinguishedName,
            Kind = entry.Kind,
            Name = entry.GetString(Attr.Cn) ?? entry.Dn.Name,
            GivenName = entry.GetString(Attr.GivenName),
            Surname = entry.GetString(Attr.Sn),
            Initials = entry.GetString(Attr.Initials),
            DisplayName = entry.GetString(Attr.DisplayName),
            SamAccountName = entry.GetString(Attr.SamAccountName),
            UserPrincipalName = entry.GetString(Attr.UserPrincipalName),
            Mail = entry.GetString(Attr.Mail),
            ProxyAddresses = proxy,
            AccountControl = control,
            IsAdminProtected = entry.GetInt32(Attr.AdminCount) == 1,
            HasServicePrincipalName = entry.Has(Attr.ServicePrincipalName),
            HomeDirectory = entry.GetString(Attr.HomeDirectory),
            ProfilePath = entry.GetString(Attr.ProfilePath),
            ScriptPath = entry.GetString(Attr.ScriptPath),
            RuleValues = extra.ToDictionary(a => a, entry.GetStrings, StringComparer.OrdinalIgnoreCase),
            Issues = IsPerson(entry, control)
                ? []
                : [new ValidationIssue(IssueSeverity.Error, IssueCodes.NotApplicable, "Only the name of a user or inetOrgPerson can be changed.")],
        };
    }

    /// <summary>A user or inetOrgPerson: no computer, contact, managed service account or trust account.</summary>
    private static bool IsPerson(DirectoryObject entry, UserAccountControl control) =>
        entry.Kind is ObjectKind.User or ObjectKind.InetOrgPerson
        && (entry.GetInt32(Attr.SamAccountType) ?? SamAccountType.UserObject) == SamAccountType.UserObject
        && (control & (UserAccountControl.InterdomainTrustAccount | UserAccountControl.WorkstationTrustAccount
            | UserAccountControl.ServerTrustAccount)) == 0;
}
