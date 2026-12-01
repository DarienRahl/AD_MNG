namespace AdMng.Core.Schema;

/// <summary>Why <see cref="ValueRules.Validate"/> rejected a value.</summary>
public enum ValueRuleError
{
    None,

    /// <summary>An empty value.</summary>
    Empty,

    /// <summary>A character the syntax does not allow (<see cref="ValueRuleResult.CharacterIndex"/>).</summary>
    InvalidCharacter,

    /// <summary>Longer than <c>rangeUpper</c> (<see cref="ValueRuleResult.Limit"/>).</summary>
    TooLong,

    /// <summary>Shorter than <c>rangeLower</c> (<see cref="ValueRuleResult.Limit"/>).</summary>
    TooShort,
}

/// <summary>The result of <see cref="ValueRules.Validate"/>; it carries counts and a position, never the value.</summary>
/// <param name="Error">What is wrong, or <see cref="ValueRuleError.None"/>.</param>
/// <param name="Length">The value's length in characters.</param>
/// <param name="Limit">The range bound that was crossed (0 when none).</param>
/// <param name="CharacterIndex">The position of the first character not allowed (-1 when none).</param>
public readonly record struct ValueRuleResult(ValueRuleError Error, int Length, long Limit = 0, int CharacterIndex = -1)
{
    public bool IsValid => Error == ValueRuleError.None;
}

/// <summary>
/// The strict character and length rules of one string value against its attribute (design note
/// docs/dev/phase3-card-assignment.md D11). The card walk and the value planner both call it, so they cannot disagree;
/// the attribute editor shares its PrintableString set.
/// </summary>
/// <remarks>
/// PrintableString: the strict X.680 set (letters, digits, space and <c>' ( ) + , - . / : = ?</c>). NumericString: digits
/// and space. IA5String: ASCII. Unicode and the other directory strings: no control characters. Then
/// <c>rangeLower</c>/<c>rangeUpper</c> on the length. Other syntaxes have no rules here (only the length of the string
/// syntaxes is checked). <c>PlanValidation</c> keeps its looser ASCII check for PrintableString for the other planners.
/// </remarks>
public static class ValueRules
{
    /// <summary>A character of the strict X.680 PrintableString set.</summary>
    public static bool IsPrintableStringCharacter(char c) =>
        char.IsAsciiLetterOrDigit(c) || c is ' ' or '\'' or '(' or ')' or '+' or ',' or '-' or '.' or '/' or ':' or '=' or '?';

    /// <summary>Checks <paramref name="value"/> against the syntax's characters and the attribute's range.</summary>
    public static ValueRuleResult Validate(AttributeDefinition definition, string value)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(value);
        if (value.Length == 0)
        {
            return new ValueRuleResult(ValueRuleError.Empty, 0);
        }

        Func<char, bool>? allowed = definition.Syntax switch
        {
            AttributeSyntax.PrintableString => IsPrintableStringCharacter,
            AttributeSyntax.NumericString => c => char.IsAsciiDigit(c) || c == ' ',
            AttributeSyntax.IA5String => char.IsAscii,
            AttributeSyntax.UnicodeString or AttributeSyntax.CaseIgnoreString or AttributeSyntax.CaseExactString => c => !char.IsControl(c),
            _ => null,
        };
        if (allowed is null)
        {
            return new ValueRuleResult(ValueRuleError.None, value.Length);
        }

        for (var i = 0; i < value.Length; i++)
        {
            if (!allowed(value[i]))
            {
                return new ValueRuleResult(ValueRuleError.InvalidCharacter, value.Length, CharacterIndex: i);
            }
        }

        if (definition.RangeUpper is { } upper && value.Length > upper)
        {
            return new ValueRuleResult(ValueRuleError.TooLong, value.Length, upper);
        }

        if (definition.RangeLower is { } lower && value.Length < lower)
        {
            return new ValueRuleResult(ValueRuleError.TooShort, value.Length, lower);
        }

        return new ValueRuleResult(ValueRuleError.None, value.Length);
    }
}
