using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Cards;
using AdMng.Core.Model;
using AdMng.Core.Schema;
using AdMng.Presentation.Localization;

namespace AdMng.Presentation.BatchEditing.Cards;

/// <summary>What a list of card attributes is for (design note docs/dev/phase3-card-lookup.md T5).</summary>
public enum CardAttributePurpose
{
    /// <summary>
    /// The card attribute: the walk writes the cards there and <em>Find card owner</em> always searches it. Writable, of a kind
    /// a card number can be written in; allowed on users and inetOrgPersons through their class chains – or, listed with the
    /// note <em>only on accounts whose classes allow it</em>, an attribute outside them whose name suggests a card or that is
    /// remembered (each person's classes decide in the walk).
    /// </summary>
    Assign,

    /// <summary>
    /// <em>Also look in</em> of <em>Find card owner</em>: allowed on users, inetOrgPersons or contacts through their class
    /// chains (or, with the note, outside them when its name suggests a card or it is remembered), writable or system-only –
    /// never constructed: a DC matches no constructed attribute in a search filter –, of any kind the lookup searches.
    /// </summary>
    Lookup,
}

/// <summary>The groups of the picker, in their order (T5).</summary>
public enum CardAttributeGroup
{
    /// <summary><em>Suggested</em>: <see cref="CardAttributeChoices.Suggested"/> in its order (assignment note D9).</summary>
    Suggested,

    /// <summary><em>Name suggests a card</em>: from the whole schema, an LDAP name with a card word (<see cref="CardAttributeChoices.CardWords"/>).</summary>
    NameSuggestsCard,

    /// <summary><em>Other attributes</em>.</summary>
    Other,
}

/// <summary>Why a remembered attribute cannot be the card attribute of the walk (T6), or <see cref="None"/>.</summary>
public enum CardAttributeProblem
{
    None,

    /// <summary><em>it is not in the schema of {domain}</em></summary>
    NotInSchema,

    /// <summary><em>it is secret or confidential</em> (<see cref="SecretAttributes.IsSecret"/>).</summary>
    Secret,

    /// <summary><em>it holds binary data</em></summary>
    Binary,

    /// <summary>
    /// <em>a card number cannot be written to it</em>: read-only, linked, a naming attribute or an identity, or a syntax no card
    /// number is written in.
    /// </summary>
    NotWritable,
}

/// <summary>
/// An attribute of the card picker (design note docs/dev/phase3-card-lookup.md T5, revisiting D9 of the assignment note): its
/// display name, LDAP name, kind, single or multi-valued and the length limit, its group, and whether the static class chains
/// of the purpose allow it.
/// </summary>
/// <param name="LdapName">The LDAP display name; empty for <see cref="CardAttributeChoices.None"/>.</param>
/// <param name="DisplayName">The friendly, localized name (the LDAP name when the schema has none).</param>
/// <param name="Kind">What the attribute can hold (T1).</param>
/// <param name="IsSingleValued">A card replaces the value (D10).</param>
/// <param name="MaxLength">rangeUpper, or null.</param>
/// <param name="Group">The group of the picker.</param>
public sealed record CardAttributeChoice(
    string LdapName, string DisplayName, CardAttributeKind Kind, bool IsSingleValued, long? MaxLength, CardAttributeGroup Group)
{
    /// <summary>"Serial number (serialNumber) · text · multi-valued · up to 64 characters".</summary>
    public string Text { get; init; } = LdapName;

    /// <summary><em>Suggested</em>, <em>Name suggests a card</em> or <em>Other attributes</em> (the picker shows it by the entry).</summary>
    public string GroupText { get; init; } = string.Empty;

    /// <summary>
    /// The static class chains of the purpose allow the attribute (for <see cref="CardAttributePurpose.Assign"/> those of users
    /// and inetOrgPersons, for <see cref="CardAttributePurpose.Lookup"/> those of users, inetOrgPersons or contacts). False for
    /// one only a dynamic auxiliary class brings: its entry says <em>only on accounts whose classes allow it</em>, and the walk
    /// lets each person's classes decide (T5).
    /// </summary>
    public bool InClassChains { get; init; } = true;

    /// <summary>In the group <em>Suggested</em>.</summary>
    public bool IsSuggested => Group == CardAttributeGroup.Suggested;

    /// <summary>The <em>None</em> entry of <em>Also look in</em>.</summary>
    public bool IsNone => LdapName.Length == 0;

    public override string ToString() => Text;
}

/// <summary>
/// The one builder of the card attribute lists (T5): the walk's attribute and <em>Also look in</em> of <em>Find card owner</em>,
/// both shown in the same settings view.
/// </summary>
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

    /// <summary>The words in an LDAP name (case ignored) that put an attribute in <em>Name suggests a card</em> (not <c>uid</c>).</summary>
    public static IReadOnlyList<string> CardWords { get; } = ["csn", "card", "karta", "kart", "rfid", "badge", "mifare", "legit"];

    /// <summary>Identities, not card fields; and <c>description</c>, single-valued on SAM objects although multi-valued in the schema.</summary>
    private static readonly HashSet<string> Dropped = new(StringComparer.OrdinalIgnoreCase)
    {
        Attr.SamAccountName, Attr.UserPrincipalName, Attr.Mail, Attr.ProxyAddresses, Attr.DisplayName, Attr.Description,
    };

    /// <summary>
    /// The attributes for <paramref name="purpose"/>: <em>Suggested</em> (allowed through the class chains, in their order),
    /// <em>Name suggests a card</em> (from the whole schema), then <em>Other attributes</em> (allowed through the class chains),
    /// each of the last two by display name. Every one fits the purpose (<see cref="Fits"/>); secret and confidential attributes
    /// are never listed. <paramref name="keep"/> names attributes kept although outside the chains and the card words – the
    /// remembered ones (T5: the walk keeps its attribute provisionally) – when they exist and fit; they join the other attributes.
    /// </summary>
    public static IReadOnlyList<CardAttributeChoice> Build(
        ISchemaCatalog schema, ILocalizer localizer, CardAttributePurpose purpose, IEnumerable<string>? keep = null)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(localizer);
        var chains = ChainAttributes(schema, purpose);
        var kept = new HashSet<string>(keep?.Where(k => !string.IsNullOrEmpty(k)) ?? [], StringComparer.OrdinalIgnoreCase);
        var fitting = schema.Attributes
            .Where(d => chains.Contains(d.LdapName) || SuggestsCard(d.LdapName) || kept.Contains(d.LdapName))
            .Where(d => Fits(d, schema, purpose))
            .GroupBy(d => d.LdapName, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var groupTexts = new Dictionary<CardAttributeGroup, string>
        {
            [CardAttributeGroup.Suggested] = localizer[L.Cards.GroupSuggested],
            [CardAttributeGroup.NameSuggestsCard] = localizer[L.Cards.GroupNameSuggestsCard],
            [CardAttributeGroup.Other] = localizer[L.Cards.GroupOther],
        };
        CardAttributeChoice Make(AttributeDefinition definition, CardAttributeGroup group) =>
            Choice(definition, schema, localizer, group, groupTexts[group], chains.Contains(definition.LdapName));

        var suggested = Suggested
            .Where(name => chains.Contains(name) && fitting.ContainsKey(name))
            .Select(name => Make(fitting[name], CardAttributeGroup.Suggested))
            .ToList();
        var comparer = StringComparer.Create(localizer.Culture, ignoreCase: true);
        var rest = fitting.Values
            .Where(d => !suggested.Any(c => string.Equals(c.LdapName, d.LdapName, StringComparison.OrdinalIgnoreCase)))
            .Select(d => Make(d, SuggestsCard(d.LdapName) ? CardAttributeGroup.NameSuggestsCard : CardAttributeGroup.Other))
            .OrderBy(c => c.Group)
            .ThenBy(c => c.DisplayName, comparer)
            .ThenBy(c => c.LdapName, StringComparer.OrdinalIgnoreCase);
        return [.. suggested, .. rest];
    }

    /// <summary>The <em>None</em> entry of <em>Also look in</em> (no attribute).</summary>
    public static CardAttributeChoice None(ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        var text = localizer[L.CardOwner.None];
        return new CardAttributeChoice(string.Empty, text, CardAttributeKind.Unsupported, IsSingleValued: true, MaxLength: null, CardAttributeGroup.Other)
        {
            Text = text,
        };
    }

    /// <summary>
    /// The attribute can be offered for <paramref name="purpose"/>: a kind a card number is searched in or written to
    /// (<see cref="CardAttributeKinds.Of"/>), not binary, not linked, not a naming attribute or an identity, not secret or
    /// confidential, and – for <see cref="CardAttributePurpose.Assign"/> – writable; for
    /// <see cref="CardAttributePurpose.Lookup"/> a system-only attribute fits, a constructed one does not (a DC matches none in
    /// a search filter). The class chains are not checked here.
    /// </summary>
    public static bool Fits(AttributeDefinition definition, ISchemaCatalog schema, CardAttributePurpose purpose)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(schema);
        return CardAttributeKinds.Of(definition) != CardAttributeKind.Unsupported
            && (purpose == CardAttributePurpose.Lookup ? !definition.IsConstructed : !definition.IsReadOnly)
            && !definition.IsBinary
            && !schema.IsBinary(definition.LdapName)
            && !definition.IsLinked
            && !AttributeOption.IsNamingOrSecret(definition.LdapName)
            && !Dropped.Contains(definition.LdapName)
            && !SecretAttributes.IsSecret(definition.LdapName, schema);
    }

    /// <summary>Why <paramref name="attribute"/> cannot be the walk's card attribute (T6), or <see cref="CardAttributeProblem.None"/>.</summary>
    public static CardAttributeProblem AssignProblem(ISchemaCatalog schema, string attribute)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(attribute);
        if (schema.FindAttribute(attribute) is not { } definition)
        {
            return CardAttributeProblem.NotInSchema;
        }

        if (SecretAttributes.IsSecret(definition.LdapName, schema))
        {
            return CardAttributeProblem.Secret;
        }

        if (definition.IsBinary || schema.IsBinary(definition.LdapName))
        {
            return CardAttributeProblem.Binary;
        }

        return Fits(definition, schema, CardAttributePurpose.Assign) ? CardAttributeProblem.None : CardAttributeProblem.NotWritable;
    }

    /// <summary>
    /// The static class chains of the purpose allow <paramref name="attribute"/> (<see cref="CardAttributeChoice.InClassChains"/>):
    /// for <see cref="CardAttributePurpose.Assign"/> both users and inetOrgPersons, for <see cref="CardAttributePurpose.Lookup"/>
    /// users, inetOrgPersons or contacts.
    /// </summary>
    public static bool InClassChains(ISchemaCatalog schema, string attribute, CardAttributePurpose purpose)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(attribute);
        return ChainAttributes(schema, purpose).Contains(attribute);
    }

    /// <summary>The LDAP name has one of the <see cref="CardWords"/> (case ignored).</summary>
    public static bool SuggestsCard(string ldapName)
    {
        ArgumentNullException.ThrowIfNull(ldapName);
        return CardWords.Any(word => ldapName.Contains(word, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The attributes the class chains allow (auxiliary classes the schema lists included): <em>Assign</em> – those of users
    /// <b>and</b> inetOrgPersons; <em>Lookup</em> – those of users, inetOrgPersons <b>or</b> contacts.
    /// </summary>
    private static HashSet<string> ChainAttributes(ISchemaCatalog schema, CardAttributePurpose purpose)
    {
        ObjectKind[] kinds = purpose == CardAttributePurpose.Assign
            ? [ObjectKind.User, ObjectKind.InetOrgPerson]
            : [ObjectKind.User, ObjectKind.InetOrgPerson, ObjectKind.Contact];
        HashSet<string>? result = null;
        foreach (var kind in kinds)
        {
            var names = schema.GetAllowedAttributes(AttributeOption.ClassesOf(kind));
            if (result is null)
            {
                result = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
            }
            else if (purpose == CardAttributePurpose.Assign)
            {
                result.IntersectWith(names);
            }
            else
            {
                result.UnionWith(names);
            }
        }

        return result ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    }

    private static CardAttributeChoice Choice(
        AttributeDefinition definition, ISchemaCatalog schema, ILocalizer localizer, CardAttributeGroup group, string groupText, bool inChains)
    {
        var name = localizer.AttributeName(definition.LdapName, schema);
        var kind = CardAttributeKinds.Of(definition);
        var parts = new List<string>
        {
            string.Equals(name, definition.LdapName, StringComparison.OrdinalIgnoreCase)
                ? definition.LdapName
                : localizer.Format(L.Cards.AttributeEntry, name, definition.LdapName),
            localizer[CardWalkText.KindKey(kind)],
            localizer[definition.IsSingleValued ? L.Cards.SingleValued : L.Cards.MultiValued],
        };
        if (definition.RangeUpper is { } upper)
        {
            parts.Add(localizer.Format(L.Cards.MaxLength, upper));
        }

        if (!inChains)
        {
            parts.Add(localizer[L.Cards.OnlySomeAccounts]);
        }

        return new CardAttributeChoice(definition.LdapName, name, kind, definition.IsSingleValued, definition.RangeUpper, group)
        {
            Text = string.Join(" · ", parts),
            GroupText = groupText,
            InClassChains = inChains,
        };
    }
}
