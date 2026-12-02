using AdMng.Core.Schema;

namespace AdMng.Core.Cards;

/// <summary>
/// What a card attribute can hold, from its syntax (design note docs/dev/phase3-card-lookup.md T1). One function decides
/// for the picker, the readings, the candidates of <em>Find card owner</em> and the output rules (<see cref="CardFormatRules"/>).
/// </summary>
/// <remarks>
/// Unit 1 builds the text kinds; the number kinds (Integer, Large Integer) and binary data (OctetString) are added by unit 5,
/// and only those the owner's answer to question 1 needs. Until then they are <see cref="Unsupported"/>.
/// </remarks>
public enum CardAttributeKind
{
    /// <summary>No card number is searched in or written to it.</summary>
    Unsupported,

    /// <summary>Unicode, CaseIgnore, CaseExact, Printable or IA5 String: any form of the number the syntax's characters allow.</summary>
    Text,

    /// <summary>Numeric String: digits only (decimal forms).</summary>
    Digits,
}

/// <summary>Decides the <see cref="CardAttributeKind"/> of an attribute (T1).</summary>
public static class CardAttributeKinds
{
    /// <summary>The kind of <paramref name="definition"/> by its syntax.</summary>
    public static CardAttributeKind Of(AttributeDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return definition.Syntax switch
        {
            AttributeSyntax.UnicodeString or AttributeSyntax.CaseIgnoreString or AttributeSyntax.CaseExactString
                or AttributeSyntax.PrintableString or AttributeSyntax.IA5String => CardAttributeKind.Text,
            AttributeSyntax.NumericString => CardAttributeKind.Digits,
            _ => CardAttributeKind.Unsupported,
        };
    }
}
