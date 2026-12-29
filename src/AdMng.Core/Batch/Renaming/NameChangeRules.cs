using AdMng.Core.Batch.Creation;
using AdMng.Core.Model;
using AdMng.Core.Schema;

namespace AdMng.Core.Batch.Renaming;

/// <summary>
/// The naming part of an F3 profile compiled for a surname change (docs/dev/p3-wizards.md 3): rules with a counter or a
/// sheet column are not used (nor a rule that depends on one).
/// </summary>
public sealed class NameChangeRules
{
    private NameChangeRules(BulkCreateRules rules, CreationPatternSet patterns, IReadOnlyList<string> referenced, DateTimeOffset now)
    {
        Rules = rules;
        Patterns = patterns;
        ReferencedAttributes = referenced;
        Now = now;
    }

    public BulkCreateRules Rules { get; }

    /// <summary>The attributes the rules name: <see cref="NameChangeReader"/> reads them (never a secret or binary one).</summary>
    public IReadOnlyList<string> ReferencedAttributes { get; }

    internal CreationPatternSet Patterns { get; }

    /// <summary>The time of <c>{$date:…}</c>.</summary>
    internal DateTimeOffset Now { get; }

    public static NameChangeRules Compile(BulkCreateRules rules, ObjectKind kind, ISchemaCatalog schema, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(schema);
        // No sheet: a column token has no column and its rule cannot render.
        var patterns = CreationPatternSet.Compile(rules.Attributes, new PatternScope(kind, [], [], schema));
        var referenced = rules.Attributes
            .SelectMany(r => patterns.DirectReferences(r.Attribute.Trim()))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(a => !SecretAttributes.IsSecret(a, schema) && !schema.IsBinary(a))
            .ToList();
        return new NameChangeRules(rules, patterns, referenced, now);
    }

    /// <summary>The rule of the attribute renders and needs no counter.</summary>
    internal bool CanUse(string attribute) =>
        Patterns.HasRule(attribute)
        && Patterns.CanRender(attribute)
        && !Patterns.CounterAttributes.Contains(attribute, StringComparer.OrdinalIgnoreCase)
        && Patterns.DependsOn(attribute).All(d => !Patterns.HasRule(d) || Patterns.CanRender(d));

    public override string ToString() => $"Name change rules ({Patterns.EvaluationOrder.Count} rules)";
}
