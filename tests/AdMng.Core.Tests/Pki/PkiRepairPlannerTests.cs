using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Repair;
using AdMng.Testing;

namespace AdMng.Core.Tests.Pki;

/// <summary>
/// The repair planner through the batch engine (docs/dev/p3-pki-remediation.md 3, 6, 7): each repair planned, executed and
/// checked by the analyzer again, the rollback, concurrent changes, the entries that are never touched, the permission
/// blockers, the refusals and the warnings.
/// </summary>
public sealed class PkiRepairPlannerTests
{
    private const string NameFlag = "msPKI-Certificate-Name-Flag";
    private const string EnrollmentFlag = "msPKI-Enrollment-Flag";

    private readonly PkiRepairFixture _fixture = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private FakeDirectorySession Session => _fixture.Session;

    private static ObjectPlan Target(PkiRepairPlan plan) => Assert.Single(plan.Plan.Objects);

    private static IReadOnlyList<string> Errors(PkiRepairPlan plan) =>
    [
        .. Target(plan).Issues.Concat(Target(plan).Changes.SelectMany(c => c.Issues))
            .Where(i => i.Severity == IssueSeverity.Error).Select(i => i.Code),
    ];

    private static IReadOnlyList<PkiRepairWarningCode> Codes(PkiRepairPlan plan) => [.. plan.Warnings.Select(w => w.Code)];

    private static PkiRepairWarning Warning(PkiRepairPlan plan, PkiRepairWarningCode code) => Assert.Single(plan.Warnings, w => w.Code == code);

    private static AttributeChange Change(PkiRepairPlan plan, string attribute) =>
        Assert.Single(Target(plan).Changes.Single(c => c.Action == ChangeAction.Modify).Attributes, a => a.Attribute == attribute);

    /// <summary>The request the dialog would send: the kind, and for a DACL repair every principal offered.</summary>
    private async Task<(PkiRepairPlan Plan, PkiRepairFixture.Review Review)> PlanFindingAsync(string cn, string code, PkiRepairKind kind)
    {
        var review = await _fixture.ReviewAsync();
        var finding = review.Finding(cn, code);
        var offer = PkiRepairCatalog.Offers(finding, review.Template(cn), review.Context.Types, review.Context.Classifier)
            .Single(o => o.Kind == kind);
        Assert.True(offer.IsAvailable, offer.Blocker.ToString());
        var trustees = offer.Trustees.Select(t => t.Sid).ToList();
        var request = _fixture.Request(cn, kind) with
        {
            EnrollmentTrustees = kind == PkiRepairKind.RemoveEnrollmentRights ? trustees : [],
            WriteTrustees = kind == PkiRepairKind.RemoveWriteRights ? trustees : [],
            FindingCodes = [code],
        };
        return (await _fixture.PlanAsync(cn, request, review), review);
    }

    public static TheoryData<string, string, PkiRepairKind> Repairs() => new()
    {
        { PublicKeyTemplates.Esc1, PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth, PkiRepairKind.RequireManagerApproval },
        { PublicKeyTemplates.Esc1, PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth, PkiRepairKind.ClearSubjectFromRequest },
        { PublicKeyTemplates.Esc1, PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth, PkiRepairKind.RequireAuthorizedSignature },
        { PublicKeyTemplates.Esc1, PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth, PkiRepairKind.RemoveEnrollmentRights },
        { PublicKeyTemplates.Esc1NotPublished, PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth, PkiRepairKind.RemoveEnrollmentRights },
        { PublicKeyTemplates.Esc2, PkiFindingCodes.AnyPurposeOrNoEku, PkiRepairKind.RequireManagerApproval },
        { PublicKeyTemplates.Esc2, PkiFindingCodes.AnyPurposeOrNoEku, PkiRepairKind.RequireAuthorizedSignature },
        { PublicKeyTemplates.Esc2, PkiFindingCodes.AnyPurposeOrNoEku, PkiRepairKind.RemoveEnrollmentRights },
        { PublicKeyTemplates.Esc3, PkiFindingCodes.EnrollmentAgentTemplate, PkiRepairKind.RequireManagerApproval },
        { PublicKeyTemplates.Esc3, PkiFindingCodes.EnrollmentAgentTemplate, PkiRepairKind.RemoveEnrollmentRights },
        { PublicKeyTemplates.Esc3Target, PkiFindingCodes.EnrollmentAgentTargetTemplate, PkiRepairKind.RequireManagerApproval },
        { PublicKeyTemplates.Esc3Target, PkiFindingCodes.EnrollmentAgentTargetTemplate, PkiRepairKind.RemoveEnrollmentRights },
        { PublicKeyTemplates.Esc4, PkiFindingCodes.TemplateWriteable, PkiRepairKind.RemoveWriteRights },
        { PublicKeyTemplates.Esc9, PkiFindingCodes.NoSecurityExtensionClientAuth, PkiRepairKind.ClearNoSecurityExtension },
        { PublicKeyTemplates.Esc9, PkiFindingCodes.NoSecurityExtensionClientAuth, PkiRepairKind.RemoveEnrollmentRights },
        { PublicKeyTemplates.Esc13, PkiFindingCodes.IssuancePolicyLinkedToGroup, PkiRepairKind.RemoveEnrollmentRights },
        { PublicKeyTemplates.Esc15, PkiFindingCodes.SchemaV1EnrolleeSuppliesSubject, PkiRepairKind.RemoveEnrollmentRights },
        { PublicKeyTemplates.Esc17, PkiFindingCodes.EnrolleeSuppliesSubjectServerAuth, PkiRepairKind.RequireManagerApproval },
        { PublicKeyTemplates.Esc17, PkiFindingCodes.EnrolleeSuppliesSubjectServerAuth, PkiRepairKind.ClearSubjectFromRequest },
        { PublicKeyTemplates.Esc17, PkiFindingCodes.EnrolleeSuppliesSubjectServerAuth, PkiRepairKind.RequireAuthorizedSignature },
        { PublicKeyTemplates.Esc17, PkiFindingCodes.EnrolleeSuppliesSubjectServerAuth, PkiRepairKind.RemoveEnrollmentRights },
    };

    [Theory]
    [MemberData(nameof(Repairs))]
    public async Task EachRepair_RemovesItsFinding_AndRollbackBringsTheTemplateBack(string cn, string code, PkiRepairKind kind)
    {
        var settings = _fixture.Settings(cn);
        var aces = _fixture.AceSet(cn);
        var owner = _fixture.Owner(cn);
        var (plan, _) = await PlanFindingAsync(cn, code, kind);

        Assert.Empty(Errors(plan));
        Assert.Equal(1, plan.Plan.ExecutableCount);
        Assert.Equal(Session.Info.Server, plan.Plan.Server);
        Assert.Equal("Naprawa szablonu", plan.Plan.Title);
        Assert.Contains(PkiRepairWarningCode.CaReload, Codes(plan));
        var step = Assert.Single(Target(plan).Changes);
        Assert.Equal(PkiRepairRules.IsDaclRepair(kind) ? ChangeAction.ModifySecurity : ChangeAction.Modify, step.Action);
        // The warnings' rule agrees with the analyzer: a setting takes the finding away, a permission repair changes none.
        Assert.Equal(!PkiRepairRules.IsDaclRepair(kind), PkiRepairRules.SettingsRemoveFinding(code, plan.After!));

        var result = await _fixture.ExecuteAsync(plan.Plan);

        Assert.Equal(1, result.SucceededCount);
        Assert.DoesNotContain(await _fixture.FindingsAsync(cn), f => f.Code == code);
        Assert.Equal(owner, _fixture.Owner(cn));
        Assert.All(Session.Writes.Where(w => w.Modifications!.Any(m => m.Attribute == Attr.NtSecurityDescriptor)),
            w => Assert.Equal(SecurityDescriptorRights.Dacl, w.ModifyOptions!.SecurityDescriptorFlags));

        var undone = await _fixture.ExecuteRollbackAsync(result);

        Assert.Equal(1, undone.SucceededCount);
        Assert.Equal(settings, _fixture.Settings(cn));
        Assert.Equal(aces, _fixture.AceSet(cn));
        Assert.Contains(await _fixture.FindingsAsync(cn), f => f.Code == code);
    }

    [Theory]
    [InlineData(PublicKeyTemplates.Esc9, PkiFindingCodes.NoSecurityExtensionClientAuth, PkiFindingSeverity.Medium)]
    [InlineData(PublicKeyTemplates.Esc13, PkiFindingCodes.IssuancePolicyLinkedToGroup, PkiFindingSeverity.High)]
    public async Task Approval_OnTheFindingsItOnlyLowers_LeavesThemAndSaysSo(string cn, string code, PkiFindingSeverity lowered)
    {
        var (plan, _) = await PlanFindingAsync(cn, code, PkiRepairKind.RequireManagerApproval);

        Assert.Contains(PkiRepairWarningCode.ManagerApproval, Codes(plan));
        Assert.Contains(PkiRepairWarningCode.ApprovalLowersOnly, Codes(plan));
        Assert.False(PkiRepairRules.SettingsRemoveFinding(code, plan.After!));
        await _fixture.ExecuteAsync(plan.Plan);

        var finding = Assert.Single(await _fixture.FindingsAsync(cn), f => f.Code == code);
        Assert.Equal(lowered, finding.Severity);
        Assert.True(finding.Notes.HasFlag(PkiFindingNotes.ApprovalRequired));
    }

    [Theory]
    [InlineData(null, PkiRepairWarningCode.StillCanEnroll)]
    [InlineData(PkiRepairKind.RequireManagerApproval, PkiRepairWarningCode.StillCanEnrollFindingRemoved)]
    [InlineData(PkiRepairKind.ClearSubjectFromRequest, PkiRepairWarningCode.StillCanEnrollFindingRemoved)]
    [InlineData(PkiRepairKind.RequireAuthorizedSignature, PkiRepairWarningCode.StillCanEnrollFindingRemoved)]
    public async Task OthersStillEnrolling_SaysTheFindingStaysOnlyWhenNoSettingRemovesIt(PkiRepairKind? setting, PkiRepairWarningCode expected)
    {
        var cn = PublicKeyTemplates.Esc1;
        var code = PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth;
        _fixture.SetAces(cn, PkiRepairFixture.Enroll(_fixture.DomainUsers), PkiRepairFixture.Enroll(_fixture.ItSid));
        PkiRepairKind[] kinds = setting is { } chosen
            ? [chosen, PkiRepairKind.RemoveEnrollmentRights]
            : [PkiRepairKind.RemoveEnrollmentRights];

        var plan = await _fixture.PlanAsync(cn,
            _fixture.Request(cn, kinds) with { EnrollmentTrustees = [_fixture.DomainUsers], FindingCodes = [code] });

        Assert.Equal([_fixture.ItSid], Warning(plan, expected).Principals.Select(p => p.Sid));
        Assert.Single(plan.Warnings,
            w => w.Code is PkiRepairWarningCode.StillCanEnroll or PkiRepairWarningCode.StillCanEnrollFindingRemoved);
        await _fixture.ExecuteAsync(plan.Plan);
        Assert.Equal(setting is null, (await _fixture.FindingsAsync(cn)).Any(f => f.Code == code));
    }

    [Theory]
    [InlineData(PublicKeyTemplates.Esc9, PkiFindingCodes.NoSecurityExtensionClientAuth, PkiRepairKind.ClearNoSecurityExtension)]
    [InlineData(PublicKeyTemplates.Esc9, PkiFindingCodes.NoSecurityExtensionClientAuth, PkiRepairKind.RemoveEnrollmentRights)]
    [InlineData(PublicKeyTemplates.Esc13, PkiFindingCodes.IssuancePolicyLinkedToGroup, PkiRepairKind.RemoveEnrollmentRights)]
    public async Task Approval_BesideARepairThatRemovesTheFinding_DoesNotSayItStays(string cn, string code, PkiRepairKind other)
    {
        var review = await _fixture.ReviewAsync();
        var trustees = review.Finding(cn, code).Principals.Select(p => p.Sid).ToList();
        var request = _fixture.Request(cn, PkiRepairKind.RequireManagerApproval, other) with
        {
            EnrollmentTrustees = other == PkiRepairKind.RemoveEnrollmentRights ? trustees : [],
            FindingCodes = [code],
        };

        var plan = await _fixture.PlanAsync(cn, request, review);

        Assert.Contains(PkiRepairWarningCode.ManagerApproval, Codes(plan));
        Assert.DoesNotContain(PkiRepairWarningCode.ApprovalLowersOnly, Codes(plan));
        await _fixture.ExecuteAsync(plan.Plan);
        Assert.DoesNotContain(await _fixture.FindingsAsync(cn), f => f.Code == code);
    }

    [Fact]
    public async Task Approval_OnEsc1_SetsTheFlagAndTheMinorRevision()
    {
        var (plan, _) = await PlanFindingAsync(PublicKeyTemplates.Esc1, PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth, PkiRepairKind.RequireManagerApproval);

        var flag = Change(plan, EnrollmentFlag);
        Assert.Equal(["0"], flag.OldValues);
        Assert.Equal(["2"], flag.NewValues);
        var minor = Change(plan, PkiAttributes.TemplateMinorRevision);
        Assert.Equal(["3"], minor.OldValues);
        Assert.Equal(["4"], minor.NewValues);
        Assert.False(plan.Before!.RequiresManagerApproval);
        Assert.True(plan.After!.RequiresManagerApproval);
        Assert.Equal((PublicKeyTemplates.Esc1, 4), (plan.After.Cn, plan.After.MinorRevision));
        Assert.Equal([PkiRepairWarningCode.ManagerApproval, PkiRepairWarningCode.CaReload], Codes(plan));
        Assert.Equal(plan.Impact.AccountsBefore, plan.Impact.AccountsAfter);
    }

    [Fact]
    public async Task ClearSubject_WritesSignedValues_WithTheUsersDirectoryPathAndUpn()
    {
        var (plan, _) = await PlanFindingAsync(PublicKeyTemplates.Esc1, PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth, PkiRepairKind.ClearSubjectFromRequest);

        var flag = Change(plan, NameFlag);
        Assert.Equal(["1"], flag.OldValues);
        Assert.Equal(["-2113929216"], flag.NewValues); // 0x82000000: directory path + UPN
        Assert.Contains(PkiRepairWarningCode.SubjectFromDirectory, Codes(plan));
    }

    [Theory]
    [InlineData(0x20260, 0x1, "402653184")] // computer template: DNS as CN and in the SAN (0x18000000)
    [InlineData(0x20220, unchecked((int)0x80000001), "-2147483648")] // a subject source is there: nothing is added
    [InlineData(0x20220, 0x02010001, "33554432")] // the SAN from AD stays, both supplied-subject bits go
    public async Task ClearSubject_AddsASubjectSourceOnlyWhenNoneIsLeft(int flags, int nameFlag, string expected)
    {
        var dn = _fixture.Dn(PublicKeyTemplates.Esc1);
        Session.SetValues(dn, "flags", flags);
        Session.SetValues(dn, NameFlag, nameFlag);

        var plan = await _fixture.PlanAsync(PublicKeyTemplates.Esc1, _fixture.Request(PublicKeyTemplates.Esc1, PkiRepairKind.ClearSubjectFromRequest));

        Assert.Equal([expected], Change(plan, NameFlag).NewValues);
    }

    [Fact]
    public async Task Signature_RequiresOneAgentSignature_AndRollbackClearsThePolicy()
    {
        var cn = PublicKeyTemplates.Esc1;
        var (plan, _) = await PlanFindingAsync(cn, PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth, PkiRepairKind.RequireAuthorizedSignature);

        Assert.Equal(["1"], Change(plan, PkiAttributes.RaSignature).NewValues);
        Assert.Equal([PkiFlags.CertificateRequestAgent], Change(plan, PkiAttributes.RaApplicationPolicies).NewValues);
        Assert.Contains(PkiRepairWarningCode.AuthorizedSignature, Codes(plan));
        var result = await _fixture.ExecuteAsync(plan.Plan);
        Assert.Equal(PkiFlags.CertificateRequestAgent, _fixture.Settings(cn).Policies);

        await _fixture.ExecuteRollbackAsync(result);

        Assert.Equal((string.Empty, "0"), (_fixture.Settings(cn).Policies, _fixture.Settings(cn).Signature));
    }

    [Fact]
    public async Task SettingsAndPermissions_AreTwoSteps_SettingsFirst()
    {
        var cn = PublicKeyTemplates.Esc1;
        var request = _fixture.Request(cn, PkiRepairKind.RemoveEnrollmentRights, PkiRepairKind.RequireManagerApproval, PkiRepairKind.RequireManagerApproval)
            with
        { EnrollmentTrustees = [_fixture.DomainUsers] };
        var plan = await _fixture.PlanAsync(cn, request);

        Assert.Equal([ChangeAction.Modify, ChangeAction.ModifySecurity], Target(plan).Changes.Select(c => c.Action));
        var security = Target(plan).Changes[1];
        Assert.True(security.Acl!.KeepsOrder);
        Assert.NotEmpty(security.AceRequirements);
        Assert.All(security.AceRequirements, r => Assert.False(r.Present));

        var result = await _fixture.ExecuteAsync(plan.Plan);
        Assert.Equal(1, result.SucceededCount);
        await _fixture.ExecuteRollbackAsync(result);
        Assert.Equal(["0"], Session.GetValues(_fixture.Dn(cn), EnrollmentFlag).OfType<string>());
        Assert.Contains(await _fixture.FindingsAsync(cn), f => f.Code == PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth);
    }

    // ---------------------------------------------------------------- the DACL

    [Fact]
    public async Task RemoveEnrollment_TakesEnrollAndAutoEnroll_AndKeepsReadAndOtherEntries()
    {
        var cn = PublicKeyTemplates.Esc1;
        _fixture.SetAces(cn,
            PkiRepairFixture.Enroll(_fixture.DomainUsers),
            PkiRepairFixture.AutoEnroll(_fixture.DomainUsers),
            new(FakeAce.AccessAllowed, 0, 0x20194, _fixture.DomainUsers), // read and every extended right
            PkiRepairFixture.Enroll(_fixture.DomainComputers));

        var plan = await _fixture.PlanAsync(cn,
            _fixture.Request(cn, PkiRepairKind.RemoveEnrollmentRights) with { EnrollmentTrustees = [_fixture.DomainUsers] });
        await _fixture.ExecuteAsync(plan.Plan);

        var mine = _fixture.Aces(cn).Where(a => a.Sid == _fixture.DomainUsers).ToList();
        Assert.Equal(0x20094, Assert.Single(mine).Mask); // the plain entry keeps the read rights only
        Assert.Contains(_fixture.Aces(cn), a => a.Sid == _fixture.DomainComputers);
        Assert.Equal([_fixture.DomainComputers], plan.Impact.StillEnrolling.Select(p => p.Sid));
        Assert.Equal([_fixture.DomainUsers], plan.Impact.LosingEnrollment.Select(p => p.Sid));
        Assert.Equal([PkiRepairWarningCode.LosesEnrollment, PkiRepairWarningCode.StillCanEnroll, PkiRepairWarningCode.CaReload], Codes(plan));
    }

    [Fact]
    public async Task RemoveWrite_FromFullControl_KeepsReadAndControlAccess()
    {
        var cn = PublicKeyTemplates.Esc4;
        _fixture.SetAces(cn, FakeAce.FullControl(PkiRepairFixture.AuthenticatedUsers));

        var plan = await _fixture.PlanAsync(cn,
            _fixture.Request(cn, PkiRepairKind.RemoveWriteRights) with { WriteTrustees = [PkiRepairFixture.AuthenticatedUsers] });
        Assert.Empty(Errors(plan));
        await _fixture.ExecuteAsync(plan.Plan);

        // Read, ReadControl and control access (enrollment) stay: 0x20194.
        Assert.Contains(_fixture.Aces(cn), a => a.Sid == PkiRepairFixture.AuthenticatedUsers && a.Mask == 0x20194);
        Assert.All(_fixture.Aces(cn).Where(a => a.Sid == PkiRepairFixture.AuthenticatedUsers), a => Assert.Equal(0, a.Mask & ~0x20194));
        Assert.Contains(plan.Impact.StillEnrolling, p => p.Sid == PkiRepairFixture.AuthenticatedUsers);
        Assert.Empty(plan.Impact.StillWriting);
        Assert.DoesNotContain(PkiRepairWarningCode.StillCanWrite, Codes(plan));
        Assert.Equal([PkiRepairFixture.AuthenticatedUsers],
            Warning(plan, PkiRepairWarningCode.KeepsEnrollment).Principals.Select(p => p.Sid));
        Assert.DoesNotContain(Codes(plan),
            c => c is PkiRepairWarningCode.StillCanEnroll or PkiRepairWarningCode.StillCanEnrollFindingRemoved);
    }

    [Fact]
    public async Task RemoveWrite_FromOneWhoCannotEnroll_DoesNotSayTheyStillCan()
    {
        var cn = PublicKeyTemplates.Esc4;
        _fixture.SetAces(cn,
            new(FakeAce.AccessAllowed, 0, 0x200B4, _fixture.ItSid), // read and write every property
            PkiRepairFixture.Enroll(_fixture.DomainUsers)); // somebody else enrolls

        var plan = await _fixture.PlanAsync(cn,
            _fixture.Request(cn, PkiRepairKind.RemoveWriteRights) with { WriteTrustees = [_fixture.ItSid] });

        Assert.Empty(Errors(plan));
        Assert.Contains(plan.Impact.StillEnrolling, p => p.Sid == _fixture.DomainUsers);
        Assert.DoesNotContain(PkiRepairWarningCode.KeepsEnrollment, Codes(plan));
    }

    [Fact]
    public async Task RemoveEnrollment_FromFullControl_WarnsThatTheyCanGiveItBack()
    {
        var cn = PublicKeyTemplates.Esc1;
        _fixture.SetAces(cn, FakeAce.FullControl(_fixture.ItSid));

        var plan = await _fixture.PlanAsync(cn,
            _fixture.Request(cn, PkiRepairKind.RemoveEnrollmentRights) with { EnrollmentTrustees = [_fixture.ItSid] });

        Assert.Equal([_fixture.ItSid], Warning(plan, PkiRepairWarningCode.StillCanWrite).Principals.Select(p => p.Sid));
    }

    [Fact]
    public async Task Inherited_Inheriting_AndDenyEntries_AreNeverTouched()
    {
        var cn = PublicKeyTemplates.Esc1;
        var enrollment = FakeDirectoryBuilder.AclGuids.CertificateEnrollment;
        var sales = Session.Snapshot(_fixture.Company.GroupSales)!.ObjectSid!;
        _fixture.SetAces(cn,
            new(FakeAce.AccessDeniedObject, 0, 0x100, sales, enrollment),
            PkiRepairFixture.Enroll(_fixture.DomainUsers),
            new(FakeAce.AccessAllowedObject, 0x10, 0x100, _fixture.DomainUsers, enrollment), // inherited
            new(FakeAce.AccessAllowedObject, 0x02, 0x100, _fixture.ItSid, enrollment)); // inheriting

        var plan = await _fixture.PlanAsync(cn, _fixture.Request(cn, PkiRepairKind.RemoveEnrollmentRights) with
        {
            EnrollmentTrustees = [_fixture.DomainUsers, _fixture.ItSid, sales],
        });
        var removed = Assert.Single(Target(plan).Changes).Acl!.Removed;

        Assert.Equal([_fixture.DomainUsers], removed.Select(a => a.TrusteeSid));
        await _fixture.ExecuteAsync(plan.Plan);
        var left = _fixture.Aces(cn);
        Assert.Contains(left, a => a.IsDeny && a.Sid == sales);
        Assert.Contains(left, a => a.Sid == _fixture.DomainUsers && a.IsInherited);
        Assert.Contains(left, a => a.Sid == _fixture.ItSid && (a.Flags & 0x02) != 0);
        Assert.DoesNotContain(left, a => a.Sid == _fixture.DomainUsers && !a.IsInherited);

        // Both still enroll (the inherited and the inheriting entry), so the finding stays and the operator is told.
        Assert.Equal(plan.Impact.AccountsBefore, plan.Impact.AccountsAfter);
        Assert.Empty(plan.Impact.LosingEnrollment);
        Assert.Contains(_fixture.DomainUsers, Warning(plan, PkiRepairWarningCode.StillCanEnroll).Principals.Select(p => p.Sid));
        Assert.Contains(await _fixture.FindingsAsync(cn), f => f.Code == PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth);
    }

    [Theory]
    [InlineData(0x10, PkiRepairIssueCodes.InheritedOnly)]
    [InlineData(0x02, PkiRepairIssueCodes.InheritedOnly)]
    public async Task RightsFromElsewhereOnly_AreAnError(byte flags, string expected)
    {
        var cn = PublicKeyTemplates.Esc1;
        _fixture.SetAces(cn, new FakeAce(FakeAce.AccessAllowedObject, flags, 0x100, _fixture.DomainUsers, FakeDirectoryBuilder.AclGuids.CertificateEnrollment));

        var plan = await _fixture.PlanAsync(cn,
            _fixture.Request(cn, PkiRepairKind.RemoveEnrollmentRights) with { EnrollmentTrustees = [_fixture.DomainUsers] });

        Assert.Equal([expected], Errors(plan));
        Assert.Empty(Target(plan).Changes);
        Assert.Equal(0, plan.Plan.ExecutableCount);
        Assert.False(plan.Impact.IsEvaluated);
        Assert.Null(plan.After);
    }

    [Fact]
    public async Task AChoiceWithoutAnEntry_IsOutOfDate()
    {
        var cn = PublicKeyTemplates.Esc1;

        var plan = await _fixture.PlanAsync(cn,
            _fixture.Request(cn, PkiRepairKind.RemoveEnrollmentRights) with { EnrollmentTrustees = [_fixture.DomainComputers] });

        Assert.Equal([PkiRepairIssueCodes.NothingToRemove], Errors(plan));
    }

    [Fact]
    public async Task Tier0_IsNeverStripped()
    {
        var cn = PublicKeyTemplates.Esc1;

        var plan = await _fixture.PlanAsync(cn,
            _fixture.Request(cn, PkiRepairKind.RemoveEnrollmentRights) with { EnrollmentTrustees = [_fixture.DomainAdmins, _fixture.DomainUsers] });

        Assert.Equal([PkiRepairIssueCodes.Tier0Trustee], Errors(plan));
        Assert.DoesNotContain(Target(plan).Changes, c => c.Acl!.Removed.Any(a => a.TrusteeSid == _fixture.DomainAdmins));
        Assert.Equal(0, plan.Plan.ExecutableCount);
    }

    [Fact]
    public async Task AnAccountThatReachesTier0_IsFoundByThePlannersOwnAccountPass()
    {
        var cn = PublicKeyTemplates.Esc1;
        var review = await _fixture.ReviewAsync(); // read before the account is named in the DACL
        var jan = Session.Snapshot(_fixture.Company.JanKowalski)!.ObjectSid!;
        _fixture.Builder.AddMembers(_fixture.Builder.DomainAdminsDn, _fixture.Company.JanKowalski);
        _fixture.SetAces(cn, PkiRepairFixture.Enroll(jan), PkiRepairFixture.Enroll(_fixture.DomainUsers));

        var plan = await _fixture.PlanAsync(cn,
            _fixture.Request(cn, PkiRepairKind.RemoveEnrollmentRights) with { EnrollmentTrustees = [jan] }, review);

        Assert.Equal([PkiRepairIssueCodes.Tier0Trustee], Errors(plan));
    }

    [Fact]
    public async Task APermissionRepairWithoutAChoice_IsAnError()
    {
        var cn = PublicKeyTemplates.Esc4;

        var plan = await _fixture.PlanAsync(cn, _fixture.Request(cn, PkiRepairKind.RemoveWriteRights));

        Assert.Equal([PkiRepairIssueCodes.NoTrustee], Errors(plan));
    }

    [Fact]
    public async Task NobodyAtAll_OrTier0Only_IsSaid()
    {
        var cn = PublicKeyTemplates.Esc1;
        var request = _fixture.Request(cn, PkiRepairKind.RemoveEnrollmentRights) with { EnrollmentTrustees = [_fixture.DomainUsers] };
        var tier0 = await _fixture.PlanAsync(cn, request);
        _fixture.Builder.SetSecurityDescriptor(_fixture.Dn(cn), _fixture.DomainAdmins,
            new FakeAce(FakeAce.AccessAllowed, 0, 0x20094, PkiRepairFixture.AuthenticatedUsers), PkiRepairFixture.Enroll(_fixture.DomainUsers));
        var nobody = await _fixture.PlanAsync(cn, request);

        Assert.True(tier0.Impact.AccountsAfter > 0);
        Assert.Contains(PkiRepairWarningCode.OnlyTier0CanEnroll, Codes(tier0));
        Assert.DoesNotContain(PkiRepairWarningCode.NobodyCanEnroll, Codes(tier0));
        Assert.Equal(0, nobody.Impact.AccountsAfter);
        Assert.Contains(PkiRepairWarningCode.NobodyCanEnroll, Codes(nobody));
        var losing = Warning(nobody, PkiRepairWarningCode.LosesEnrollment);
        Assert.True(losing.AccountsBefore > 0);
        Assert.Equal(0, losing.AccountsAfter);
        Assert.True(Assert.Single(losing.Principals).AccountCount > 0);
    }

    // ---------------------------------------------------------------- concurrency

    [Fact]
    public async Task AFlagChangedAfterThePreview_IsAConflict_AndNothingElseIsWritten()
    {
        var cn = PublicKeyTemplates.Esc1;
        var plan = await _fixture.PlanAsync(cn, _fixture.Request(cn, PkiRepairKind.RequireManagerApproval, PkiRepairKind.RemoveEnrollmentRights)
            with
        { EnrollmentTrustees = [_fixture.DomainUsers] });
        var aces = _fixture.AceSet(cn);
        Session.SetValues(_fixture.Dn(cn), EnrollmentFlag, 0x20);

        var result = await _fixture.ExecuteAsync(plan.Plan);

        Assert.Equal(1, result.FailedCount);
        var failed = result.Objects[0].Changes.Single(c => !c.Succeeded);
        Assert.StartsWith(BatchExecutor.ConflictMessagePrefix, failed.ErrorMessage, StringComparison.Ordinal);
        Assert.Equal(["32"], Session.GetValues(_fixture.Dn(cn), EnrollmentFlag).OfType<string>());
        Assert.Equal("3", _fixture.Settings(cn).Minor);
        Assert.Equal(aces, _fixture.AceSet(cn));
    }

    [Fact]
    public async Task ADaclChangedAfterThePreview_IsReadAgain()
    {
        var cn = PublicKeyTemplates.Esc1;
        var plan = await _fixture.PlanAsync(cn,
            _fixture.Request(cn, PkiRepairKind.RemoveEnrollmentRights) with { EnrollmentTrustees = [_fixture.DomainUsers] });
        _fixture.SetAces(cn,
            PkiRepairFixture.Enroll(_fixture.DomainUsers),
            PkiRepairFixture.AutoEnroll(_fixture.DomainUsers), // added meanwhile: taken too
            PkiRepairFixture.Enroll(_fixture.DomainComputers)); // somebody else's: kept

        var result = await _fixture.ExecuteAsync(plan.Plan);

        Assert.Equal(1, result.SucceededCount);
        Assert.DoesNotContain(_fixture.Aces(cn), a => a.Sid == _fixture.DomainUsers);
        Assert.Contains(_fixture.Aces(cn), a => a.Sid == _fixture.DomainComputers);

        // The rollback gives back what the run took, including the entry added after the preview.
        await _fixture.ExecuteRollbackAsync(result);
        Assert.Equal(2, _fixture.Aces(cn).Count(a => a.Sid == _fixture.DomainUsers));
    }

    // ---------------------------------------------------------------- blockers and refusals

    [Fact]
    public async Task WithoutTheRightsToWrite_ThePlanDoesNotRun()
    {
        var cn = PublicKeyTemplates.Esc1;
        Session.SetPermissions(_fixture.Dn(cn), new EffectivePermissions { IsKnown = true });
        var request = _fixture.Request(cn, PkiRepairKind.RequireManagerApproval, PkiRepairKind.RemoveEnrollmentRights)
            with
        { EnrollmentTrustees = [_fixture.DomainUsers] };

        var plan = await _fixture.PlanAsync(cn, request);

        Assert.Equal([IssueCodes.NotWritable, IssueCodes.NotWritable, IssueCodes.SecurityNotWritable], Errors(plan));
        Assert.Equal(
            [EnrollmentFlag, PkiAttributes.TemplateMinorRevision],
            Target(plan).Changes[0].Issues.Select(i => i.Attribute!));
        Assert.Equal(0, plan.Plan.ExecutableCount);
        await _fixture.ExecuteAsync(plan.Plan);
        Assert.Empty(Session.Writes);
    }

    [Fact]
    public async Task WithTheRightsToWriteTheAttributesAndTheDacl_ThePlanRuns()
    {
        var cn = PublicKeyTemplates.Esc1;
        Session.SetPermissions(_fixture.Dn(cn), new EffectivePermissions
        {
            IsKnown = true,
            WritableAttributes = new HashSet<string>([EnrollmentFlag, PkiAttributes.TemplateMinorRevision], StringComparer.OrdinalIgnoreCase),
            SecurityDescriptorRights = SecurityDescriptorRights.Dacl,
        });

        var plan = await _fixture.PlanAsync(cn, _fixture.Request(cn, PkiRepairKind.RequireManagerApproval, PkiRepairKind.RemoveEnrollmentRights)
            with
        { EnrollmentTrustees = [_fixture.DomainUsers] });

        Assert.Empty(Errors(plan));
    }

    [Fact]
    public async Task OnlyACertificateTemplateOfTheContainer_IsPlanned()
    {
        var other = "CN=Kontener," + _fixture.Builder.CertificateTemplatesDn;
        await Session.AddAsync(other, new Dictionary<string, IReadOnlyList<object>> { [Attr.ObjectClass] = ["top", "container"] }, Ct);
        var review = await _fixture.ReviewAsync();
        async Task<PkiRepairPlan> Plan(string dn) => await PkiRepairPlanner.PlanAsync(
            Session, new PkiRepairRequest(dn, [PkiRepairKind.RequireManagerApproval]), review.Context, null, Ct);

        var outside = await Plan(_fixture.Sample.NtAuth);
        var notATemplate = await Plan(other);
        var missing = await Plan("CN=Nie-Ma," + _fixture.Builder.CertificateTemplatesDn);
        var nested = await Plan("CN=Zagnieżdżony,CN=" + PublicKeyTemplates.Esc1 + "," + _fixture.Builder.CertificateTemplatesDn);
        var invalid = await Plan("nie-dn");

        Assert.Equal([PkiRepairIssueCodes.NotATemplate], Errors(outside));
        Assert.Equal([PkiRepairIssueCodes.NotATemplate], Errors(notATemplate));
        Assert.Equal([IssueCodes.NotFound], Errors(missing));
        Assert.Equal([PkiRepairIssueCodes.NotATemplate], Errors(nested));
        Assert.Equal([PkiRepairIssueCodes.NotATemplate], Errors(invalid));
        Assert.All(new[] { outside, notATemplate, missing, nested, invalid }, p =>
        {
            Assert.Empty(Target(p).Changes);
            Assert.Equal(0, p.Plan.ExecutableCount);
        });
        Assert.DoesNotContain(Session.Operations, o => o.Kind == FakeOperationKind.Modify);
    }

    [Fact]
    public async Task ATemplateWithoutReadablePermissions_IsRefused()
    {
        var cn = PublicKeyTemplates.Esc1;
        var review = await _fixture.ReviewAsync();
        Session.SetValues(_fixture.Dn(cn), Attr.NtSecurityDescriptor);

        var plan = await _fixture.PlanAsync(cn, _fixture.Request(cn, PkiRepairKind.RequireManagerApproval), review);

        Assert.Equal([IssueCodes.SecurityNotReadable], Errors(plan));
        Assert.NotNull(plan.Before);
    }

    [Fact]
    public async Task ARepairAlreadyDone_IsInformation_AndNothingIsWritten()
    {
        var cn = PublicKeyTemplates.Esc1Safe;

        var plan = await _fixture.PlanAsync(cn, _fixture.Request(cn, PkiRepairKind.RequireManagerApproval));

        var issue = Assert.Single(Target(plan).Issues);
        Assert.Equal((PkiRepairIssueCodes.AlreadySet, IssueSeverity.Info), (issue.Code, issue.Severity));
        Assert.True(Target(plan).IsNoOp);
        Assert.Equal((0, 1), (plan.Plan.ExecutableCount, plan.Plan.NoOpCount));
        Assert.Empty(plan.Warnings);
    }

    [Theory]
    [InlineData(PublicKeyTemplates.Esc15, PkiRepairKind.RequireManagerApproval, PkiRepairIssueCodes.TemplateVersion)]
    [InlineData(PublicKeyTemplates.Esc15, PkiRepairKind.ClearSubjectFromRequest, PkiRepairIssueCodes.TemplateVersion)]
    [InlineData(PublicKeyTemplates.Esc3TargetSafe, PkiRepairKind.RequireAuthorizedSignature, PkiRepairIssueCodes.AlreadySet)]
    public async Task ARepairTheVersionDoesNotAllow_IsAnError(string cn, PkiRepairKind kind, string code)
    {
        var plan = await _fixture.PlanAsync(cn, _fixture.Request(cn, kind));

        Assert.Equal(code, Assert.Single(Target(plan).Issues).Code);
        Assert.Empty(Target(plan).Changes);
    }

    [Fact]
    public async Task ASignaturePolicyTheTemplateAlreadyNames_IsNotRewritten()
    {
        var cn = PublicKeyTemplates.Esc1;
        Session.SetValues(_fixture.Dn(cn), PkiAttributes.RaApplicationPolicies, "1.3.6.1.4.1.311.10.3.4");

        var plan = await _fixture.PlanAsync(cn, _fixture.Request(cn, PkiRepairKind.RequireAuthorizedSignature));

        Assert.Equal([PkiRepairIssueCodes.ExistingSignaturePolicy], Errors(plan));
    }

    [Fact]
    public async Task AnUnpublishedTemplate_SaysSo()
    {
        var (plan, _) = await PlanFindingAsync(
            PublicKeyTemplates.Esc1NotPublished, PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth, PkiRepairKind.RequireManagerApproval);

        Assert.Contains(PkiRepairWarningCode.NotPublished, Codes(plan));
        Assert.DoesNotContain(PkiRepairWarningCode.ApprovalLowersOnly, Codes(plan));
    }

    [Fact]
    public async Task APlanWithoutARepair_IsAProgrammingError_AndCancellationStops()
    {
        var review = await _fixture.ReviewAsync();
        var dn = _fixture.Dn(PublicKeyTemplates.Esc1);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            PkiRepairPlanner.PlanAsync(Session, new PkiRepairRequest(dn, []), review.Context, null, Ct));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            PkiRepairPlanner.PlanAsync(Session, new PkiRepairRequest(dn, [PkiRepairKind.RequireManagerApproval]), review.Context, null, cancelled.Token));
    }

    [Fact]
    public async Task TheAccountPass_ReportsProgress_AndToStringsCarryCountsOnly()
    {
        var cn = PublicKeyTemplates.Esc1;
        var review = await _fixture.ReviewAsync();
        var progress = new SynchronousProgress();

        var plan = await PkiRepairPlanner.PlanAsync(Session, _fixture.Request(cn, PkiRepairKind.RemoveEnrollmentRights)
            with
        { EnrollmentTrustees = [_fixture.DomainUsers] }, review.Context, progress, Ct);

        Assert.True(progress.Accounts > 0);
        var text = string.Join(" ", plan.ToString(), plan.Impact, plan.Plan.Objects[0].Changes[0], string.Join(" ", plan.Warnings.Select(w => w.ToString())));
        Assert.DoesNotContain("S-1-5", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Domain Users", text, StringComparison.Ordinal);
        Assert.DoesNotContain("DC=", text, StringComparison.Ordinal);
    }

    private sealed class SynchronousProgress : IProgress<PkiExpansionProgress>
    {
        public int Accounts { get; private set; }

        public void Report(PkiExpansionProgress value) => Accounts = value.Accounts;
    }
}
