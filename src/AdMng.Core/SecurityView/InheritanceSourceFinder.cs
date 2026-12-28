using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.Security;

namespace AdMng.Core.SecurityView;

/// <summary>
/// The ancestor an inherited entry comes from. It holds directory values: memory only, and <see cref="ToString"/> shows none.
/// </summary>
/// <param name="DistinguishedName">The ancestor's DN.</param>
/// <param name="Name">The ancestor's name.</param>
public sealed record InheritanceSource(string DistinguishedName, string Name)
{
    /// <summary>The type name only.</summary>
    public override string ToString() => nameof(InheritanceSource);
}

/// <summary>
/// Finds where the inherited entries of a reading come from (docs/dev/p5-security-view.md section 3). Active Directory does
/// not store it, so the walk goes up from the parent and matches explicit inheritable entries strictly: a wrong source is
/// worse than none. Base reads of the DACL only, one per ancestor, and only when there are inherited entries. Read only.
/// </summary>
public sealed class InheritanceSourceFinder
{
    private const string InstanceType = "instanceType";

    /// <summary>instanceType bit: the object is the head of a naming context (inheritance does not cross it).</summary>
    private const int NamingContextHead = 0x1;

    /// <summary>The rights a domain controller replaces by specific ones in the copy that applies to an object.</summary>
    private const int GenericRights = DirectoryAccessMask.GenericAll | DirectoryAccessMask.GenericExecute
        | DirectoryAccessMask.GenericWrite | DirectoryAccessMask.GenericRead;

    private static readonly string[] Attributes = [Attr.Name, Attr.NtSecurityDescriptor, InstanceType];

    private readonly IDirectoryReader _reader;

    public InheritanceSourceFinder(IDirectoryReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        _reader = reader;
    }

    /// <summary>
    /// The sources by <see cref="PermissionEntry.Position"/>. An inherited entry that is not in the result has no source
    /// that can be told (for example when <em>CREATOR OWNER</em> was replaced by the creator, or an ancestor could not be
    /// read). Conditional entries get none: their conditions are not compared.
    /// </summary>
    /// <remarks>
    /// An entry that passes on (no NO_PROPAGATE) reaches a child with CONTAINER_INHERIT, except for the effective half of a
    /// split: an entry with generic rights gives the child a copy with the specific rights that does not pass on, and an
    /// inherit-only copy that keeps the generic ones. A copy without CONTAINER_INHERIT is matched only as such a half. Without
    /// that rule, the creator's copy of a <em>CREATOR OWNER</em> entry would be told to come from a higher ancestor that
    /// happens to grant the creator the same rights.
    /// </remarks>
    public async Task<IReadOnlyDictionary<int, InheritanceSource>> FindAsync(SecurityViewReading reading, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reading);
        var sources = new Dictionary<int, InheritanceSource>();
        var pending = reading.Entries.Where(e => e.IsInherited && !e.IsConditional && e.Qualifier is not null).ToList();
        if (reading.IsProtected || pending.Count == 0
            || !DistinguishedName.TryParse(reading.DistinguishedName, out var current) || IsKnownNamingContext(reading.DistinguishedName))
        {
            return sources;
        }

        var inheritedAces = reading.Entries.Where(e => e.IsInherited).Select(e => e.Ace).ToList();
        var parent = true;
        for (var ancestor = current.Parent; ancestor is { IsRoot: false } && pending.Count > 0; ancestor = ancestor.Parent, parent = false)
        {
            var dn = ancestor.ToString();
            var read = await ReadAsync(dn, cancellationToken).ConfigureAwait(false);
            if (read?.GetBytes(Attr.NtSecurityDescriptor) is not { } descriptor
                || !SecurityDescriptorSummary.TryParse(descriptor, out var summary) || !summary!.HasDacl)
            {
                break;
            }

            var inheritable = summary.Aces.Where(a => !a.IsInherited && a.IsContainerInherit).ToList();
            var source = new InheritanceSource(read.DistinguishedName, read.Name);

            // Identical inherited entries take one inheritable entry of the ancestor each, in order; the next one looks higher.
            var taken = new Dictionary<SecurityDescriptorAce, int>();
            foreach (var entry in pending.ToList())
            {
                var matches = inheritable.Count(a => Matches(a, entry.Ace, parent, inheritedAces));
                var used = taken.GetValueOrDefault(entry.Ace);
                if (used < matches)
                {
                    taken[entry.Ace] = used + 1;
                    sources.Add(entry.Position, source);
                    pending.Remove(entry);
                }
            }

            if (DaclEditor.IsProtected(descriptor)
                || (read.GetInt32(InstanceType) & NamingContextHead) == NamingContextHead
                || IsKnownNamingContext(read.DistinguishedName))
            {
                break;
            }
        }

        return sources;
    }

    private static bool Matches(
        SecurityDescriptorAce explicitAce, SecurityDescriptorAce inherited, bool parent, IReadOnlyList<SecurityDescriptorAce> inheritedAces)
    {
        if (!SameTrusteeAndTypes(explicitAce, inherited)
            || DirectoryAccessMask.Normalize(explicitAce.Mask) != DirectoryAccessMask.Normalize(inherited.Mask))
        {
            return false;
        }

        // NO_PROPAGATE: only the direct children inherit it, and their copy no longer passes on.
        if ((explicitAce.Flags & SecurityDescriptorAce.NoPropagateInheritFlag) != 0)
        {
            return parent && !inherited.IsContainerInherit;
        }

        return inherited.IsContainerInherit || IsSplit(explicitAce, inheritedAces);
    }

    /// <summary>The entry has generic rights and its inherit-only copy, which keeps them, is among the inherited entries.</summary>
    private static bool IsSplit(SecurityDescriptorAce explicitAce, IReadOnlyList<SecurityDescriptorAce> inheritedAces) =>
        (explicitAce.Mask & GenericRights) != 0
        && inheritedAces.Any(a =>
            a.IsContainerInherit && a.IsInheritOnly && a.Mask == explicitAce.Mask && SameTrusteeAndTypes(explicitAce, a));

    private static bool SameTrusteeAndTypes(SecurityDescriptorAce first, SecurityDescriptorAce second) =>
        first.Type == second.Type
        && string.Equals(first.Sid, second.Sid, StringComparison.OrdinalIgnoreCase)
        && first.ObjectType == second.ObjectType
        && first.InheritedObjectType == second.InheritedObjectType;

    private bool IsKnownNamingContext(string dn) =>
        DistinguishedName.AreEqual(dn, _reader.Info.DefaultNamingContext)
        || DistinguishedName.AreEqual(dn, _reader.Info.ConfigurationNamingContext)
        || DistinguishedName.AreEqual(dn, _reader.Info.SchemaNamingContext)
        || (_reader.Info.RootDomainNamingContext is { } root && DistinguishedName.AreEqual(dn, root));

    /// <summary>An ancestor; null when it cannot be read (the walk ends there).</summary>
    private async Task<DirectoryObject?> ReadAsync(string distinguishedName, CancellationToken cancellationToken)
    {
        try
        {
            return await DaclReads.GetAsync(_reader, distinguishedName, Attributes, cancellationToken).ConfigureAwait(false);
        }
        catch (DirectoryException ex) when (ex.Kind is DirectoryErrorKind.AccessDenied or DirectoryErrorKind.Referral)
        {
            return null;
        }
    }
}
