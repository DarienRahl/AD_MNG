using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Model;
using AdMng.Core.Schema;
using AdMng.Presentation.Localization;

namespace AdMng.Presentation.BatchEditing.Cards;

/// <summary>
/// An attribute the card walk can write the cards to (design note docs/dev/phase3-card-assignment.md D9): its display name,
/// LDAP name, single or multi-valued and the length limit, in the group <em>Suggested</em> or <em>Other text attributes</em>.
/// </summary>
/// <param name="LdapName">The LDAP display name.</param>
/// <param name="DisplayName">The friendly, localized name.</param>
/// <param name="IsSingleValued">A card replaces the value (D10).</param>
/// <param name="MaxLength">rangeUpper, or null.</param>
/// <param name="IsSuggested">In the group <em>Suggested</em>.</param>
public sealed record CardAttributeChoice(string LdapName, string DisplayName, bool IsSingleValued, long? MaxLength, bool IsSuggested)
{
    /// <summary>"Serial number (serialNumber) · multi-valued · up to 64 characters".</summary>
    public string Text { get; init; } = LdapName;

    /// <summary><em>Suggested</em> or <em>Other text attributes</em> (the picker groups by it).</summary>
    public string GroupText { get; init; } = string.Empty;

    public override string ToString() => Text;
}

/// <summary>Builds the attribute list of the card walk from the schema (D9).</summary>
public static class CardAttributeChoices
{
    /// <summary>The suggested attributes in their order (then <c>extensionAttribute1–15</c> and <c>msDS-cloudExtensionAttribute1–20</c>).</summary>
    public static IReadOnlyList<string> Suggested { get; } =
    [
        Attr.SerialNumber,
        Attr.EmployeeNumber,
        Attr.EmployeeId,
        .. Enumerable.Range(1, 15).Select(i => "extensionAttribute" + i.ToString(CultureInfo.InvariantCulture)),
        .. Enumerable.Range(1, 20).Select(i => "msDS-cloudExtensionAttribute" + i.ToString(CultureInfo.InvariantCulture)),
    ];

    /// <summary>Identities, not card fields; and <c>description</c>, single-valued on SAM objects although multi-valued in the schema.</summary>
    private static readonly HashSet<string> Dropped = new(StringComparer.OrdinalIgnoreCase)
    {
        Attr.SamAccountName, Attr.UserPrincipalName, Attr.Mail, Attr.ProxyAddresses, Attr.DisplayName, Attr.Description,
    };

    /// <summary>The kinds the walk takes (users and inetOrgPersons): an attribute must be allowed on each of them.</summary>
    private static readonly ObjectKind[] Kinds = [ObjectKind.User, ObjectKind.InetOrgPerson];

    /// <summary>
    /// The attributes a card can go to: allowed on users and inetOrgPersons, a string syntax (NumericString only while
    /// <paramref name="decimalOutput"/>), writable, not binary, not linked, not a naming attribute, not an identity, not
    /// secret or confidential. The suggested ones first in their order, then the others by display name.
    /// </summary>
    public static IReadOnlyList<CardAttributeChoice> Build(ISchemaCatalog schema, ILocalizer localizer, bool decimalOutput)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(localizer);
        HashSet<string>? allowed = null;
        foreach (var kind in Kinds)
        {
            var names = schema.GetAllowedAttributes(AttributeOption.ClassesOf(kind));
            allowed = allowed is null ? new HashSet<string>(names, StringComparer.OrdinalIgnoreCase) : [.. allowed.Intersect(names, StringComparer.OrdinalIgnoreCase)];
        }

        var kept = (allowed ?? [])
            .Select(schema.FindAttribute)
            .OfType<AttributeDefinition>()
            .Where(d => Fits(d, schema, decimalOutput))
            .ToDictionary(d => d.LdapName, StringComparer.OrdinalIgnoreCase);
        var suggestedText = localizer[L.Cards.GroupSuggested];
        var otherText = localizer[L.Cards.GroupOther];
        var suggested = Suggested
            .Where(kept.ContainsKey)
            .Select(name => Choice(kept[name], schema, localizer, isSuggested: true, suggestedText))
            .ToList();
        var comparer = StringComparer.Create(localizer.Culture, ignoreCase: true);
        var others = kept.Values
            .Where(d => !Suggested.Contains(d.LdapName, StringComparer.OrdinalIgnoreCase))
            .Select(d => Choice(d, schema, localizer, isSuggested: false, otherText))
            .OrderBy(c => c.DisplayName, comparer)
            .ThenBy(c => c.LdapName, StringComparer.OrdinalIgnoreCase);
        return [.. suggested, .. others];
    }

    /// <summary>The attribute fits a card value (the rules of <see cref="Build"/>).</summary>
    public static bool Fits(AttributeDefinition definition, ISchemaCatalog schema, bool decimalOutput)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(schema);
        var textSyntax = definition.Syntax is AttributeSyntax.UnicodeString or AttributeSyntax.CaseIgnoreString or AttributeSyntax.CaseExactString
            or AttributeSyntax.PrintableString or AttributeSyntax.IA5String
            || (decimalOutput && definition.Syntax == AttributeSyntax.NumericString);
        return textSyntax
            && !definition.IsReadOnly
            && !definition.IsBinary
            && !schema.IsBinary(definition.LdapName)
            && !definition.IsLinked
            && !AttributeOption.IsNamingOrSecret(definition.LdapName)
            && !Dropped.Contains(definition.LdapName)
            && !SecretAttributes.IsSecret(definition.LdapName, schema);
    }

    private static CardAttributeChoice Choice(AttributeDefinition definition, ISchemaCatalog schema, ILocalizer localizer, bool isSuggested, string group)
    {
        var name = localizer.AttributeName(definition.LdapName, schema);
        var parts = new List<string>
        {
            localizer.Format(L.Cards.AttributeEntry, name, definition.LdapName),
            localizer[definition.IsSingleValued ? L.Cards.SingleValued : L.Cards.MultiValued],
        };
        if (definition.RangeUpper is { } upper)
        {
            parts.Add(localizer.Format(L.Cards.MaxLength, upper));
        }

        return new CardAttributeChoice(definition.LdapName, name, definition.IsSingleValued, definition.RangeUpper, isSuggested)
        {
            Text = string.Join(" · ", parts),
            GroupText = group,
        };
    }
}
