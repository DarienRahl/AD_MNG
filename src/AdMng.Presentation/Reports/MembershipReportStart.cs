using AdMng.Core.Extraction;
using AdMng.Core.Model;
using AdMng.Core.PasteList;

namespace AdMng.Presentation.Reports;

/// <summary>
/// How the <em>effective membership</em> window is opened: with the users of a list selection, or with no account. The DNs
/// live only here and in the window.
/// </summary>
public sealed record MembershipReportStart
{
    private MembershipReportStart(IReadOnlyList<string> selection, int leftOut)
    {
        Selection = selection;
        LeftOut = leftOut;
    }

    /// <summary>The selected users and inetOrgPersons in the order of the list.</summary>
    public IReadOnlyList<string> Selection { get; }

    /// <summary>Selected objects of other kinds: they are no accounts of the report and take no place in it.</summary>
    public int LeftOut { get; }

    /// <summary>No account yet.</summary>
    public static MembershipReportStart Empty { get; } = new([], 0);

    /// <summary>The users of a selection (DN and kind, in list order); the other objects are only counted.</summary>
    public static MembershipReportStart ForSelection(IEnumerable<(string DistinguishedName, ObjectKind Kind)> selectedInListOrder)
    {
        ArgumentNullException.ThrowIfNull(selectedInListOrder);
        var users = new List<string>();
        var leftOut = 0;
        foreach (var (distinguishedName, kind) in selectedInListOrder)
        {
            if (BasketItem.TypeOf(kind) == ExtractionObjectTypes.Users)
            {
                users.Add(distinguishedName);
            }
            else
            {
                leftOut++;
            }
        }

        return new(users, leftOut);
    }

    /// <summary>Counts: no DN.</summary>
    public override string ToString() => $"MembershipReportStart({Selection.Count} users, {LeftOut} left out)";
}
