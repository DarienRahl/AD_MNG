using AdMng.Core.ActiveDirectory;
using AdMng.Core.Audit;
using AdMng.Core.Batch;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Repair;
using AdMng.Core.PrivilegedAccess;
using AdMng.Core.Security;
using AdMng.Testing;
using AdMng.Testing.Pki;

namespace AdMng.Core.Tests.Pki;

/// <summary>
/// The P1 sample with its AD CS security review (read as the window reads it: overview, expansion, ESC analyzer), the repair
/// planner and the batch engine, on the fake directory (docs/dev/p3-pki-remediation.md 7).
/// </summary>
internal sealed class PkiRepairFixture
{
    public static readonly BatchOptions Fast = new() { InitialRetryDelay = TimeSpan.FromMilliseconds(1) };

    public PkiRepairFixture()
    {
        Time = new ManualTimeProvider();
        Builder = new FakeDirectoryBuilder(timeProvider: Time);
        Company = Builder.AddSampleCompany();
        Sample = Builder.AddPublicKeySample(Company);
    }

    public ManualTimeProvider Time { get; }

    public FakeDirectoryBuilder Builder { get; }

    public SampleCompany Company { get; }

    public PublicKeySample Sample { get; }

    public InMemoryAuditLog Audit { get; } = new();

    public FakeDirectorySession Session => Builder.Session;

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    public string DomainUsers => Builder.DomainSid + "-513";

    public string DomainComputers => Builder.DomainSid + "-515";

    public string DomainAdmins => Builder.DomainSid + "-512";

    public string ItSid => Session.Snapshot(Company.GroupIt)!.ObjectSid!;

    public static string AuthenticatedUsers => "S-1-5-11";

    public string Dn(string cn) => Sample.Template(cn);

    /// <summary>The attributes a repair may write, and what it must leave behind.</summary>
    public (string? Name, string? Enrollment, string? Signature, string Policies, string? Minor) Settings(string cn)
    {
        var template = Session.Snapshot(Dn(cn))!;
        return (
            template.GetString(PkiAttributes.CertificateNameFlag),
            template.GetString(PkiAttributes.EnrollmentFlag),
            template.GetString(PkiAttributes.RaSignature),
            string.Join("|", template.GetStrings(PkiAttributes.RaApplicationPolicies)),
            template.GetString(PkiAttributes.TemplateMinorRevision));
    }

    public byte[] Descriptor(string cn) => (byte[])Session.Snapshot(Dn(cn))!.Attributes[Attr.NtSecurityDescriptor][0];

    public IReadOnlyList<SecurityDescriptorAce> Aces(string cn)
    {
        Assert.True(SecurityDescriptorSummary.TryParse(Descriptor(cn), out var summary));
        return summary!.Aces;
    }

    /// <summary>Every entry as text, sorted: the order among the explicit allow entries may change on rollback.</summary>
    public string[] AceSet(string cn) =>
        [.. Aces(cn).Select(a => $"{a.Type}/{a.Flags}/{a.Mask:X}/{a.Sid}/{a.ObjectType}/{a.InheritedObjectType}").Order(StringComparer.Ordinal)];

    public string Owner(string cn)
    {
        Assert.True(SecurityDescriptorSummary.TryParse(Descriptor(cn), out var summary));
        return summary!.Owner!;
    }

    /// <summary>A template with the given entries after the default ones (Domain Admins own it and have full control).</summary>
    public void SetAces(string cn, params FakeAce[] extra) =>
        Builder.SetSecurityDescriptor(Dn(cn), DomainAdmins,
            [FakeAce.FullControl(DomainAdmins), new(FakeAce.AccessAllowed, 0, 0x20094, AuthenticatedUsers), .. extra]);

    public static FakeAce Enroll(string sid) => FakeAce.ExtendedRight(sid, FakeDirectoryBuilder.AclGuids.CertificateEnrollment);

    public static FakeAce AutoEnroll(string sid) => FakeAce.ExtendedRight(sid, FakeDirectoryBuilder.AclGuids.CertificateAutoEnrollment);

    /// <summary>The review as the window runs it: overview, one expansion, the ESC read and the analysis.</summary>
    public async Task<Review> ReviewAsync()
    {
        var snapshot = await PkiOverviewReader.ReadAsync(Session, new PkiReadOptions(), null, Ct);
        var options = new PrivilegedAccessOptions { DomainSid = Builder.DomainSid, RootDomainSid = Builder.DomainSid };
        var graph = await GroupGraph.ReadAsync(Session, null, 500, Ct);
        var types = await AclObjectTypes.ReadAsync(Session, 500, Ct);
        var classifier = new PrincipalClassifier(Builder.DomainSid, Builder.DomainSid, options, graph,
            [.. snapshot.EnterpriseCas.Select(ca => ca.ComputerSid).OfType<string>()]);
        var expansion = await TemplateRightsEvaluator.ExpandAsync(Session, snapshot.Templates, new PkiExpansionContext(graph, types, classifier, options), null, Ct);
        var scan = new PrivilegeScanContext { Session = Session, Groups = graph, Options = options, Now = PkiSamples.Now };
        var esc = await PkiEscReader.ReadAsync(scan, snapshot, expansion, new PkiEscReadOptions(), null, Ct);
        return new Review(
            snapshot,
            PkiEscAnalyzer.Analyze(esc),
            new PkiRepairContext(types, expansion.Classifier!, graph, snapshot.EnterpriseCas) { Time = Time });
    }

    public async Task<PkiRepairPlan> PlanAsync(string cn, PkiRepairRequest request, Review? review = null)
    {
        var context = (review ?? await ReviewAsync()).Context;
        Assert.Equal(Dn(cn), request.TemplateDn);
        return await PkiRepairPlanner.PlanAsync(Session, request, context, null, Ct);
    }

    public PkiRepairRequest Request(string cn, params PkiRepairKind[] kinds) => new(Dn(cn), kinds) { Title = "Naprawa szablonu" };

    public Task<BatchResult> ExecuteAsync(ChangePlan plan) => new BatchExecutor(Audit, Time).ExecuteAsync(Session, plan, Fast, null, Ct);

    public async Task<BatchResult> ExecuteRollbackAsync(BatchResult result) =>
        await ExecuteAsync(new RollbackPlanner().CreateRollbackPlan(result));

    /// <summary>The findings of one template.</summary>
    public async Task<IReadOnlyList<PkiFinding>> FindingsAsync(string cn)
    {
        var review = await ReviewAsync();
        var id = review.Snapshot.Templates.Single(t => t.Cn == cn).ObjectGuid;
        return [.. review.Result.Where(f => f.ObjectId == id)];
    }

    public sealed record Review(PkiSnapshot Snapshot, PkiEscResult Result, PkiRepairContext Context)
    {
        public CertificateTemplate Template(string cn) => Snapshot.Templates.Single(t => t.Cn == cn);

        public PkiFinding Finding(string cn, string code) =>
            Assert.Single(Result, f => f.Code == code && f.ObjectId == Template(cn).ObjectGuid);
    }
}
