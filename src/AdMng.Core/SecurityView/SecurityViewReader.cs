using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.PrivilegedAccess;
using AdMng.Core.Security;

namespace AdMng.Core.SecurityView;

/// <summary>
/// Reads the permissions of one object (docs/dev/p5-security-view.md): the owner and the DACL (the SACL is never asked for),
/// the meaning of the object types and the state of the managed settings, all on the session's DC. It only reads and keeps
/// nothing. The names of the principals (<see cref="PrincipalNameResolver"/>) and the sources of the inherited entries
/// (<see cref="InheritanceSourceFinder"/>) are separate reads, so that the list does not wait for them.
/// </summary>
public sealed class SecurityViewReader
{
    private const int PageSize = 500;

    private const SecurityDescriptorRights Parts = SecurityDescriptorRights.Owner | SecurityDescriptorRights.Dacl;

    private static readonly string[] Attributes = [Attr.ObjectClass, Attr.Name, Attr.NtSecurityDescriptor];

    private readonly IDirectoryReader _reader;

    public SecurityViewReader(IDirectoryReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _reader = reader;
    }

    /// <summary>
    /// Reads one object. A missing, unreadable or malformed descriptor is a <see cref="SecurityViewReading.Status"/>, not an
    /// exception; a failure of the connection or of a search is thrown.
    /// </summary>
    public async Task<SecurityViewReading> ReadAsync(string distinguishedName, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(distinguishedName);
        var found = await DaclReads.GetAsync(_reader, distinguishedName, Attributes, Parts, cancellationToken).ConfigureAwait(false);
        if (found is null)
        {
            return new SecurityViewReading
            {
                Status = SecurityViewStatus.NotFound,
                DistinguishedName = distinguishedName,
                Name = DistinguishedName.TryParse(distinguishedName, out var asked) && !asked.IsRoot ? asked.Name : distinguishedName,
            };
        }

        var reading = new SecurityViewReading
        {
            Status = SecurityViewStatus.Read,
            DistinguishedName = found.DistinguishedName,
            Name = found.Name,
            Kind = found.Kind,
        };
        if (found.GetBytes(Attr.NtSecurityDescriptor) is not { } descriptor)
        {
            return reading with { Status = SecurityViewStatus.NotReadable };
        }

        if (!SecurityDescriptorSummary.TryParse(descriptor, out var summary))
        {
            return reading with { Status = SecurityViewStatus.Malformed };
        }

        reading = reading with
        {
            OwnerSid = summary!.Owner,
            OwnerRisk = PermissionRiskRules.Owner(summary.Owner),
            IsProtected = DaclEditor.IsProtected(descriptor),
        };
        if (!summary.HasDacl)
        {
            return reading with { Status = SecurityViewStatus.NoDacl };
        }

        var types = await AclObjectTypes.ReadAsync(_reader, PageSize, cancellationToken).ConfigureAwait(false);
        var options = await new PermissionOptionReader(_reader).ReadAsync(found.DistinguishedName, cancellationToken).ConfigureAwait(false);
        var domainSid = await ReadDomainSidAsync(cancellationToken).ConfigureAwait(false);
        var head = PermissionOptionRules.IsPartitionHead(_reader.Info, found.DistinguishedName, found.Kind);
        return reading with
        {
            ObjectTypes = types,
            Options = options,
            DomainSid = domainSid,
            Entries =
            [
                .. summary.Aces.Select((ace, position) => new PermissionEntry
                {
                    Position = position,
                    Ace = ace,
                    Scope = PermissionScope.Of(ace),
                    Risk = PermissionRiskRules.Evaluate(ace, types),
                    Settings = ManagedSettingRules.Evaluate(ace, found.Kind, head, options.ManagerSid),
                }),
            ],
        };
    }

    private async Task<string?> ReadDomainSidAsync(CancellationToken cancellationToken)
    {
        var head = await _reader.GetAsync(_reader.Info.DefaultNamingContext, [Attr.ObjectSid], cancellationToken).ConfigureAwait(false);
        return head?.ObjectSid;
    }
}
