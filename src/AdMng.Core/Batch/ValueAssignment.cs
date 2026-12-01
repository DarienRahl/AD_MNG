using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.Schema;

namespace AdMng.Core.Batch;

/// <summary>What an assigned value does to the values the object already holds (design note docs/dev/phase3-card-assignment.md D10).</summary>
public enum ValueAssignmentKind
{
    /// <summary>The value replaces every value of the attribute (the default).</summary>
    Replace,

    /// <summary>The value is added next to the values the object holds (warned as <see cref="IssueCodes.SecondValue"/>).</summary>
    Add,

    /// <summary>The stored value <see cref="ValueAssignment.RewriteOf"/> of the same value (another format) is swapped for it.</summary>
    Rewrite,
}

/// <summary>One value for one object, found by its objectGUID (D13).</summary>
/// <param name="ObjectGuid">The object; a rename or move since it was read does not matter.</param>
/// <param name="DistinguishedName">The DN when the value was chosen (shown when the object is not found).</param>
/// <param name="Value">The value, written verbatim (no trimming).</param>
/// <param name="SourceRow">The object's row in the source, 1-based like <see cref="ObjectPlan.SourceRow"/> (the person's number in the walk).</param>
public sealed record ValueAssignment(Guid ObjectGuid, string DistinguishedName, string Value, int SourceRow)
{
    public ValueAssignmentKind Kind { get; init; } = ValueAssignmentKind.Replace;

    /// <summary><see cref="ValueAssignmentKind.Rewrite"/>: the stored value of the same value to swap.</summary>
    public string? RewriteOf { get; init; }

    /// <summary>Warning codes of the source (<see cref="Cards.CardIssueCodes"/>); each becomes a warning without arguments. Never a value.</summary>
    public IReadOnlyList<string> WarningCodes { get; init; } = [];

    /// <summary>Names the row and kind only: the value is directory data (rule 1).</summary>
    public override string ToString() => $"ValueAssignment {{ Row = {SourceRow}, Kind = {Kind} }}";
}

/// <summary>One key of a value: values with a shared <see cref="Key"/> count as the same value.</summary>
/// <param name="Key">The normalized key.</param>
/// <param name="Reading">How the value was read to give the key, e.g. <c>hex</c> or <c>decimal-reversed</c>.</param>
public sealed record ValueKey(string Key, string Reading)
{
    /// <summary>Names the reading only: a key is derived from a value (rule 1).</summary>
    public override string ToString() => $"ValueKey {{ Reading = {Reading} }}";
}

/// <summary>What counts as "the same value" for <see cref="IValueAssignmentPlanner"/>.</summary>
public interface IValueKeyer
{
    /// <summary>
    /// The keys of a value, the most natural reading first. Two values are the same when they share a key; the same
    /// <see cref="ValueKey.Reading"/> on both sides means the same format.
    /// </summary>
    IReadOnlyCollection<ValueKey> KeysOf(string value);
}

/// <summary>
/// Values are the same as the program's own value comparison takes them (<c>ValueComparers.ForMatching</c>): ordinal for
/// case-exact strings, case-insensitive otherwise – PrintableString and IA5 included, although Samba and the AD syntax
/// table match those case-exactly. The one reading is <c>exact</c>. The card walk does not use it (<c>CardUidKeyer</c>).
/// </summary>
public sealed class ExactValueKeyer : IValueKeyer
{
    /// <summary>The reading of every key.</summary>
    public const string Reading = "exact";

    /// <param name="caseSensitive">True for case-exact attributes.</param>
    public ExactValueKeyer(bool caseSensitive)
    {
        CaseSensitive = caseSensitive;
    }

    public bool CaseSensitive { get; }

    /// <summary>The keyer of an attribute's matching rule (case-sensitive for <see cref="AttributeSyntax.CaseExactString"/>).</summary>
    public static ExactValueKeyer For(AttributeDefinition? definition) => new(definition?.Syntax == AttributeSyntax.CaseExactString);

    public IReadOnlyCollection<ValueKey> KeysOf(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return [new ValueKey(CaseSensitive ? value : value.ToUpperInvariant(), Reading)];
    }
}

/// <summary>"One value per object" into a change plan (D13).</summary>
/// <param name="Attribute">The LDAP name of the attribute every value goes to.</param>
/// <param name="Assignments">The values, in source order.</param>
public sealed record ValueAssignmentRequest(string Attribute, IReadOnlyList<ValueAssignment> Assignments)
{
    /// <summary>The plan's title (the rollback plan is titled "Rollback: " + it).</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>The kinds an object may have; another kind is an <see cref="IssueCodes.InvalidValue"/> error.</summary>
    public ObjectKind[] Kinds { get; init; } = [ObjectKind.User, ObjectKind.InetOrgPerson];

    /// <summary>What counts as the same value in the domain; null = no uniqueness check.</summary>
    public IValueKeyer? Uniqueness { get; init; }

    /// <summary>The objects whose values the uniqueness check reads (an LDAP filter).</summary>
    public string UniquenessScope { get; init; } = LdapFilter.Equal(Attr.ObjectCategory, "person");

    /// <summary>Names the attribute and the count only (rule 1).</summary>
    public override string ToString() => $"ValueAssignmentRequest {{ Attribute = {Attribute}, Count = {Assignments.Count} }}";
}

/// <summary>Plans "one value per object": the card walk (D13) and, later, the spreadsheet editor of phase 3.</summary>
public interface IValueAssignmentPlanner
{
    /// <summary>
    /// Resolves every assignment by objectGUID, reads the current values live, decides per object what the value does
    /// (<see cref="ValueAssignmentKind"/>, "already holds" through the keyer) and emits each result as one
    /// <see cref="AttributeChangeKind.Replace"/> of the whole value set, so the executor sends it as a compare-and-swap.
    /// The progress callback receives the number of assignments planned so far.
    /// </summary>
    Task<ChangePlan> PlanAsync(
        IDirectorySession session,
        ValueAssignmentRequest request,
        PlanningOptions? options,
        IProgress<int>? progress,
        CancellationToken cancellationToken);
}
