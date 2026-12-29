using AdMng.Core.ActiveDirectory;
using AdMng.Core.Audit;
using AdMng.Core.Batch;
using AdMng.Core.MailAddresses;
using AdMng.Core.Schema;
using AdMng.Core.Security;
using AdMng.Core.Templates;
using AdMng.Testing;

namespace AdMng.Core.Tests.MailAddresses;

/// <summary>
/// The sample company with the Exchange mail attributes in the schema and a forest of one domain (its crossRef), plus
/// the planner, executor and rollback planner of the mail tests.
/// </summary>
internal sealed class MailTestBed
{
    private static readonly BatchOptions Fast = new() { InitialRetryDelay = TimeSpan.FromMilliseconds(1) };

    private readonly ManualTimeProvider _time = new();

    private readonly Func<SchemaCatalog> _schema;

    public MailTestBed()
        : this(() => FakeSchema.CreateForMail())
    {
    }

    /// <param name="schema">The schema of every domain of the forest.</param>
    public MailTestBed(Func<SchemaCatalog> schema)
    {
        _schema = schema;
        Builder = new FakeDirectoryBuilder(schema: schema(), timeProvider: _time);
        Company = Builder.AddSampleCompany();
        Builder.AddContainer("Configuration", Builder.DomainDn);
        Builder.AddContainer("Partitions", ConfigurationDn);
        AddDomain("CONTOSO", "contoso.test", Builder.DomainDn);
    }

    public FakeDirectoryBuilder Builder { get; }

    public SampleCompany Company { get; }

    public FakeDirectorySession Session => Builder.Session;

    public string ConfigurationDn => Session.Info.ConfigurationNamingContext;

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ChangePlanner Planner => new(new TemplateEngine(), new PasswordGenerator(), _time);

    /// <summary>A crossRef of a domain in the forest's partitions (the address checks read them).</summary>
    public void AddDomain(string name, string dnsRoot, string namingContext) =>
        Session.Seed($"CN={name},CN=Partitions,{ConfigurationDn}", new Dictionary<string, object?>
        {
            [Attr.ObjectClass] = new[] { "top", "crossRef" },
            ["systemFlags"] = 3,
            ["dnsRoot"] = dnsRoot,
            ["nCName"] = namingContext,
        });

    /// <summary>A child domain of the forest, registered in the partitions of the root domain.</summary>
    public FakeDirectoryBuilder AddChildDomain()
    {
        var child = new FakeDirectoryBuilder("child.contoso.test", schema: _schema(), timeProvider: _time,
            guidNamespace: 7, domainSid: "S-1-5-21-1-2-3");
        AddDomain("CHILD", "child.contoso.test", child.DomainDn);
        return child;
    }

    public Task<ChangePlan> PlanAsync(IReadOnlyList<string> targets, params BatchOperation[] operations) =>
        PlanAsync(targets, null, operations);

    public Task<ChangePlan> PlanAsync(IReadOnlyList<string> targets, PlanningOptions? options, params BatchOperation[] operations) =>
        Planner.PlanAsync(Session, new BatchRequest(targets, operations) { Title = "Mail" }, options, null, Ct);

    public async Task<ObjectPlan> PlanOneAsync(string target, params BatchOperation[] operations) =>
        Assert.Single((await PlanAsync([target], operations)).Objects);

    public async Task<ObjectPlan> PlanOneAsync(string target, PlanningOptions options, params BatchOperation[] operations) =>
        Assert.Single((await PlanAsync([target], options, operations)).Objects);

    public Task<BatchResult> ExecuteAsync(ChangePlan plan) =>
        new BatchExecutor(new InMemoryAuditLog(), _time).ExecuteAsync(Session, plan, Fast, null, Ct);

    /// <summary>Plans, executes (everything succeeds) and returns the result.</summary>
    public async Task<BatchResult> RunAsync(IReadOnlyList<string> targets, params BatchOperation[] operations)
    {
        var plan = await PlanAsync(targets, operations);
        Assert.Equal(0, plan.ErrorCount);
        var result = await ExecuteAsync(plan);
        Assert.Equal(0, result.FailedCount);
        return result;
    }

    public async Task UndoAsync(BatchResult result)
    {
        var undone = await ExecuteAsync(new RollbackPlanner().CreateRollbackPlan(result));
        Assert.Equal(0, undone.FailedCount);
    }

    public void SetProxy(string dn, params string[] values) => Session.SetValues(dn, Attr.ProxyAddresses, values);

    public string[] Proxy(string dn) => [.. Session.GetValues(dn, Attr.ProxyAddresses)];

    public string? Mail(string dn) => Session.GetValues(dn, Attr.Mail) is [var mail] ? mail : null;

    public static IEnumerable<ValidationIssue> Issues(ObjectPlan plan) => plan.Issues.Concat(plan.Changes.SelectMany(c => c.Issues));

    public static ValidationIssue Issue(ObjectPlan plan, string code) => Assert.Single(Issues(plan), i => i.Code == code);

    public static bool Has(ObjectPlan plan, string code) => Issues(plan).Any(i => i.Code == code);

    /// <summary>The mail findings of an object, without the ordinary ones of the planner.</summary>
    public static string[] MailCodes(ObjectPlan plan) =>
        [.. Issues(plan).Select(i => i.Code).Where(MailIssueCodes.All.Contains).Order(StringComparer.Ordinal)];

    public static AttributeChange? Change(ObjectPlan plan, string attribute) =>
        plan.Changes.SelectMany(c => c.Attributes).SingleOrDefault(a => a.Attribute == attribute);

    public static AddMailAliasOperation Alias(string domain, string template = "") => new(new MailAddressPattern(template, domain));

    public static SetPrimaryMailOperation Primary(string domain, string template = "", bool keepOld = true) =>
        new(new MailAddressPattern(template, domain), keepOld);
}
