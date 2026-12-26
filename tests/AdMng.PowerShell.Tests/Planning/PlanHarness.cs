using System.Globalization;
using AdMng.Core.Batch;
using AdMng.Core.Batch.Pending;
using AdMng.Core.PowerShell;
using AdMng.Core.Security;
using AdMng.Core.Templates;
using AdMng.PowerShell.Tests.Reading;
using AdMng.Testing;

namespace AdMng.PowerShell.Tests.Planning;

/// <summary>
/// What the program's plan view model does for the engine, over the fake directory: the real composer plans, the description is
/// the code and message of the issue, and the preview request is recorded.
/// </summary>
internal sealed class FakePlanHost(FakeDirectorySession directory) : IPowerShellPlanHost
{
    private readonly PendingPlanComposer _composer = new(new TemplateEngine(), new PasswordGenerator(), TimeProvider.System);

    public PendingChangeSet Changes { get; } = new();

    /// <summary>The changes of every <see cref="PlanAsync"/> call.</summary>
    public List<IReadOnlyList<PendingChange>> Planned { get; } = [];

    /// <summary>A plan waits for this before it answers (a test that stops the command while it plans).</summary>
    public TaskCompletionSource? Hold { get; set; }

    /// <summary>Completes when a plan is asked for.</summary>
    public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Runs after a plan was made, before the command gets it (a change of the set meanwhile).</summary>
    public Action? AfterPlan { get; set; }

    public bool PreviewAvailable { get; set; } = true;

    public int PreviewRequests { get; private set; }

    public async Task<ChangePlan> PlanAsync(IReadOnlyList<PendingChange> changes, CancellationToken cancellationToken)
    {
        Planned.Add(changes);
        Entered.TrySetResult();
        if (Hold is { } hold)
        {
            await hold.Task.WaitAsync(cancellationToken);
        }

        var plan = await _composer.ComposeAsync(directory, changes, null, null, cancellationToken);
        AfterPlan?.Invoke();
        return plan;
    }

    public string Describe(ValidationIssue issue) => $"[{issue.Code}]";

    public bool RequestPreview()
    {
        PreviewRequests++;
        return PreviewAvailable && Changes.Count > 0;
    }
}

/// <summary>A window session with a pending plan over the sample company of the fake directory.</summary>
internal sealed class PlanHarness : IAsyncDisposable
{
    private readonly ReadHarness _inner;

    private PlanHarness(ReadHarness inner, FakePlanHost host)
    {
        _inner = inner;
        Host = host;
    }

    public FakePlanHost Host { get; }

    public FakeDirectoryBuilder Builder => _inner.Builder;

    public SampleCompany Company => _inner.Company;

    public FakeDirectorySession Directory => _inner.Directory;

    public FakeWindowContext Context => _inner.Context;

    public PowerShellSession Session => _inner.Session;

    public PendingChangeSet Changes => Host.Changes;

    public static async Task<PlanHarness> CreateAsync(Action<FakeDirectoryBuilder, SampleCompany>? seed = null, CultureInfo? culture = null)
    {
        var builder = new FakeDirectoryBuilder();
        var company = builder.AddSampleCompany();
        seed?.Invoke(builder, company);
        return await CreateAsync(builder, company, culture);
    }

    public static async Task<PlanHarness> CreateAsync(FakeDirectoryBuilder builder, SampleCompany company, CultureInfo? culture = null)
    {
        var host = new FakePlanHost(builder.Session);
        var inner = await ReadHarness.CreateAsync(builder, company, culture: culture, planHost: host);
        return new PlanHarness(inner, host);
    }

    public Task<ScriptResult> RunAsync(string script) => _inner.RunAsync(script);

    /// <summary>The operations of the plan entry of the object with this DN.</summary>
    public IReadOnlyList<BatchOperation> Operations(string dn) =>
        Changes.Snapshot().Single(c => string.Equals(c.Target.DistinguishedName, dn, StringComparison.OrdinalIgnoreCase)).Operations;

    /// <summary>The names of the objects of the plan, in order.</summary>
    public string[] Names() => [.. Changes.Snapshot().Select(c => c.Target.Name)];

    public ValueTask DisposeAsync() => _inner.DisposeAsync();
}
