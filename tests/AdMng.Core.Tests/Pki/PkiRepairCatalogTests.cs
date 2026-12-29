using AdMng.Core.Pki;
using AdMng.Core.Pki.Repair;
using AdMng.Testing;

namespace AdMng.Core.Tests.Pki;

/// <summary>
/// The offers of the repair catalogue (docs/dev/p3-pki-remediation.md 1, 2 and 3.4): per finding code and template version,
/// the blockers, the principals and their preselection, on the P1 sample and its review.
/// </summary>
public sealed class PkiRepairCatalogTests
{
    private readonly PkiRepairFixture _fixture = new();

    private static string Describe(IReadOnlyList<PkiRepairOffer> offers) =>
        string.Join(", ", offers.Select(o => $"{o.Kind}:{o.Blocker}{(o.LowersOnly ? "(lowers)" : string.Empty)}"));

    private static IReadOnlyList<PkiRepairOffer> Offers(PkiRepairFixture.Review review, string cn, string code) =>
        PkiRepairCatalog.Offers(review.Finding(cn, code), review.Template(cn), review.Context.Types, review.Context.Classifier);

    [Theory]
    [InlineData(PublicKeyTemplates.Esc1, PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth,
        "RequireManagerApproval:None, ClearSubjectFromRequest:None, RequireAuthorizedSignature:None, RemoveEnrollmentRights:None")]
    [InlineData(PublicKeyTemplates.Esc17, PkiFindingCodes.EnrolleeSuppliesSubjectServerAuth,
        "RequireManagerApproval:None, ClearSubjectFromRequest:None, RequireAuthorizedSignature:None, RemoveEnrollmentRights:None")]
    [InlineData(PublicKeyTemplates.Esc2, PkiFindingCodes.AnyPurposeOrNoEku,
        "RequireManagerApproval:None, RequireAuthorizedSignature:None, RemoveEnrollmentRights:None")]
    [InlineData(PublicKeyTemplates.Esc3, PkiFindingCodes.EnrollmentAgentTemplate, "RequireManagerApproval:None, RemoveEnrollmentRights:None")]
    [InlineData(PublicKeyTemplates.Esc3Target, PkiFindingCodes.EnrollmentAgentTargetTemplate, "RequireManagerApproval:None, RemoveEnrollmentRights:None")]
    [InlineData(PublicKeyTemplates.Esc4, PkiFindingCodes.TemplateWriteable, "RemoveWriteRights:None")]
    [InlineData(PublicKeyTemplates.Esc9, PkiFindingCodes.NoSecurityExtensionClientAuth,
        "ClearNoSecurityExtension:None, RemoveEnrollmentRights:None, RequireManagerApproval:None(lowers)")]
    [InlineData(PublicKeyTemplates.Esc13, PkiFindingCodes.IssuancePolicyLinkedToGroup, "RemoveEnrollmentRights:None, RequireManagerApproval:None(lowers)")]
    [InlineData(PublicKeyTemplates.Esc15, PkiFindingCodes.SchemaV1EnrolleeSuppliesSubject,
        "RemoveEnrollmentRights:None, RequireManagerApproval:TemplateVersion(lowers), ClearSubjectFromRequest:TemplateVersion")]
    public async Task Offers_PerFindingCode(string cn, string code, string expected)
    {
        var review = await _fixture.ReviewAsync();

        Assert.Equal(expected, Describe(Offers(review, cn, code)));
    }

    [Fact]
    public async Task Trustees_AreThePrincipalsOutsideTier0_BroadOnesPreselected()
    {
        var review = await _fixture.ReviewAsync();

        var domainUsers = Assert.Single(Offers(review, PublicKeyTemplates.Esc1, PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth)
            .Single(o => o.Kind == PkiRepairKind.RemoveEnrollmentRights).Trustees);
        Assert.Equal((_fixture.DomainUsers, PrincipalClass.Broad, true), (domainUsers.Sid, domainUsers.Class, domainUsers.IsPreselected));
        Assert.Equal("Domain Users", domainUsers.Name);
        Assert.True(domainUsers.AccountCount > 0);

        var it = Assert.Single(Offers(review, PublicKeyTemplates.Esc2, PkiFindingCodes.AnyPurposeOrNoEku)
            .Single(o => o.Kind == PkiRepairKind.RemoveEnrollmentRights).Trustees);
        Assert.Equal((_fixture.ItSid, PrincipalClass.Other, false), (it.Sid, it.Class, it.IsPreselected));

        var writer = Assert.Single(Assert.Single(Offers(review, PublicKeyTemplates.Esc4, PkiFindingCodes.TemplateWriteable)).Trustees);
        Assert.Equal((PkiRepairFixture.AuthenticatedUsers, true), (writer.Sid, writer.IsPreselected));

        // Settings repairs name nobody.
        Assert.All(Offers(review, PublicKeyTemplates.Esc1, PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth)
            .Where(o => o.Kind != PkiRepairKind.RemoveEnrollmentRights), o => Assert.Empty(o.Trustees));
    }

    [Fact]
    public async Task FindingsAboutOtherObjects_AreNotRepairable()
    {
        var review = await _fixture.ReviewAsync();
        var others = review.Result.Where(f => f.Code is PkiFindingCodes.PkiObjectWriteable or PkiFindingCodes.WeakExplicitMapping).ToList();

        Assert.NotEmpty(others);
        Assert.All(others, f =>
        {
            Assert.False(PkiRepairCatalog.IsRepairable(f));
            Assert.Empty(PkiRepairCatalog.Offers(f, review.Template(PublicKeyTemplates.Esc1), review.Context.Types, review.Context.Classifier));
        });
        Assert.Empty(PkiRepairCatalog.KindsFor("something else"));
    }

    [Fact]
    public void Approval_OnlyLowersEsc9_Esc13_AndEsc15()
    {
        var lowering = PkiFindingCodes.All.Select(d => d.Code).Where(PkiRepairCatalog.ApprovalOnlyLowers);

        Assert.Equal(
            [PkiFindingCodes.NoSecurityExtensionClientAuth, PkiFindingCodes.IssuancePolicyLinkedToGroup, PkiFindingCodes.SchemaV1EnrolleeSuppliesSubject],
            lowering);
    }

    [Fact]
    public async Task Settings_AlreadySet_SchemaVersion_AndAPolicyForSignatures_AreBlockers()
    {
        var review = await _fixture.ReviewAsync();
        var template = review.Template(PublicKeyTemplates.Esc1);
        var finding = review.Finding(PublicKeyTemplates.Esc1, PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth);
        IReadOnlyList<PkiRepairOffer> For(CertificateTemplate changed) =>
            PkiRepairCatalog.Offers(finding, changed, review.Context.Types, review.Context.Classifier);
        PkiRepairBlocker Signature(CertificateTemplate changed) => For(changed).Single(o => o.Kind == PkiRepairKind.RequireAuthorizedSignature).Blocker;

        var done = For(template with { EnrollmentFlag = 0x2, NameFlag = 0x82000000, RaSignatures = 1 });
        Assert.All(done.Where(o => o.Kind != PkiRepairKind.RemoveEnrollmentRights), o => Assert.Equal(PkiRepairBlocker.AlreadySet, o.Blocker));

        Assert.Equal(PkiRepairBlocker.TemplateVersion, Signature(template with { SchemaVersion = 4 }));
        Assert.Equal(PkiRepairBlocker.TemplateVersion, Signature(template with { SchemaVersion = 1 }));
        Assert.Equal(PkiRepairBlocker.ExistingSignaturePolicy, Signature(template with { RaApplicationPolicies = ["1.2.3"] }));
        Assert.Equal(PkiRepairBlocker.ExistingSignaturePolicy, Signature(template with { RaIssuancePolicies = ["1.2.3"] }));

        // Version 1: the DACL repairs only.
        var version1 = For(template with { SchemaVersion = 1 });
        Assert.All(version1.Where(o => o.Kind != PkiRepairKind.RemoveEnrollmentRights), o => Assert.Equal(PkiRepairBlocker.TemplateVersion, o.Blocker));
        Assert.True(version1.Single(o => o.Kind == PkiRepairKind.RemoveEnrollmentRights).IsAvailable);
    }

    [Fact]
    public async Task WithoutPermissions_NothingIsOffered()
    {
        var review = await _fixture.ReviewAsync();
        var finding = review.Finding(PublicKeyTemplates.Esc1, PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth);

        var offers = PkiRepairCatalog.Offers(finding, review.Template(PublicKeyTemplates.Esc1) with { SecurityDescriptor = null },
            review.Context.Types, review.Context.Classifier);

        Assert.All(offers, o => Assert.Equal(PkiRepairBlocker.PermissionsNotReadable, o.Blocker));
        Assert.All(offers, o => Assert.False(o.IsAvailable));
    }

    [Theory]
    [InlineData("inherited")]
    [InlineData("inheriting")]
    [InlineData("tier 0 only")]
    [InlineData("deny only")]
    public async Task Enrollment_NothingEditable_SaysWhy(string variant)
    {
        var domainUsers = _fixture.DomainUsers;
        FakeAce[] aces = variant switch
        {
            "inherited" => [new(FakeAce.AccessAllowedObject, 0x10, 0x100, domainUsers, FakeDirectoryBuilder.AclGuids.CertificateEnrollment)],
            "inheriting" => [new(FakeAce.AccessAllowedObject, 0x02, 0x100, domainUsers, FakeDirectoryBuilder.AclGuids.CertificateEnrollment)],
            "tier 0 only" => [],
            _ => [new(FakeAce.AccessDeniedObject, 0, 0x100, domainUsers, FakeDirectoryBuilder.AclGuids.CertificateEnrollment)],
        };
        _fixture.SetAces(PublicKeyTemplates.Esc1, aces);
        var review = await _fixture.ReviewAsync();
        var finding = new PkiFinding(PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth, PkiFindingSeverity.Critical, PkiFindingArea.Template,
            review.Template(PublicKeyTemplates.Esc1).ObjectGuid, []);

        var offer = PkiRepairCatalog.Offers(finding, review.Template(PublicKeyTemplates.Esc1), review.Context.Types, review.Context.Classifier)
            .Single(o => o.Kind == PkiRepairKind.RemoveEnrollmentRights);

        var expected = variant is "inherited" or "inheriting" ? PkiRepairBlocker.InheritedOnly : PkiRepairBlocker.NothingToRemove;
        Assert.Equal(expected, offer.Blocker);
        Assert.Empty(offer.Trustees);
    }

    [Fact]
    public async Task Write_ByOwnershipOnly_IsByHand()
    {
        // Domain Users own the template and hold no write entry.
        _fixture.Builder.SetSecurityDescriptor(_fixture.Dn(PublicKeyTemplates.Esc4), _fixture.DomainUsers,
            FakeAce.FullControl(_fixture.DomainAdmins), new FakeAce(FakeAce.AccessAllowed, 0, 0x20094, PkiRepairFixture.AuthenticatedUsers));
        var review = await _fixture.ReviewAsync();

        var offer = Assert.Single(Offers(review, PublicKeyTemplates.Esc4, PkiFindingCodes.TemplateWriteable));

        Assert.Equal(PkiRepairBlocker.OwnerOnly, offer.Blocker);
    }

    [Fact]
    public async Task ToStrings_CarryCountsAndKindsOnly()
    {
        var review = await _fixture.ReviewAsync();
        var offers = Offers(review, PublicKeyTemplates.Esc1, PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth);
        var request = new PkiRepairRequest(_fixture.Dn(PublicKeyTemplates.Esc1), [PkiRepairKind.RemoveEnrollmentRights])
        {
            EnrollmentTrustees = [_fixture.DomainUsers],
        };

        var text = string.Join(" ", offers.Select(o => o.ToString()))
            + string.Join(" ", offers.SelectMany(o => o.Trustees).Select(t => t.ToString()))
            + request + review.Context;

        Assert.DoesNotContain("S-1-5", text, StringComparison.Ordinal);
        Assert.DoesNotContain("DC=", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Domain Users", text, StringComparison.Ordinal);
    }
}
