using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Batch.Pending;
using AdMng.Core.MailAddresses;
using AdMng.Core.Security;
using AdMng.Core.Templates;
using AdMng.Presentation.Changes;
using AdMng.Presentation.PowerShell;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Presentation.Tests.PowerShell;

namespace AdMng.Presentation.Tests.ExchangeAttributes;

/// <summary>
/// The address checks of the pending plan of the PowerShell window (docs/dev/p3-exchange-attributes.md 4): the preview
/// searches the forest through the global catalog, the planning of a command this domain only.
/// </summary>
public sealed class ExchangePendingPlanTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<(PowerShellWindowViewModel Window, FakePendingPlanDialogs Dialogs)> OpenAsync(ExchangeTestBed bed)
    {
        var dialogs = new FakePendingPlanDialogs();
        var services = new PowerShellServices(
            new FakePowerShellSessionFactory(),
            new FakePowerShellPolicyReader(),
            new FakePowerShellWindowActions(),
            new PendingPlanServices(
                bed.Harness.Engines,
                new PendingPlanComposer(new TemplateEngine(), new PasswordGenerator(), bed.Harness.Time),
                dialogs,
                bed.Harness.Connector));
        var window = new PowerShellWindowViewModel(bed.Harness.Services, services);
        await window.InitializeAsync();
        return (window, dialogs);
    }

    private static PendingChange Change(ExchangeTestBed bed, string dn, params BatchOperation[] operations)
    {
        var obj = bed.Session.Snapshot(dn)!;
        return new PendingChange(new PendingTarget(obj.ObjectGuid!.Value, obj.DistinguishedName, obj.Name, obj.Kind), operations);
    }

    private static void Add(PowerShellWindowViewModel window, PendingChange change) => Assert.Equal(
        PendingUpdateOutcome.Applied,
        window.PendingPlan.Changes.TryUpdate([new PendingUpdate(change.Target, [], change.Operations)]));

    private static string[] Errors(ChangePlan plan) =>
        [.. plan.Objects
            .SelectMany(o => o.Issues.Concat(o.Changes.SelectMany(c => c.Issues)))
            .Where(i => i.Severity == IssueSeverity.Error)
            .Select(i => i.Code)
            .Order(StringComparer.Ordinal)];

    [Fact]
    public async Task Preview_ATakenAddressAndAliasOfAnotherDomain_AreErrorsAndNothingIsWritten()
    {
        var bed = await ExchangeTestBed.CreateAsync();
        var (child, catalog) = bed.AddChildDomain();
        child.AddUser("Obcy", "Pracownik", attributes: new Dictionary<string, object?>
        {
            [Attr.MailNickname] = "obcy",
            [Attr.ProxyAddresses] = new[] { "SMTP:obcy@contoso.test" },
        });
        var (window, dialogs) = await OpenAsync(bed);
        Add(window, Change(bed, bed.Jan,
            new AddValuesOperation(Attr.ProxyAddresses, ["SMTP:obcy@contoso.test"]),
            new SetValuesOperation(Attr.MailNickname, ["obcy"])));
        dialogs.Operator = preview =>
        {
            Assert.False(preview.ExecuteCommand.CanExecute(null));
            return Task.CompletedTask;
        };

        await window.PendingPlan.PreviewCommand.ExecuteAsync(null);

        var shown = Assert.Single(dialogs.Shown);
        Assert.Equal([MailIssueCodes.AddressInUse, MailIssueCodes.NicknameInUse], Errors(shown.Plan));
        Assert.Empty(bed.Session.Writes);
        Assert.Equal(1, window.PendingPlan.ObjectCount);
        Assert.Equal(1, bed.Harness.Connector.GlobalCatalogConnectCount);

        window.Dispose();
        await B2Harness.WaitUntilAsync(() => catalog.IsDisposed);
    }

    [Fact]
    public async Task Preview_WithoutACheckedAttribute_OpensNoCatalog()
    {
        var bed = await ExchangeTestBed.CreateAsync();
        bed.AddChildDomain();
        var (window, dialogs) = await OpenAsync(bed);
        Add(window, Change(bed, bed.Jan, new SetAttributeOperation(Attr.Description, "Dział IT")));

        await window.PendingPlan.PreviewCommand.ExecuteAsync(null);

        Assert.Single(dialogs.Shown);
        Assert.Equal(0, bed.Harness.Connector.GlobalCatalogConnectCount);
        window.Dispose();
    }

    // A command plans on the pipeline thread, which does not wait for the UI thread that opens the catalog.
    [Fact]
    public async Task ACommandsPlanning_RefusesATakenAliasOfThisDomain_AndOpensNoCatalog()
    {
        var bed = await ExchangeTestBed.CreateAsync();
        bed.AddChildDomain();
        bed.Set(bed.Anna, Attr.MailNickname, "anna");
        var (window, _) = await OpenAsync(bed);
        var change = Change(bed, bed.Jan, new SetValuesOperation(Attr.MailNickname, ["anna"]));

        var plan = await Task.Run(() => window.PendingPlan.PlanAsync([change], Ct), Ct);

        Assert.Equal([MailIssueCodes.NicknameInUse], Errors(plan));
        Assert.Equal(0, bed.Harness.Connector.GlobalCatalogConnectCount);
        window.Dispose();
    }

    [Fact]
    public async Task ASessionThatEndsWhileTheCatalogIsOpened_ShowsNoPreview()
    {
        var bed = await ExchangeTestBed.CreateAsync();
        var (_, catalog) = bed.AddChildDomain();
        var gate = bed.Harness.Connector.GlobalCatalogGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var (window, dialogs) = await OpenAsync(bed);
        Add(window, Change(bed, bed.Jan, new SetValuesOperation(Attr.MailNickname, ["jk"])));
        var preview = window.PendingPlan.PreviewCommand.ExecuteAsync(null);
        await B2Harness.WaitUntilAsync(() => bed.Harness.Connector.GlobalCatalogConnectCount == 1);

        await bed.Harness.Sessions.DisconnectAsync();
        await preview;

        Assert.Empty(dialogs.Shown);
        Assert.False(window.PendingPlan.IsPlanning);
        gate.SetResult();
        await B2Harness.WaitUntilAsync(() => catalog.IsDisposed);
        window.Dispose();
    }
}
