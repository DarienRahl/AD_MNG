using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Audit;
using AdMng.Core.Csv;
using AdMng.Core.Model;
using AdMng.Core.Security;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Tests.AccountReview;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Presentation.Wizards;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Wizards;

/// <summary>
/// The fixture of the inactive accounts wizard's tests: the real services and engines of <see cref="B2Harness"/> with a
/// quarantine OU. The sample accounts were just created, so only the accounts added here (created 800 days ago) are
/// candidates; every account has the default DACL of its class.
/// </summary>
internal sealed class InactiveAccountsTestBed
{
    private InactiveAccountsTestBed(B2Harness harness)
    {
        Harness = harness;
        var builder = harness.Builder;
        builder.AddPermissionOptionSample(Company);
        Quarantine = builder.AddOu("Kwarantanna", Company.CompanyOu);
        builder.SetDefaultDacls(Quarantine, builder.DomainControllersDn);
        Factory = new DialogViewModelFactory(
            harness.Services, harness.Engines, harness.Views, harness.AuditLog, new AuditLogExporter(new CsvCodec()), harness.PowerShell,
            harness.Theme, connector: new ServerConnector(harness));
    }

    public B2Harness Harness { get; }

    public FakeDirectorySession Session => Harness.Session;

    public FakeDirectoryBuilder Builder => Harness.Builder;

    public SampleCompany Company => Harness.Company;

    public string Quarantine { get; }

    /// <summary>A factory whose reads of other DCs go through <see cref="B2Harness.ConnectToServer"/>.</summary>
    public DialogViewModelFactory Factory { get; }

    public DateTimeOffset Now => Harness.Time.GetUtcNow();

    public static async Task<InactiveAccountsTestBed> CreateAsync(CultureInfo? culture = null) =>
        new(await B2Harness.CreateAsync(culture));

    /// <summary>A user created long ago whose replicated last logon was <paramref name="logonDaysAgo"/> days ago.</summary>
    public string AddUser(
        string givenName,
        string surname,
        int? logonDaysAgo = 200,
        string? parentDn = null,
        params (string Attribute, object? Value)[] values)
    {
        var dn = Builder.AddUser(givenName, surname, parentDn ?? Company.ItOu, Attributes(logonDaysAgo, values));
        Builder.SetDefaultDacls(dn);
        return dn;
    }

    public string AddComputer(string name, params (string Attribute, object? Value)[] values)
    {
        var dn = Builder.AddComputer(name, Company.ComputersOu, Attributes(200, values));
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

    public InactiveAccountsViewModel Open(string? containerDn = null) =>
        Factory.CreateInactiveAccounts(new InactiveAccountsStart(containerDn));

    public async Task<InactiveAccountsViewModel> OpenAndFindAsync(string? containerDn = null)
    {
        var window = Open(containerDn);
        await window.InitializeAsync();
        await FindAsync(window);
        return window;
    }

    public static async Task FindAsync(InactiveAccountsViewModel window)
    {
        await window.ReadAgainCommand.ExecuteAsync(null);
        Assert.True(window.IsComplete, window.Error ?? window.Status.Current.Message);
    }

    /// <summary>The quarantine OU is picked in the container picker.</summary>
    public async Task ChooseQuarantineAsync(InactiveAccountsViewModel window, string? dn = null)
    {
        Harness.Dialogs.PickedContainers.Enqueue(dn ?? Quarantine);
        await window.ChooseQuarantineCommand.ExecuteAsync(null);
    }

    /// <summary>Next, which must reach the preview.</summary>
    public static async Task<ChangePlanPreviewViewModel> NextAsync(InactiveAccountsViewModel window)
    {
        await window.NextCommand.ExecuteAsync(null);
        Assert.True(window.IsPreviewStep, window.Error ?? window.Status.Current.Message);
        return Assert.IsType<ChangePlanPreviewViewModel>(window.Preview);
    }

    public static InactiveAccountRow Row(InactiveAccountsViewModel window, string name) => Assert.Single(window.Rows, r => r.Name == name);

    public static string[] Names(InactiveAccountsViewModel window) => [.. window.Rows.Select(r => r.Name).Order(StringComparer.Ordinal)];

    public static string[] Checked(InactiveAccountsViewModel window) =>
        [.. window.Rows.Where(r => r.IsIncluded).Select(r => r.Name).Order(StringComparer.Ordinal)];

    private Dictionary<string, object?> Attributes(int? logonDaysAgo, (string Attribute, object? Value)[] values)
    {
        var result = new Dictionary<string, object?>
        {
            [Attr.WhenCreated] = Now.AddDays(-800),
            [Attr.PwdLastSet] = Now.AddDays(-500),
            [Attr.LastLogonTimestamp] = logonDaysAgo is { } days ? Now.AddDays(-days) : null,
        };
        foreach (var (attribute, value) in values)
        {
            result[attribute] = value;
        }

        return result;
    }
}
