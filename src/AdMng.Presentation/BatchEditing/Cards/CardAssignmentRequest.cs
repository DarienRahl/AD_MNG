using AdMng.Core.Ldap;
using AdMng.Core.Model;

namespace AdMng.Presentation.BatchEditing.Cards;

/// <summary>
/// What the card window opens with (design note docs/dev/phase3-card-assignment.md D1, D3): the selected users and
/// inetOrgPersons in the order the list shows them, and how many selected objects of other kinds were left out (the window
/// says so in a note).
/// </summary>
/// <param name="DistinguishedNames">The people, in list order (the walk visits them in this order).</param>
/// <remarks>The DNs are directory data: <see cref="ToString"/> names the counts only (rule 2 of the note's section 3).</remarks>
public sealed record CardAssignmentRequest(IReadOnlyList<string> DistinguishedNames)
{
    /// <summary>Selected objects of other kinds, left out of the walk.</summary>
    public int LeftOut { get; init; }

    /// <summary>
    /// <em>Assign a new card…</em> of <em>Find card owner</em> (docs/dev/phase3-card-lookup.md L9): <em>Also people who already
    /// have a card</em> is on for this window only – without it the walk would skip the person (D3) – and the new card replaces
    /// the old one (D10). The setting itself is not changed.
    /// </summary>
    public bool Reissue { get; init; }

    /// <summary>At least one person: the command is enabled only then (D1).</summary>
    public bool HasPeople => DistinguishedNames.Count > 0;

    /// <summary>The kinds the walk takes in v1: users and inetOrgPersons (section 7, question 6).</summary>
    public static bool IsCardKind(ObjectKind kind) => kind is ObjectKind.User or ObjectKind.InetOrgPerson;

    /// <summary>
    /// The request for a selection given in list order (the Shell sorts the selected rows by their index in the list, D3):
    /// the users and inetOrgPersons, each DN once, and the count of the others.
    /// </summary>
    public static CardAssignmentRequest From(IEnumerable<(string DistinguishedName, ObjectKind Kind)> selectedInListOrder)
    {
        ArgumentNullException.ThrowIfNull(selectedInListOrder);
        var people = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var leftOut = 0;
        foreach (var (dn, kind) in selectedInListOrder)
        {
            if (!IsCardKind(kind))
            {
                leftOut++;
            }
            else if (!string.IsNullOrWhiteSpace(dn) && seen.Add(DistinguishedName.KeyOf(dn)))
            {
                people.Add(dn);
            }
        }

        return new CardAssignmentRequest(people) { LeftOut = leftOut };
    }

    /// <summary>The counts only.</summary>
    public override string ToString() => $"CardAssignmentRequest {{ People = {DistinguishedNames.Count}, LeftOut = {LeftOut}, Reissue = {Reissue} }}";
}
