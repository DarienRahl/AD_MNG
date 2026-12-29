using AdMng.Core.Schema;

namespace AdMng.Core.Cards;

/// <summary>Why <see cref="CardFormatRules.Fits(AttributeDefinition, CardUid, CardOutputFormat)"/> says a card does not fit.</summary>
public enum CardFormatProblem
{
    None,

    /// <summary>The attribute's kind does not take this output format (hex into a Numeric String, anything into an unsupported kind).</summary>
    KindNotAllowed,

    /// <summary>The value cannot be written in this format: longer than the fixed width, or no UID to format.</summary>
    NotFormatted,

    /// <summary>The written value breaks the syntax's characters or the length range (<see cref="CardFormatFit.Rule"/>).</summary>
    InvalidValue,
}

/// <summary>The answer of <see cref="CardFormatRules.Fits(AttributeDefinition, CardUid, CardOutputFormat)"/>; it carries no value.</summary>
/// <param name="Problem">What is wrong, or <see cref="CardFormatProblem.None"/>.</param>
/// <param name="Rule">The check of the written value for <see cref="CardFormatProblem.InvalidValue"/> (counts and a position only).</param>
public readonly record struct CardFormatFit(CardFormatProblem Problem, ValueRuleResult Rule = default)
{
    public bool IsFit => Problem == CardFormatProblem.None;
}

/// <summary>
/// Which output formats a card attribute takes, by its kind (design note docs/dev/phase3-card-lookup.md T4). Unit 1 has the
/// text kinds: a text attribute takes every format, a Numeric String decimal only (the nearest format of any other is decimal
/// in the same byte order), an unsupported kind none. Unit 5 adds the number kinds and their ranges.
/// </summary>
public static class CardFormatRules
{
    /// <summary>Whether an attribute of <paramref name="kind"/> takes <paramref name="output"/>.</summary>
    public static bool Allows(CardAttributeKind kind, CardOutputFormat output)
    {
        ArgumentNullException.ThrowIfNull(output);
        return kind switch
        {
            CardAttributeKind.Text => true,
            CardAttributeKind.Digits => output.Encoding == CardOutputEncoding.Decimal,
            _ => false,
        };
    }

    /// <summary>
    /// <paramref name="output"/> itself when <paramref name="kind"/> takes it, else the nearest format it takes (decimal in the
    /// same byte order and padding for a Numeric String); null when the kind takes no format.
    /// </summary>
    public static CardOutputFormat? Fit(CardAttributeKind kind, CardOutputFormat output)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (Allows(kind, output))
        {
            return output;
        }

        return kind == CardAttributeKind.Digits ? output with { Encoding = CardOutputEncoding.Decimal } : null;
    }

    /// <summary>
    /// Whether the card <paramref name="uid"/> written in <paramref name="output"/> fits <paramref name="definition"/>
    /// (<see cref="CardOutputEncoding.AsSent"/> needs the sent text: <see cref="CardFormatProblem.NotFormatted"/> here).
    /// </summary>
    public static CardFormatFit Fits(AttributeDefinition definition, CardUid uid, CardOutputFormat output)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(uid);
        ArgumentNullException.ThrowIfNull(output);
        if (!Allows(CardAttributeKinds.Of(definition), output))
        {
            return new CardFormatFit(CardFormatProblem.KindNotAllowed);
        }

        return output.Encoding == CardOutputEncoding.AsSent
            ? new CardFormatFit(CardFormatProblem.NotFormatted)
            : Fits(definition, uid, string.Empty, output);
    }

    /// <summary>
    /// Whether a scan written in <paramref name="output"/> fits <paramref name="definition"/>: <see cref="CardOutputEncoding.AsSent"/>
    /// writes <paramref name="sentText"/> (the line without the prefix and suffix), the other encodings format <paramref name="uid"/>.
    /// </summary>
    public static CardFormatFit Fits(AttributeDefinition definition, CardUid? uid, string sentText, CardOutputFormat output)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(sentText);
        ArgumentNullException.ThrowIfNull(output);
        if (!Allows(CardAttributeKinds.Of(definition), output))
        {
            return new CardFormatFit(CardFormatProblem.KindNotAllowed);
        }

        if (!CardUidFormatter.TryFormat(uid, sentText, output, out var value))
        {
            return new CardFormatFit(CardFormatProblem.NotFormatted);
        }

        var rule = ValueRules.Validate(definition, value);
        return rule.IsValid ? new CardFormatFit(CardFormatProblem.None, rule) : new CardFormatFit(CardFormatProblem.InvalidValue, rule);
    }
}
