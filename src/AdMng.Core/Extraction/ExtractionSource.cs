using AdMng.Core.Directory;
using AdMng.Core.Ldap;

namespace AdMng.Core.Extraction;

/// <summary>
/// Where a value extraction takes its objects from: a search (<see cref="Query"/>), the members of a group
/// (<see cref="GroupMembers"/>) or a list of objects (<see cref="Objects"/>, the selection of a list). The object types and
/// conditions of the <see cref="ExtractionRequest"/> narrow every source down. A source holds DNs, so its
/// <see cref="ToString"/> names the kind and counts only.
/// </summary>
public abstract record ExtractionSource
{
    private ExtractionSource()
    {
    }

    /// <summary>The kind of source and a count; no DN.</summary>
    public sealed override string ToString() => Description;

    private protected abstract string Description { get; }

    /// <summary>A search below a base: a container (the OU alone or with all sub-OUs), a saved view, a search result.</summary>
    /// <param name="BaseDn">The search base in the domain partition.</param>
    /// <param name="Scope">The objects of the container itself (<see cref="SearchScope.OneLevel"/>) or of the whole subtree.</param>
    public sealed record Query(string BaseDn, SearchScope Scope) : ExtractionSource
    {
        private protected override string Description => $"ExtractionSource.Query({Scope})";
    }

    /// <summary>The members of a group, found with <see cref="GroupMemberFilter"/> (members of other domains are not found).</summary>
    /// <param name="GroupDn">The group.</param>
    /// <param name="Nested">Members of nested groups too (the default of the program).</param>
    public sealed record GroupMembers(string GroupDn, bool Nested = true) : ExtractionSource
    {
        private protected override string Description => Nested ? "ExtractionSource.GroupMembers(nested)" : "ExtractionSource.GroupMembers(direct)";
    }

    /// <summary>
    /// A list of objects, in its order (the order of the result). An object that is gone, outside the domain partition or of
    /// another type than asked for is left out; the caller counts it as not included
    /// (<see cref="DistinguishedNames"/> count minus the objects read).
    /// </summary>
    public sealed record Objects : ExtractionSource
    {
        /// <param name="distinguishedNames">The objects. A name listed twice counts once.</param>
        public Objects(IEnumerable<string> distinguishedNames)
        {
            ArgumentNullException.ThrowIfNull(distinguishedNames);
            DistinguishedNames = [.. distinguishedNames.DistinctBy(DistinguishedName.KeyOf, StringComparer.Ordinal)];
        }

        /// <summary>The objects asked for, without repetitions, in the order given.</summary>
        public IReadOnlyList<string> DistinguishedNames { get; }

        private protected override string Description => $"ExtractionSource.Objects({DistinguishedNames.Count})";
    }
}
