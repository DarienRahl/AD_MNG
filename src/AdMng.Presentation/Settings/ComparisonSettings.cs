using AdMng.Core.Comparison;
using AdMng.Core.Model;
using AdMng.Presentation.Comparison;

namespace AdMng.Presentation.Settings;

/// <summary>
/// What the comparison windows remember: of two objects (design note docs/dev/multi-window.md 8.3) the "Dopasuj według"
/// rule per object kind and the three switches, of two OUs (docs/dev/p4-compare.md 3.5) the scope and the checked
/// attributes. Names of rules, switches and attributes only - never DNs or values (rule 1).
/// </summary>
public sealed class ComparisonSettings
{
    /// <summary>The rule last chosen per object kind (missing: automatic).</summary>
    public Dictionary<ObjectKind, ObjectMatchRule> Rules { get; set; } = [];

    /// <summary>"Tylko różnice" (default on).</summary>
    public bool OnlyDifferences { get; set; } = true;

    /// <summary>"Pokaż atrybuty zmienne i identyfikujące" (default off).</summary>
    public bool ShowVolatile { get; set; }

    /// <summary>"Porównuj adresy bez domeny" (default on).</summary>
    public bool CompareAddressesWithoutDomain { get; set; } = true;

    /// <summary>"Include sub-OUs" of the comparison of two OUs (default on).</summary>
    public bool OuSubtree { get; set; } = true;

    /// <summary>
    /// The attributes checked for the comparison of two OUs, by LDAP name (default: the defaults of
    /// <see cref="OuComparisonAttributes"/>; none checked is a choice and stays).
    /// </summary>
    public List<string> OuAttributes { get; set; } = [.. OuComparisonAttributes.Defaults];

    /// <summary>The remembered rule for <paramref name="kind"/>, if it is one of the kind's choices; else automatic.</summary>
    public ObjectMatchRule RuleFor(ObjectKind kind) =>
        Rules.TryGetValue(kind, out var rule) && ObjectMatcher.Choices(kind).Contains(rule) ? rule : ObjectMatchRule.Automatic;

    /// <summary>Repairs a hand-edited or older settings file.</summary>
    public void Normalize()
    {
        Rules = (Rules ?? [])
            .Where(r => Enum.IsDefined(r.Key) && Enum.IsDefined(r.Value))
            .ToDictionary(r => r.Key, r => r.Value);

        // Names the checklist does not know (a hand-edited or newer file) are dropped.
        OuAttributes = [.. OuComparisonAttributes.Normalize(OuAttributes ?? [.. OuComparisonAttributes.Defaults])];
    }
}
