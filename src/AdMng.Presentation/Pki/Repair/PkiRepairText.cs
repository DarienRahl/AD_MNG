using AdMng.Core.Batch;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Repair;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Localization;

namespace AdMng.Presentation.Pki.Repair;

/// <summary>
/// The resource keys and sentences of the AD CS repairs (docs/dev/p3-pki-remediation.md 1, 3.5 and 4): the name and the
/// description of each repair, why one is not available, the warnings the plan preview shows as notes and the summary of what
/// changes ("Zmiany ustawień": setting, before, after). Every key exists in English and Polish (the tests enumerate
/// <see cref="AllKeys"/>).
/// </summary>
public static class PkiRepairText
{
    /// <summary>The bits of <c>msPKI-Certificate-Name-Flag</c> with which the enrollee supplies the subject or the SAN.</summary>
    private const uint SuppliedSubjectBits = 0x1 | 0x10000;

    /// <summary>The first bit of <c>msPKI-Certificate-Name-Flag</c> that takes the subject from Active Directory (and all above it).</summary>
    private const uint FirstDirectorySourceBit = 0x00400000;

    /// <summary>How many principals a sentence names before it counts the rest.</summary>
    private const int ShownPrincipals = 10;

    public static string KindKey(PkiRepairKind kind) => "PkiRepair.Kind." + kind;

    public static string DescriptionKey(PkiRepairKind kind) => "PkiRepair.Description." + kind;

    public static string BlockerKey(PkiRepairBlocker blocker) => "PkiRepair.Blocker." + blocker;

    public static string WarningKey(PkiRepairWarningCode code) => "PkiRepair.Warning." + code;

    /// <summary>The key of why a finding of <paramref name="findingCode"/> is not repaired here (design note, section 2).</summary>
    public static string NotRepairableKey(string findingCode) => findingCode switch
    {
        PkiFindingCodes.PkiObjectWriteable => L.PkiRepair.NotRepairablePkiObject,
        PkiFindingCodes.WeakExplicitMapping => L.PkiRepair.NotRepairableAccount,
        _ => L.PkiRepair.NotRepairableOther,
    };

    /// <summary>The keys built from the enums (the constants of <see cref="L.PkiRepair"/> are checked with all of <c>L</c>).</summary>
    public static IEnumerable<string> AllKeys()
    {
        foreach (var kind in Enum.GetValues<PkiRepairKind>())
        {
            yield return KindKey(kind);
            yield return DescriptionKey(kind);
        }

        foreach (var blocker in Enum.GetValues<PkiRepairBlocker>().Where(b => b != PkiRepairBlocker.None))
        {
            yield return BlockerKey(blocker);
        }

        foreach (var code in Enum.GetValues<PkiRepairWarningCode>())
        {
            yield return WarningKey(code);
        }
    }

    /// <summary>A principal's name, a well-known principal's localized name, else its SID.</summary>
    public static string PrincipalName(ILocalizer localizer, string sid, string? name)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(sid);
        return string.IsNullOrWhiteSpace(name) ? PkiFindingRows.WellKnownName(localizer, sid) ?? sid : name;
    }

    /// <summary>"Domain Users (kont: 14), GG_IT (kont: 2) i jeszcze 3" – the accounts only where they are known.</summary>
    public static string Principals(ILocalizer localizer, IReadOnlyList<PkiPrincipal> principals)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(principals);
        var names = principals.Take(ShownPrincipals).Select(p =>
        {
            var name = PrincipalName(localizer, p.Sid, p.Name);
            return p is { IsResolved: true, AccountCount: >= 0 }
                ? localizer.Format(L.PkiRepair.PrincipalWithAccounts, name, PkiDisplay.Count(localizer, p.AccountCount))
                : name;
        });
        var text = string.Join(PkiFindingCodes.ListSeparator, names);
        return principals.Count > ShownPrincipals
            ? text + " " + localizer.Format(L.PkiRepair.MorePrincipals, PkiDisplay.Count(localizer, principals.Count - ShownPrincipals))
            : text;
    }

    /// <summary>One warning of the plan as a sentence.</summary>
    public static string Warning(ILocalizer localizer, PkiRepairWarning warning)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(warning);
        var key = WarningKey(warning.Code);
        switch (warning.Code)
        {
            case PkiRepairWarningCode.LosesEnrollment:
                var before = PkiDisplay.Count(localizer, warning.AccountsBefore ?? 0);
                var after = PkiDisplay.Count(localizer, warning.AccountsAfter ?? 0);
                return warning.Principals.Count > 0
                    ? localizer.Format(key, Principals(localizer, warning.Principals), before, after)
                    : localizer.Format(L.PkiRepair.LosesEnrollmentNobody, before, after);
            case PkiRepairWarningCode.StillCanEnroll or PkiRepairWarningCode.StillCanEnrollFindingRemoved
                or PkiRepairWarningCode.KeepsEnrollment or PkiRepairWarningCode.StillCanWrite:
                return localizer.Format(key, Principals(localizer, warning.Principals));
            default:
                return localizer[key];
        }
    }

    /// <summary>
    /// What the plan changes on the template, in words: the settings from the template as read and as the plan leaves it, then
    /// who loses Enroll and the right to change the template, and the accounts that can enroll. Empty when nothing changes.
    /// </summary>
    /// <param name="localizer">The UI language.</param>
    /// <param name="plan">The planner's result.</param>
    /// <param name="request">What was asked (which permissions, from whom).</param>
    /// <param name="trusteeName">The name of a principal the permission repairs name (by SID).</param>
    public static IReadOnlyList<GroupPolicySettingChange> SettingChanges(
        ILocalizer localizer, PkiRepairPlan plan, PkiRepairRequest request, Func<string, string> trusteeName)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(trusteeName);
        if (plan.Before is not { } before || plan.After is not { } after)
        {
            return [];
        }

        var changes = new List<GroupPolicySettingChange>();
        var settings = localizer[L.PkiRepair.GroupSettings];
        var permissions = localizer[L.PkiRepair.GroupPermissions];
        void Setting(string key, string beforeText, string afterText) =>
            changes.Add(new GroupPolicySettingChange(localizer[key], beforeText, afterText, settings));

        if (before.RequiresManagerApproval != after.RequiresManagerApproval)
        {
            Setting(L.PkiRepair.SettingApproval, localizer[L.PkiRepair.ValueNotRequired], localizer[L.PkiRepair.ValueRequired]);
        }

        if ((before.NameFlag & SuppliedSubjectBits) != (after.NameFlag & SuppliedSubjectBits))
        {
            Setting(L.PkiRepair.SettingSubject, localizer[L.PkiTemplates.SubjectFromRequest],
                localizer.Format(L.PkiRepair.ValueFromDirectory, localizer[L.PkiTemplates.SubjectFromAd], DirectorySources(localizer, after)));
        }

        if (before.NoSecurityExtension != after.NoSecurityExtension)
        {
            Setting(L.PkiRepair.SettingSecurityExtension, localizer[L.PkiRepair.ValueLeftOut], localizer[L.PkiRepair.ValueAdded]);
        }

        if (before.RaSignatures != after.RaSignatures)
        {
            var signed = after.RaSignatures == 1 && after.RaApplicationPolicies.Contains(PkiFlags.CertificateRequestAgent, StringComparer.Ordinal);
            Setting(L.PkiRepair.SettingSignatures, before.RaSignatures.ToString(localizer.Culture),
                signed ? localizer[L.PkiRepair.ValueSignedByAgent] : after.RaSignatures.ToString(localizer.Culture));
        }

        if (before.MinorRevision != after.MinorRevision)
        {
            Setting(L.PkiRepair.SettingVersion, Version(localizer, before), Version(localizer, after));
        }

        var losing = plan.Impact.IsEvaluated ? plan.Impact.LosingEnrollment : [];
        foreach (var principal in losing)
        {
            changes.Add(new GroupPolicySettingChange(
                localizer.Format(L.PkiRepair.SettingEnroll, PrincipalName(localizer, principal.Sid, principal.Name)),
                localizer[L.PkiRepair.ValueAllowed], localizer[L.PkiRepair.ValueRemoved], permissions));
        }

        foreach (var sid in LosingWrite(plan, request))
        {
            changes.Add(new GroupPolicySettingChange(
                localizer.Format(L.PkiRepair.SettingWrite, trusteeName(sid)),
                localizer[L.PkiRepair.ValueAllowed], localizer[L.PkiRepair.ValueRemoved], permissions));
        }

        if (plan.Impact.IsEvaluated && request.Kinds.Contains(PkiRepairKind.RemoveEnrollmentRights))
        {
            changes.Add(new GroupPolicySettingChange(localizer[L.PkiRepair.SettingAccounts],
                PkiDisplay.Count(localizer, plan.Impact.AccountsBefore), PkiDisplay.Count(localizer, plan.Impact.AccountsAfter), permissions));
        }

        return changes;
    }

    /// <summary>The principals chosen for the write repair whose entries the plan edits and who cannot change the template afterwards.</summary>
    private static IEnumerable<string> LosingWrite(PkiRepairPlan plan, PkiRepairRequest request)
    {
        if (!request.Kinds.Contains(PkiRepairKind.RemoveWriteRights))
        {
            return [];
        }

        var edited = plan.Plan.Objects
            .SelectMany(o => o.Changes)
            .Where(c => c.Action == ChangeAction.ModifySecurity && c.Acl is not null)
            .SelectMany(c => c.Acl!.Removed)
            .Select(a => a.TrusteeSid)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var still = plan.Impact.StillWriting.Select(p => p.Sid).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return request.WriteTrustees
            .Where(sid => edited.Contains(sid) && !still.Contains(sid))
            .Distinct(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>"nazwa podmiotu to pełna nazwa wyróżniająca; UPN jest dodawany do SAN" – what the subject is built from.</summary>
    private static string DirectorySources(ILocalizer localizer, CertificateTemplate template) => string.Join(
        "; ",
        PkiFlags.Decode(PkiFlagAttribute.NameFlag, template.NameFlag).Set
            .Where(e => e.Mask >= FirstDirectorySourceBit)
            .Select(e => localizer[L.PkiTemplates.FlagKey(PkiFlagAttribute.NameFlag, e.Name)]));

    private static string Version(ILocalizer localizer, CertificateTemplate template) =>
        localizer.Format(L.PkiTemplates.Version, template.Revision, template.MinorRevision);
}
