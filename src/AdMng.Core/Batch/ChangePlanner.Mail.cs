using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch.Creation;
using AdMng.Core.Batch.Planning;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.MailAddresses;
using AdMng.Core.Model;
using AdMng.Core.Templates;

namespace AdMng.Core.Batch;

// Mail addresses (docs/dev/p3-mail-addresses.md 3, 6, 7) and the other attributes of a recipient
// (docs/dev/p3-exchange-attributes.md 4): the four operations (applied per object) and the address checks (per object,
// then uniqueness across the plan and the directory).
public sealed partial class ChangePlanner
{
    /// <summary>One object that would get a claimed value.</summary>
    private sealed class MailClaimant(ObjectPlanDraft draft, string attribute)
    {
        public ObjectPlanDraft Draft { get; } = draft;

        /// <summary>The attribute that writes the value (the first one of an object that writes it in two).</summary>
        public string Attribute { get; } = attribute;

        /// <summary>The object writes the address into <c>targetAddress</c>: an owner of it in that attribute counts.</summary>
        public bool AsTargetAddress { get; set; }
    }

    /// <summary>The claims of one address, non-SMTP value or alias by the objects of the plan that would get it.</summary>
    private sealed class MailClaim(MailClaimKind kind, string text)
    {
        public MailClaimKind Kind { get; } = kind;

        /// <summary>The address of an SMTP claim, else the whole value (the alias of an alias claim).</summary>
        public string Text { get; } = text;

        /// <summary>The objects that would get it, each once.</summary>
        public List<MailClaimant> Claimants { get; } = [];

        /// <summary>The values whose owners are searched: the attribute and the value as it is stored.</summary>
        public IEnumerable<(string Attribute, string Value)> Conditions()
        {
            switch (Kind)
            {
                case MailClaimKind.Smtp:
                    yield return (Attr.ProxyAddresses, ProxyAddress.SecondarySmtpPrefix + ":" + Text);
                    yield return (Attr.Mail, Text);
                    if (Claimants.Any(c => c.AsTargetAddress))
                    {
                        // As SMTP:address, and bare as a generic editor writes what was typed without a type.
                        yield return (Attr.TargetAddress, ProxyAddress.PrimarySmtpPrefix + ":" + Text);
                        yield return (Attr.TargetAddress, Text);
                    }

                    break;
                case MailClaimKind.Value:
                    yield return (Attr.ProxyAddresses, Text);
                    break;
                case MailClaimKind.Nickname:
                    yield return (Attr.MailNickname, Text);
                    break;
            }
        }

        /// <summary>Counts only.</summary>
        public override string ToString() => $"MailClaim({Kind}, {Claimants.Count} objects)";
    }

    private enum MailClaimKind
    {
        /// <summary>An SMTP address: <c>proxyAddresses</c>, <c>mail</c> and - for its claimants of it - <c>targetAddress</c>.</summary>
        Smtp,

        /// <summary>A value of <c>proxyAddresses</c> of another type.</summary>
        Value,

        /// <summary>A <c>mailNickname</c>.</summary>
        Nickname,
    }

    /// <summary>The claims of a plan. Addresses and aliases are two namespaces; both are compared without case.</summary>
    private sealed class MailClaims
    {
        private readonly Dictionary<string, MailClaim> _addresses = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, MailClaim> _nicknames = new(StringComparer.OrdinalIgnoreCase);

        public IEnumerable<MailClaim> All => _addresses.Values.Concat(_nicknames.Values);

        public int Count => _addresses.Count + _nicknames.Count;

        public void AddSmtp(ObjectPlanDraft draft, string address, string attribute) =>
            Add(_addresses, SmtpKey(address), MailClaimKind.Smtp, address, draft, attribute);

        /// <summary>The address as a <c>targetAddress</c>: the same claim, searched in that attribute too.</summary>
        public void AddTargetAddress(ObjectPlanDraft draft, string address) =>
            Add(_addresses, SmtpKey(address), MailClaimKind.Smtp, address, draft, Attr.TargetAddress).AsTargetAddress = true;

        public void AddValue(ObjectPlanDraft draft, string value, string attribute) =>
            Add(_addresses, value, MailClaimKind.Value, value, draft, attribute);

        public void AddNickname(ObjectPlanDraft draft, string nickname) =>
            Add(_nicknames, nickname, MailClaimKind.Nickname, nickname, draft, Attr.MailNickname);

        public MailClaim? FindSmtp(string address) => _addresses.GetValueOrDefault(SmtpKey(address));

        public MailClaim? FindValue(string value) => _addresses.GetValueOrDefault(value);

        public MailClaim? FindNickname(string nickname) => _nicknames.GetValueOrDefault(nickname);

        /// <summary>SMTP addresses share one namespace (<c>smtp:</c>); another type keeps its value, which never starts so.</summary>
        private static string SmtpKey(string address) => ProxyAddress.SecondarySmtpPrefix + ":" + address;

        private static MailClaimant Add(
            Dictionary<string, MailClaim> claims,
            string key,
            MailClaimKind kind,
            string text,
            ObjectPlanDraft draft,
            string attribute)
        {
            if (!claims.TryGetValue(key, out var claim))
            {
                claims[key] = claim = new MailClaim(kind, text);
            }

            var claimant = claim.Claimants.FirstOrDefault(c => ReferenceEquals(c.Draft, draft));
            if (claimant is null)
            {
                claim.Claimants.Add(claimant = new MailClaimant(draft, attribute));
            }

            return claimant;
        }
    }

    // ------------------------------------------------------------------ checks

    /// <summary>
    /// The address checks of the plan (docs/dev/p3-mail-addresses.md 7, p3-exchange-attributes.md 4): every object's written
    /// values, then - with <see cref="PlanningOptions.CheckUniqueness"/> - the addresses and aliases new to their object
    /// against each other and against the directory. The objects must have been read with
    /// <see cref="MailAddressRules.RecipientAttributes"/> and objectGUID.
    /// </summary>
    internal static async Task CheckMailAsync(PlanningContext context, IReadOnlyList<ObjectPlanDraft> drafts)
    {
        var claims = new MailClaims();
        foreach (var draft in drafts.Where(d => d.Current is not null))
        {
            CheckMailValues(draft, claims);
        }

        if (!context.Options.CheckUniqueness || claims.Count == 0)
        {
            return;
        }

        foreach (var claim in claims.All.Where(c => c.Claimants.Count > 1))
        {
            foreach (var claimant in claim.Claimants)
            {
                claimant.Draft.AttributeIssues.Add(claim.Kind == MailClaimKind.Nickname
                    ? MailError(MailIssueCodes.NicknameInBatch,
                        $"The alias '{claim.Text}' would be given to {claim.Claimants.Count} objects of this plan.",
                        claimant.Attribute, claim.Text)
                    : MailError(MailIssueCodes.AddressInBatch,
                        $"The address '{claim.Text}' would be given to {claim.Claimants.Count} objects of this plan.",
                        claimant.Attribute, claim.Text));
            }
        }

        await CheckMailOwnersAsync(context, claims).ConfigureAwait(false);
    }

    /// <summary>The findings of one object and the claims of the addresses and the alias that are new to it.</summary>
    private static void CheckMailValues(ObjectPlanDraft draft, MailClaims claims)
    {
        var proxyChange = FindChange(draft, Attr.ProxyAddresses);
        var mailChange = FindChange(draft, Attr.Mail);
        var targetChange = FindChange(draft, Attr.TargetAddress);
        var nicknameChange = FindChange(draft, Attr.MailNickname);
        if (proxyChange is null && mailChange is null && targetChange is null && nicknameChange is null)
        {
            return;
        }

        var current = draft.Current!;
        var original = MailAddressList.From(current.GetStrings(Attr.ProxyAddresses));
        var originalMail = current.GetString(Attr.Mail);

        // The SMTP values the object had. Its mail is not one of them: another object may have the same mail, so writing it
        // into proxyAddresses gives the object an address that is new to it.
        var held = new HashSet<string>(original.SmtpAddresses, StringComparer.OrdinalIgnoreCase);
        var originalValues = new HashSet<string>(original.Values, StringComparer.OrdinalIgnoreCase);
        var result = proxyChange is null ? original : MailAddressList.From(proxyChange.ResultValues);
        var resultMail = mailChange is null ? originalMail : mailChange.ResultValues.Count > 0 ? mailChange.ResultValues[0] : null;
        var invalid = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (proxyChange is not null)
        {
            if (result.HasSmtp && result.PrimarySmtpCount != 1)
            {
                AddOnce(draft, MailError(MailIssueCodes.PrimaryCount,
                    $"proxyAddresses would have {result.PrimarySmtpCount} primary SMTP addresses; exactly one is needed.", Attr.ProxyAddresses));
            }

            foreach (var address in result.Addresses)
            {
                if (address.IsSmtp)
                {
                    if (!held.Contains(address.Address))
                    {
                        CheckNewAddress(draft, claims, invalid, address.Address, Attr.ProxyAddresses);
                    }
                }
                else if (!originalValues.Contains(address.Value))
                {
                    claims.AddValue(draft, address.Value, Attr.ProxyAddresses);
                }
            }
        }

        if (mailChange is not null && !string.IsNullOrEmpty(resultMail) && !MailAddressRules.SameAddress(resultMail, originalMail))
        {
            // Every changed mail, also one the object holds in proxyAddresses: the domain-only check of mail is skipped with
            // these checks on (ValidateAcrossObjectsAsync), and another object may have it as its mail.
            CheckNewAddress(draft, claims, invalid, resultMail, Attr.Mail);
        }

        if (proxyChange is not null || mailChange is not null)
        {
            if (result.PrimarySmtpCount == 1 && !MailAddressRules.SameAddress(resultMail, result.PrimarySmtp))
            {
                draft.AttributeIssues.Add(PlanValidation.Warning(MailIssueCodes.MailDiffersFromPrimary,
                    "After the change mail is not the primary SMTP address.", Attr.Mail));
            }

            if (MailAddressRules.PolicyApplies(current))
            {
                draft.AttributeIssues.Add(PlanValidation.Warning(MailIssueCodes.PolicyMayOverwrite,
                    "An email address policy covers the recipient and may overwrite the change.",
                    proxyChange is not null ? Attr.ProxyAddresses : Attr.Mail));
            }
        }

        if (targetChange is not null)
        {
            CheckTargetAddress(draft, claims, targetChange);
        }

        if (nicknameChange is not null)
        {
            if (NewValues(nicknameChange).Any(v => !MailAddressRules.IsAcceptedNickname(v)))
            {
                draft.AttributeIssues.Add(PlanValidation.Warning(MailIssueCodes.NicknameCharacters,
                    "mailNickname has a character that Exchange does not accept (a space, '@' ...).", Attr.MailNickname));
            }

            if (NewToObject(nicknameChange, current.GetString(Attr.MailNickname)) is { } nickname)
            {
                claims.AddNickname(draft, nickname);
            }
        }
    }

    private static void CheckTargetAddress(ObjectPlanDraft draft, MailClaims claims, AttributeChange change)
    {
        if (NewValues(change).Any(v => !MailAddressRules.IsTargetAddress(v)))
        {
            draft.AttributeIssues.Add(PlanValidation.Warning(MailIssueCodes.TargetAddressFormat,
                "targetAddress is not in the form SMTP:address.", Attr.TargetAddress));
        }

        var current = draft.Current!;
        if (NewToObject(change, current.GetString(Attr.TargetAddress)) is not { } target)
        {
            return;
        }

        var parsed = ProxyAddress.Parse(target);
        if (IsSmtpTarget(parsed) && MailAddressRules.IsValidAddress(parsed.Address))
        {
            claims.AddTargetAddress(draft, parsed.Address);
        }

        if (MailAddressRules.HasMailbox(current))
        {
            draft.AttributeIssues.Add(PlanValidation.Warning(MailIssueCodes.TargetAddressOnMailbox,
                "The account has a mailbox: a target address would redirect its mail.", Attr.TargetAddress));
        }
    }

    /// <summary>
    /// A <c>targetAddress</c> that names an SMTP address: <c>SMTP:address</c> or an address without a type. The tab adds the
    /// type itself; the batch editor, CSV import and the sheet write the value as it was typed.
    /// </summary>
    private static bool IsSmtpTarget(ProxyAddress target) => target.IsSmtp || target.Prefix.Length == 0;

    private static AttributeChange? FindChange(ObjectPlanDraft draft, string attribute) =>
        draft.AttributeChanges.FirstOrDefault(c => string.Equals(c.Attribute, attribute, StringComparison.OrdinalIgnoreCase));

    /// <summary>The values a change brings that the attribute did not have before.</summary>
    private static IEnumerable<string> NewValues(AttributeChange change) =>
        change.ResultValues.Except(change.OldValues, StringComparer.Ordinal);

    /// <summary>
    /// The value a single-valued attribute gets when it differs from <paramref name="stored"/> without case (null: nothing
    /// new - a case change alone or a cleared attribute).
    /// </summary>
    private static string? NewToObject(AttributeChange change, string? stored) =>
        change.ResultValues is [{ Length: > 0 } value, ..] && !MailAddressRules.SameAddress(value, stored) ? value : null;

    private static void CheckNewAddress(
        ObjectPlanDraft draft,
        MailClaims claims,
        HashSet<string> invalid,
        string address,
        string attribute)
    {
        if (MailAddressRules.IsValidAddress(address))
        {
            claims.AddSmtp(draft, address, attribute);
        }
        else
        {
            InvalidAddress(draft, invalid, address, attribute);
        }
    }

    private static void InvalidAddress(ObjectPlanDraft draft, HashSet<string> invalid, string address, string attribute)
    {
        if (invalid.Add(address))
        {
            draft.AttributeIssues.Add(MailError(MailIssueCodes.AddressInvalid, $"'{address}' is not a valid e-mail address.", attribute, address));
        }
    }

    /// <summary>
    /// The claims held by another object: the domain of the window, or the whole forest through the global catalog of the
    /// window's DC (<see cref="PlanningOptions.ForestReader"/>) when the forest has several domains. An attribute that the
    /// schema does not put in the global catalog is searched in this domain only, and the finding says so. The object itself
    /// is told apart by its objectGUID.
    /// </summary>
    private static async Task CheckMailOwnersAsync(PlanningContext context, MailClaims claims)
    {
        var scope = MailAddressScope.For(await context.GetForestAsync().ConfigureAwait(false), context.Options.ForestReader is not null);
        var domain = context.Session.Info.DefaultNamingContext;
        var wholeForest = scope == UniquenessScope.Forest;
        var reader = wholeForest ? context.Options.ForestReader! : context.Session;
        var baseDn = wholeForest ? string.Empty : domain;
        string[] attributes =
            [Attr.ObjectGuid, Attr.Name, Attr.DisplayName, Attr.Mail, Attr.ProxyAddresses, Attr.TargetAddress, Attr.MailNickname];

        // The objects of which something was searched in this domain only, with the attribute that the finding names.
        var domainOnly = new Dictionary<ObjectPlanDraft, string>();
        if (scope == UniquenessScope.Domain)
        {
            foreach (var claimant in claims.All.SelectMany(c => c.Claimants))
            {
                domainOnly.TryAdd(claimant.Draft, claimant.Attribute);
            }
        }

        var reported = new HashSet<(ObjectPlanDraft, MailClaim)>();
        foreach (var chunk in claims.All.Chunk(PlanValidation.LookupBatchSize))
        {
            var conditions = new List<string>();
            var inDomain = new List<string>();
            foreach (var claim in chunk)
            {
                foreach (var (attribute, value) in claim.Conditions())
                {
                    var condition = LdapFilter.Equal(attribute, value);
                    if (!wholeForest || !IsOutsideGlobalCatalog(context, attribute))
                    {
                        conditions.Add(condition);
                        continue;
                    }

                    inDomain.Add(condition);
                    foreach (var claimant in claim.Claimants.Where(c => attribute != Attr.TargetAddress || c.AsTargetAddress))
                    {
                        domainOnly.TryAdd(claimant.Draft, attribute);
                    }
                }
            }

            if (conditions.Count > 0)
            {
                var (found, used) = await SearchForestAsync(context, reader, baseDn, LdapFilter.Or(conditions), attributes)
                    .ConfigureAwait(false);
                baseDn = used;
                foreach (var owner in found)
                {
                    ReportOwner(claims, owner, reported);
                }
            }

            if (inDomain.Count > 0)
            {
                var (found, _) = await SearchForestAsync(context, context.Session, domain, LdapFilter.Or(inDomain), attributes)
                    .ConfigureAwait(false);
                foreach (var owner in found)
                {
                    ReportOwner(claims, owner, reported);
                }
            }
        }

        foreach (var (draft, attribute) in domainOnly)
        {
            draft.AttributeIssues.Add(PlanValidation.Info(MailIssueCodes.CheckedInDomainOnly,
                "Checked in this domain only, not in the whole forest.", attribute));
        }
    }

    /// <summary>
    /// The schema knows the attribute and does not replicate it to the global catalog. Asked of <c>mailNickname</c> and
    /// <c>targetAddress</c> only: <c>proxyAddresses</c> and <c>mail</c> are in the catalog of every AD schema.
    /// </summary>
    private static bool IsOutsideGlobalCatalog(PlanningContext context, string attribute) =>
        (attribute == Attr.MailNickname || attribute == Attr.TargetAddress)
        && context.Schema.FindAttribute(attribute) is { IsInGlobalCatalog: false };

    /// <summary>
    /// One search for owners of unique values: of the domain (<paramref name="baseDn"/> its naming context) or of the whole
    /// forest (empty base of the global catalog; a server that refuses it gets the forest root, as bulk creation does).
    /// Returns the base that was used, for the next batch.
    /// </summary>
    private static async Task<(List<DirectoryObject> Found, string BaseDn)> SearchForestAsync(
        PlanningContext context, IDirectoryReader reader, string baseDn, string filter, IReadOnlyList<string> attributes)
    {
        while (true)
        {
            try
            {
                var search = new DirectorySearch { BaseDn = baseDn, Scope = SearchScope.Subtree, Filter = filter, Attributes = attributes };
                var found = new List<DirectoryObject>();
                await foreach (var entry in reader.SearchAsync(search, context.CancellationToken).ConfigureAwait(false))
                {
                    found.Add(entry);
                }

                return (found, baseDn);
            }
            catch (DirectoryException ex) when (baseDn.Length == 0
                && ex.Kind is DirectoryErrorKind.NoSuchObject or DirectoryErrorKind.UnwillingToPerform
                    or DirectoryErrorKind.InvalidSyntax or DirectoryErrorKind.Referral)
            {
                baseDn = context.Session.Info.RootDomainNamingContext ?? context.Session.Info.DefaultNamingContext;
            }
        }
    }

    /// <summary>
    /// The findings of one found object: its addresses in <c>proxyAddresses</c> and <c>mail</c> count for every claim of them,
    /// its <c>targetAddress</c> for the objects that write it there, its alias for the alias claims.
    /// </summary>
    private static void ReportOwner(MailClaims claims, DirectoryObject owner, HashSet<(ObjectPlanDraft, MailClaim)> reported)
    {
        var name = owner.GetString(Attr.DisplayName) is { Length: > 0 } displayName ? displayName : owner.Name;
        foreach (var address in owner.GetStrings(Attr.ProxyAddresses).Select(ProxyAddress.Parse))
        {
            Report(address.IsSmtp ? claims.FindSmtp(address.Address) : claims.FindValue(address.Value), targetOnly: false);
        }

        foreach (var mail in owner.GetStrings(Attr.Mail))
        {
            Report(claims.FindSmtp(mail), targetOnly: false);
        }

        foreach (var target in owner.GetStrings(Attr.TargetAddress).Select(ProxyAddress.Parse).Where(IsSmtpTarget))
        {
            Report(claims.FindSmtp(target.Address), targetOnly: true);
        }

        foreach (var nickname in owner.GetStrings(Attr.MailNickname))
        {
            Report(claims.FindNickname(nickname), targetOnly: false);
        }

        void Report(MailClaim? claim, bool targetOnly)
        {
            if (claim is null)
            {
                return;
            }

            foreach (var claimant in claim.Claimants)
            {
                if ((targetOnly && !claimant.AsTargetAddress) || IsSameObject(claimant.Draft, owner)
                    || !reported.Add((claimant.Draft, claim)))
                {
                    continue;
                }

                claimant.Draft.AttributeIssues.Add(claim.Kind == MailClaimKind.Nickname
                    ? MailError(MailIssueCodes.NicknameInUse, $"The alias '{claim.Text}' is already used by '{name}'.",
                        claimant.Attribute, claim.Text, name)
                    : MailError(MailIssueCodes.AddressInUse, $"The address '{claim.Text}' is already used by '{name}'.",
                        claimant.Attribute, claim.Text, name));
            }
        }
    }

    private static bool IsSameObject(ObjectPlanDraft draft, DirectoryObject found) =>
        draft.Current!.ObjectGuid is { } own
            ? found.ObjectGuid == own
            : DistinguishedName.AreEqual(found.DistinguishedName, draft.DistinguishedName);

    private static ValidationIssue MailError(string code, string message, string attribute, params string[] arguments) =>
        PlanValidation.Error(code, message, attribute) with { Arguments = arguments };

    /// <summary>Adds an attribute finding unless one of its code is there already (two operations of one object).</summary>
    private static void AddOnce(ObjectPlanDraft draft, ValidationIssue issue)
    {
        if (!draft.AttributeIssues.Any(i => i.Code == issue.Code))
        {
            draft.AttributeIssues.Add(issue);
        }
    }

    // ------------------------------------------------------------------ request preparation

    private sealed partial class RequestAnalysis
    {
        /// <summary>The request holds a mail operation: the address checks run.</summary>
        public bool HasMailOperations { get; private set; }

        /// <summary>The attributes the mail operations and the address checks read of every target.</summary>
        public void RequireMailAttributes() => AddAttributes([.. MailAddressRules.RecipientAttributes, Attr.ObjectGuid]);

        private void PrepareMailPattern(int index, MailAddressPattern? pattern, ITemplateEngine templates)
        {
            HasMailOperations = true;
            if (pattern is null)
            {
                OperationErrors[index] ??= PlanValidation.Error(IssueCodes.InvalidValue, "No address was given.", Attr.ProxyAddresses);
                return;
            }

            if (!pattern.KeepsLocalPart)
            {
                CheckTemplate(index, pattern.LocalPartTemplate, templates);
            }

            CheckMailDomain(index, pattern.Domain);
        }

        private void PrepareMailAddress(int index, string? address)
        {
            HasMailOperations = true;
            if (!MailAddressRules.IsValidAddress(address))
            {
                OperationErrors[index] ??= MailError(MailIssueCodes.AddressInvalid,
                    $"'{address}' is not a valid e-mail address.", Attr.ProxyAddresses, address ?? string.Empty);
            }
        }

        private void CheckMailDomain(int index, string? domain)
        {
            var normalized = MailAddressRules.NormalizeDomain(domain);
            if (!MailAddressRules.IsValidDomain(normalized))
            {
                OperationErrors[index] ??= MailError(MailIssueCodes.AddressInvalid,
                    $"'{normalized}' is not a valid e-mail domain.", Attr.ProxyAddresses, normalized);
            }
        }
    }

    // ------------------------------------------------------------------ operations

    private sealed partial class ObjectOperationPlanner
    {
        /// <summary>
        /// <c>smtp:</c> of the address unless the object has it; without a primary address <c>SMTP:</c> of <c>mail</c> first, and
        /// without that nothing.
        /// </summary>
        private void ApplyAddMailAlias(AddMailAliasOperation operation)
        {
            if (!RequireKind(MailAddressRules.IsMailRecipient, "Add an e-mail alias"))
            {
                return;
            }

            var list = CurrentAddresses();
            var mail = CurrentMail();
            if (ResolveMailAddress(operation.Address, list, mail) is not { } address)
            {
                return;
            }

            if (list.PrimarySmtpCount == 0)
            {
                if (mail is null || !MailAddressRules.IsValidAddress(mail))
                {
                    NoPrimaryWarning();
                    return;
                }

                list = list.SetPrimary(mail, keepOld: true);
                AddOnce(_draft, PlanValidation.Info(MailIssueCodes.PrimaryFromMail,
                    $"The object had no primary SMTP address: SMTP:{mail} (its mail) is added.", Attr.ProxyAddresses) with { Arguments = [mail] });
            }

            Edit(Attr.ProxyAddresses).Replace(list.AddAlias(address).Values);
        }

        /// <summary>The address as <c>SMTP:</c> and <c>mail</c>; the old primary (or old mail) stays as an alias or goes.</summary>
        private void ApplySetPrimaryMail(SetPrimaryMailOperation operation)
        {
            if (!RequireKind(MailAddressRules.IsMailRecipient, "Set the primary e-mail address"))
            {
                return;
            }

            var list = CurrentAddresses();
            var mail = CurrentMail();
            if (ResolveMailAddress(operation.Address, list, mail) is { } address)
            {
                MakePrimary(list, mail, address, operation.KeepOldAsAlias);
            }
        }

        /// <summary>The exact address as <c>SMTP:</c> and <c>mail</c>, like <see cref="ApplySetPrimaryMail"/>.</summary>
        private void ApplySetPrimaryMailAddress(SetPrimaryMailAddressOperation operation)
        {
            if (RequireKind(MailAddressRules.IsMailRecipient, "Set the primary e-mail address"))
            {
                MakePrimary(CurrentAddresses(), CurrentMail(), operation.Address, operation.KeepOldAsAlias);
            }
        }

        /// <summary><c>SMTP:</c> and <c>mail</c> = <paramref name="address"/>; the old primary (or old mail) stays as an alias or goes.</summary>
        private void MakePrimary(MailAddressList list, string? mail, string address, bool keepOldAsAlias)
        {
            // Without a primary address the old one is mail.
            if (list.PrimarySmtpCount == 0 && mail is not null && MailAddressRules.IsValidAddress(mail)
                && !MailAddressRules.SameAddress(mail, address))
            {
                list = keepOldAsAlias ? list.AddAlias(mail) : list.RemoveAlias(mail);
            }

            list = list.SetPrimary(address, keepOldAsAlias);
            Edit(Attr.ProxyAddresses).Replace(list.Values);
            SetMail(mail, list.PrimarySmtp!);
        }

        private void ApplyRemoveMailDomain(RemoveMailDomainOperation operation)
        {
            if (!RequireKind(MailAddressRules.IsMailRecipient, "Remove the e-mail aliases of a domain"))
            {
                return;
            }

            var domain = MailAddressRules.NormalizeDomain(operation.Domain);
            var list = CurrentAddresses();
            Edit(Attr.ProxyAddresses).Replace(list.RemoveDomain(domain).Values);
            if (list.Addresses.Any(a => a.IsSmtp && a.IsPrimary && MailAddressRules.IsInDomain(a.Address, domain)))
            {
                AddOnce(_draft, PlanValidation.Warning(MailIssueCodes.PrimaryInRemovedDomain,
                    $"The primary address is in '{domain}' and stays.", Attr.ProxyAddresses) with { Arguments = [domain] });
            }

            if (MailAddressRules.IsInDomain(CurrentMail(), domain))
            {
                AddOnce(_draft, PlanValidation.Warning(MailIssueCodes.MailInRemovedDomain,
                    $"mail is in '{domain}' and stays.", Attr.Mail) with { Arguments = [domain] });
            }
        }

        private void ApplyAlignMail()
        {
            if (!RequireKind(MailAddressRules.IsMailRecipient, "Set mail to the primary address"))
            {
                return;
            }

            var list = CurrentAddresses();
            if (list.PrimarySmtpCount > 1)
            {
                AddOnce(_draft, MailError(MailIssueCodes.PrimaryCount,
                    $"proxyAddresses has {list.PrimarySmtpCount} primary SMTP addresses; exactly one is needed.", Attr.ProxyAddresses));
                return;
            }

            if (list.PrimarySmtp is not { Length: > 0 } primary)
            {
                NoPrimaryWarning();
                return;
            }

            SetMail(CurrentMail(), primary);
        }

        private MailAddressList CurrentAddresses() => MailAddressList.From(_draft.CurrentValues(Attr.ProxyAddresses));

        private string? CurrentMail() => _draft.CurrentValues(Attr.Mail) is [{ Length: > 0 } mail, ..] ? mail : null;

        /// <summary><c>mail</c> follows the primary address; a different spelling of the same address stays.</summary>
        private void SetMail(string? mail, string primary)
        {
            if (!MailAddressRules.SameAddress(mail, primary))
            {
                Edit(Attr.Mail).Replace([primary]);
            }
        }

        private void NoPrimaryWarning()
        {
            if (!_draft.Issues.Any(i => i.Code == MailIssueCodes.NoPrimary))
            {
                _draft.Issues.Add(PlanValidation.Warning(MailIssueCodes.NoPrimary,
                    "There is no primary SMTP address or mail to work from; the object is skipped.", Attr.ProxyAddresses));
            }
        }

        /// <summary>
        /// The address of a pattern for this object, or null with a finding: nothing to take the local part from, a template
        /// error or an address that is not valid.
        /// </summary>
        private string? ResolveMailAddress(MailAddressPattern pattern, MailAddressList list, string? mail)
        {
            var domain = MailAddressRules.NormalizeDomain(pattern.Domain);
            string localPart;
            if (pattern.KeepsLocalPart)
            {
                if ((MailAddressRules.LocalPartOf(list.PrimarySmtp) ?? MailAddressRules.LocalPartOf(mail)) is not { } kept)
                {
                    NoPrimaryWarning();
                    return null;
                }

                localPart = kept;
            }
            else
            {
                if (Render(pattern.LocalPartTemplate, Attr.ProxyAddresses) is not { } rendered)
                {
                    return null;
                }

                // An "@" in the result would be silently removed by the cleaning and give a wrong address.
                localPart = rendered.Contains('@', StringComparison.Ordinal)
                    ? rendered
                    : CreationNames.SanitizeIdentifier(rendered, Kind, Attr.Mail);
            }

            var address = localPart + "@" + domain;
            if (MailAddressRules.IsValidAddress(address))
            {
                return address;
            }

            _draft.AttributeIssues.Add(MailError(MailIssueCodes.AddressInvalid,
                $"'{address}' is not a valid e-mail address.", Attr.ProxyAddresses, address));
            return null;
        }
    }
}
