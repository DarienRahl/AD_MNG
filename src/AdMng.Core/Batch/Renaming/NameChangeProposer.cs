using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch.Creation;
using AdMng.Core.Ldap;
using AdMng.Core.MailAddresses;

namespace AdMng.Core.Batch.Renaming;

/// <summary>
/// Proposes the values of a surname change (docs/dev/p3-wizards.md 3). Pure: it reads and writes nothing; uniqueness is
/// checked by the change plan.
/// </summary>
public static class NameChangeProposer
{
    public static NameChangeProposal Propose(NameChangeAccount account, NameChangeInput input)
    {
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(input);
        var context = new Context(account, input);
        var rules = input.Mode == NameChangeMode.NamingRules ? input.Rules : null;
        var computed = rules is null ? null : Render(context, rules);
        return new NameChangeProposal(
        [
            Name(NameChangeField.Surname, account.Surname, context.Surname),
            Name(NameChangeField.GivenName, account.GivenName, context.GivenName),
            Text(context, computed, NameChangeField.DisplayName, account.DisplayName, Attr.DisplayName, ruleWithoutCurrent: true),
            Text(context, computed, NameChangeField.FullName, account.Name, Attr.Cn, ruleWithoutCurrent: true),
            Address(context, computed, NameChangeField.UserPrincipalName, account.UserPrincipalName, Attr.UserPrincipalName),
            Address(context, computed, NameChangeField.Mail, account.PrimaryAddress, Attr.Mail),
            SamAccountName(context, computed),
        ]);
    }

    private static NameChangeValue Name(NameChangeField field, string? current, string? proposed) =>
        proposed is null
            ? new(field, current, null, NameChangeOrigin.None)
            : new(field, current, proposed, proposed == current ? NameChangeOrigin.Unchanged : NameChangeOrigin.Replaced);

    /// <summary><c>displayName</c> or <c>cn</c>: a rule, else the old names replaced in the current value.</summary>
    private static NameChangeValue Text(
        Context context, IReadOnlyDictionary<string, string>? computed, NameChangeField field, string? current, string attribute,
        bool ruleWithoutCurrent)
    {
        if (computed is not null && (ruleWithoutCurrent || !string.IsNullOrEmpty(current)) && computed.TryGetValue(attribute, out var ruled))
        {
            return new(field, current, ruled, NameChangeOrigin.Rule);
        }

        if (string.IsNullOrEmpty(current))
        {
            return new(field, current, null, NameChangeOrigin.None);
        }

        var (value, found, held) = NameReplacement.Replace(current,
            NameReplacement.ForText(context.OldSurname, context.Surname),
            NameReplacement.ForText(context.ChangedOldGivenName, context.GivenName));
        return Replaced(context, field, current, value, found, held);
    }

    /// <summary>UPN or address: the part before the last <c>@</c> changes, the suffix or domain stays.</summary>
    private static NameChangeValue Address(
        Context context, IReadOnlyDictionary<string, string>? computed, NameChangeField field, string? current, string attribute)
    {
        if (string.IsNullOrEmpty(current))
        {
            return new(field, current, null, NameChangeOrigin.None);
        }

        var at = current.LastIndexOf('@');
        var (prefix, rest) = at > 0 ? (current[..at], current[at..]) : (current, string.Empty);
        if (computed is not null && computed.TryGetValue(attribute, out var ruled))
        {
            var ruledAt = ruled.LastIndexOf('@');
            var local = ruledAt > 0 ? ruled[..ruledAt] : ruled;
            return new(field, current, local + rest, NameChangeOrigin.Rule);
        }

        var (value, found, held) = ReplaceIdentifier(context, prefix, attribute);
        return Replaced(context, field, current, value + rest, found, held);
    }

    private static NameChangeValue SamAccountName(Context context, IReadOnlyDictionary<string, string>? computed)
    {
        var current = context.Account.SamAccountName;
        if (string.IsNullOrEmpty(current))
        {
            return new(NameChangeField.SamAccountName, current, null, NameChangeOrigin.None);
        }

        if (computed is not null && computed.TryGetValue(Attr.SamAccountName, out var ruled))
        {
            return new(NameChangeField.SamAccountName, current, ruled, NameChangeOrigin.Rule);
        }

        var (value, found, held) = ReplaceIdentifier(context, current, Attr.SamAccountName);
        if (value != current && value.Length > CreationNames.MaxUserSamAccountName)
        {
            value = CreationNames.Cut(value, CreationNames.MaxUserSamAccountName).TrimEnd('.');
        }

        return Replaced(context, NameChangeField.SamAccountName, current, value, found, held);
    }

    private static (string Value, bool Found, bool Held) ReplaceIdentifier(Context context, string value, string attribute) =>
        NameReplacement.Replace(value,
            NameReplacement.ForIdentifier(context.OldSurname, context.Surname, context.Account.Kind, attribute),
            NameReplacement.ForIdentifier(context.ChangedOldGivenName, context.GivenName, context.Account.Kind, attribute));

    private static NameChangeValue Replaced(
        Context context, NameChangeField field, string current, string value, bool found, bool held)
    {
        if (held && string.Equals(value, current, StringComparison.Ordinal))
        {
            return new(field, current, current, NameChangeOrigin.AlreadyNew);
        }

        return found || !context.AnyNameChanges
            ? new(field, current, value, NameChangeOrigin.Replaced)
            : new(field, current, current, NameChangeOrigin.Unchanged);
    }

    /// <summary>The finished values of the usable rules, a referenced rule before the rules that use it.</summary>
    private static Dictionary<string, string> Render(Context context, NameChangeRules rules)
    {
        var account = context.Account;
        var computed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var dn = DistinguishedName.TryParse(account.DistinguishedName, out var parsed) ? parsed : DistinguishedName.Root;
        var upnSuffix = MailAddressRules.DomainOf(account.UserPrincipalName) ?? dn.DnsDomain;
        var mailDomain = MailAddressRules.DomainOf(account.PrimaryAddress) ?? upnSuffix;
        IReadOnlyList<string> Current(string name) => name switch
        {
            _ when Is(name, Attr.GivenName) => Single(context.GivenName),
            _ when Is(name, Attr.Sn) => Single(context.Surname),
            _ when computed.TryGetValue(name, out var value) => [value],
            _ when Is(name, Attr.Cn) => Single(account.Name),
            _ when Is(name, Attr.DisplayName) => Single(account.DisplayName),
            _ when Is(name, Attr.Initials) => Single(account.Initials),
            _ when Is(name, Attr.SamAccountName) => Single(account.SamAccountName),
            _ when Is(name, Attr.UserPrincipalName) => Single(account.UserPrincipalName),
            _ when Is(name, Attr.Mail) => Single(account.Mail),
            _ => account.RuleValues.TryGetValue(name, out var values) ? values : [],
        };

        var row = new PatternRow
        {
            Attribute = Current,
            Column = _ => string.Empty,
            UpnSuffix = upnSuffix,
            MailDomain = mailDomain,
            Domain = dn.DnsDomain,
            ContainerDn = dn.Parent?.ToString() ?? string.Empty,
            Now = rules.Now,
        };
        var options = new CreationFinishOptions(rules.Rules.SanitizeIdentifiers, rules.Rules.TruncateNames, rules.Rules.Phones, IsCounterValue: false);
        foreach (var attribute in rules.Patterns.EvaluationOrder)
        {
            if (Is(attribute, Attr.GivenName) || Is(attribute, Attr.Sn) || !rules.CanUse(attribute))
            {
                continue;
            }

            var value = CreationValues.Finish(account.Kind, attribute, rules.Patterns.Render(attribute, row), options).Value;
            if (value.Length == 0)
            {
                continue;
            }

            // The rule of the UPN is its prefix (docs/dev/phase3-bulk-create.md 2.3); the suffix and the mail domain stay.
            if (Is(attribute, Attr.UserPrincipalName) || Is(attribute, Attr.Mail))
            {
                var at = value.LastIndexOf('@');
                value = (at > 0 ? value[..at] : value) + "@" + (Is(attribute, Attr.Mail) ? mailDomain : upnSuffix);
            }

            computed[attribute] = value;
        }

        return computed;

        static IReadOnlyList<string> Single(string? value) => string.IsNullOrEmpty(value) ? [] : [value];
    }

    private static bool Is(string attribute, string name) => string.Equals(attribute, name, StringComparison.OrdinalIgnoreCase);

    /// <summary>The account, the new names and what changes.</summary>
    private sealed class Context
    {
        public Context(NameChangeAccount account, NameChangeInput input)
        {
            Account = account;
            Surname = Typed(input.Surname) ?? account.Surname;
            GivenName = Typed(input.GivenName) ?? account.GivenName;
            var surnameChanges = Surname != account.Surname;
            var givenNameChanges = GivenName != account.GivenName;
            AnyNameChanges = surnameChanges || givenNameChanges;
            OldSurname = surnameChanges ? account.Surname : null;
            ChangedOldGivenName = givenNameChanges ? account.GivenName : null;
        }

        public NameChangeAccount Account { get; }

        public string? Surname { get; }

        public string? GivenName { get; }

        public bool AnyNameChanges { get; }

        /// <summary>The surname to replace; null when it does not change.</summary>
        public string? OldSurname { get; }

        /// <summary>The given name to replace; null when it does not change.</summary>
        public string? ChangedOldGivenName { get; }

        private static string? Typed(string? value) => value is null || CellText.Normalize(value) is not { Length: > 0 } typed ? null : typed;

        public override string ToString() => "Name change context";
    }
}
