using AdMng.Core.ActiveDirectory;
using AdMng.Core.Audit;
using AdMng.Core.Batch;
using AdMng.Core.Batch.Quarantine;
using AdMng.Core.Model;
using AdMng.Core.Security;
using AdMng.Core.Templates;
using AdMng.Testing;

namespace AdMng.Core.Tests.Batch.Quarantine;

/// <summary>
/// The sample company with a quarantine OU and helpers for inactive accounts: the sample accounts were just created, so only
/// the accounts added here (created long ago) are candidates. Every account gets the default DACL of its class.
/// </summary>
internal sealed class QuarantineBed
{
    public static readonly DateTimeOffset Now = new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);

    private static readonly BatchOptions Fast = new() { InitialRetryDelay = TimeSpan.FromMilliseconds(1) };

    public QuarantineBed()
    {
        Time = new ManualTimeProvider(Now);
        Builder = new FakeDirectoryBuilder(timeProvider: Time);
        Company = Builder.AddSampleCompany();
        Builder.AddPermissionOptionSample(Company);
        Quarantine = Builder.AddOu("Kwarantanna", Company.CompanyOu);
        Builder.SetDefaultDacls(Quarantine, Builder.DomainControllersDn);
    }

    public ManualTimeProvider Time { get; }

    public FakeDirectoryBuilder Builder { get; }

    public SampleCompany Company { get; }

    public FakeDirectorySession Session => Builder.Session;

    public string Quarantine { get; }

    public InMemoryAuditLog Audit { get; } = new();

    public QuarantineCriteria Criteria => new() { BaseDn = Builder.DomainDn, QuarantineContainerDn = Quarantine };

    /// <summary>A user created long ago whose last logon was <paramref name="logonDaysAgo"/> days ago (null: never).</summary>
    public string AddInactiveUser(
        string givenName,
        string surname,
        int? logonDaysAgo = 200,
        string? parentDn = null,
        IReadOnlyDictionary<string, object?>? attributes = null)
    {
        var dn = Builder.AddUser(givenName, surname, parentDn ?? Company.ItOu, Merge(Old(logonDaysAgo), attributes));
        Builder.SetDefaultDacls(dn);
        return dn;
    }

    public string AddInactiveComputer(string name, IReadOnlyDictionary<string, object?>? attributes = null)
    {
        var dn = Builder.AddComputer(name, Company.ComputersOu, Merge(Old(200), attributes));
        Builder.SetDefaultDacls(dn);
        return dn;
    }

    /// <summary>Denies Everyone the deletion of the object (the object's half of the protection).</summary>
    public void Protect(string dn)
    {
        var kind = ObjectKinds.FromObjectClasses(Session.GetValues(dn, Attr.ObjectClass).OfType<string>());
        Builder.SetSecurityDescriptor(dn, $"{Builder.DomainSid}-512",
        [
            new FakeAce(FakeAce.AccessDenied, 0, DirectoryAccessMask.Delete | DirectoryAccessMask.DeleteTree, "S-1-1-0"),
            .. Builder.DefaultDacl(kind),
        ]);
    }

    public async Task<IReadOnlyList<QuarantineAccount>> ReadAsync(QuarantineCriteria? criteria = null)
    {
        var result = new List<QuarantineAccount>();
        await foreach (var account in new QuarantineReader(Time).ReadAsync(Session, criteria ?? Criteria, null, TestContext.Current.CancellationToken))
        {
            result.Add(account);
        }

        return result;
    }

    public QuarantinePlanner Planner => new(new ChangePlanner(new TemplateEngine(), new PasswordGenerator(), Time));

    public QuarantinePlanRequest Request(
        IReadOnlyList<QuarantineAccount> accounts, string text = "Wyłączone: konto nieaktywne", string? target = null) =>
        new(accounts, target ?? Quarantine, text, new DateOnly(2026, 12, 28)) { Title = "Kwarantanna" };

    public async Task<ChangePlan> PlanAsync(QuarantinePlanRequest request) =>
        await Planner.PlanAsync(Session, request, null, null, TestContext.Current.CancellationToken);

    public Task<BatchResult> ExecuteAsync(ChangePlan plan) =>
        new BatchExecutor(Audit, Time).ExecuteAsync(Session, plan, Fast, null, TestContext.Current.CancellationToken);

    public string Value(string dn, string attribute) => Assert.Single(Session.GetValues(dn, attribute));

    private static Dictionary<string, object?> Old(int? logonDaysAgo) => new()
    {
        [Attr.WhenCreated] = Now.AddDays(-800),
        [Attr.PwdLastSet] = Now.AddDays(-500),
        [Attr.LastLogonTimestamp] = logonDaysAgo is { } days ? Now.AddDays(-days) : null,
    };

    private static Dictionary<string, object?> Merge(Dictionary<string, object?> defaults, IReadOnlyDictionary<string, object?>? overrides)
    {
        foreach (var (name, value) in overrides ?? new Dictionary<string, object?>())
        {
            defaults[name] = value;
        }

        return defaults;
    }
}
