using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Wizards;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Wizards;

/// <summary>
/// The fixture of the delete after quarantine: the inactive accounts fixture (real services and engines, a quarantine OU)
/// with the accounts stage 1 leaves behind - disabled, noted, in the OU. Today is 2026-10-13.
/// </summary>
internal sealed class QuarantineDeleteTestBed
{
    private QuarantineDeleteTestBed(InactiveAccountsTestBed inner) => Inner = inner;

    public InactiveAccountsTestBed Inner { get; }

    public FakeDirectorySession Session => Inner.Session;

    public FakeDirectoryBuilder Builder => Inner.Builder;

    public string Quarantine => Inner.Quarantine;

    public DateTimeOffset Now => Inner.Now;

    public static async Task<QuarantineDeleteTestBed> CreateAsync(CultureInfo? culture = null) =>
        new(await InactiveAccountsTestBed.CreateAsync(culture));

    /// <summary>The wizard's note as stage 1 writes it, dated <paramref name="daysAgo"/> days ago.</summary>
    public string Note(int daysAgo) =>
        $"[Sternik AD quarantine {DateOnly.FromDateTime(Inner.Harness.Time.GetLocalNow().DateTime).AddDays(-daysAgo).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}]";

    /// <summary>A disabled user of the quarantine with a note of <paramref name="noteDaysAgo"/> days ago.</summary>
    public string AddUser(string givenName, string surname, int noteDaysAgo = 120, params (string Attribute, object? Value)[] values) =>
        Inner.AddUser(givenName, surname, parentDn: Quarantine, values:
        [
            (Attr.UserAccountControl, 0x202),
            (Attr.Description, Note(noteDaysAgo)),
            .. values,
        ]);

    public string AddComputer(string name, int noteDaysAgo = 120)
    {
        var dn = Builder.AddComputer(name, Quarantine, new Dictionary<string, object?>
        {
            [Attr.WhenCreated] = Now.AddDays(-800),
            [Attr.PwdLastSet] = Now.AddDays(-500),
            [Attr.LastLogonTimestamp] = Now.AddDays(-200),
            [Attr.UserAccountControl] = 0x1002,
            [Attr.Description] = Note(noteDaysAgo),
        });
        Builder.SetDefaultDacls(dn);
        return dn;
    }

    /// <summary>A BitLocker recovery object below the computer.</summary>
    public string AddRecoveryKey(string computerDn)
    {
        var dn = Builder.AddBitLockerKey(computerDn, Guid.NewGuid(), "111111-222222-333333", Now.AddDays(-300));
        Builder.SetDefaultDacls(dn);
        return dn;
    }

    public QuarantineDeleteViewModel Open() => Inner.Factory.CreateQuarantineDelete();

    /// <summary>The window with the quarantine OU chosen and nothing read yet.</summary>
    public async Task<QuarantineDeleteViewModel> OpenWithQuarantineAsync()
    {
        var window = Open();
        await window.InitializeAsync();
        await ChooseQuarantineAsync(window);
        return window;
    }

    public async Task<QuarantineDeleteViewModel> OpenAndFindAsync()
    {
        var window = await OpenWithQuarantineAsync();
        await FindAsync(window);
        return window;
    }

    public async Task ChooseQuarantineAsync(QuarantineDeleteViewModel window, string? dn = null)
    {
        Inner.Harness.Dialogs.PickedContainers.Enqueue(dn ?? Quarantine);
        await window.ChooseQuarantineCommand.ExecuteAsync(null);
    }

    public static async Task FindAsync(QuarantineDeleteViewModel window)
    {
        await window.ReadAgainCommand.ExecuteAsync(null);
        Assert.True(window.IsComplete, window.Error ?? window.Status.Current.Message);
    }

    /// <summary>Next, which must reach the preview.</summary>
    public static async Task<ChangePlanPreviewViewModel> NextAsync(QuarantineDeleteViewModel window)
    {
        await window.NextCommand.ExecuteAsync(null);
        Assert.True(window.IsPreviewStep, window.Error ?? window.Status.Current.Message);
        return Assert.IsType<ChangePlanPreviewViewModel>(window.Preview);
    }

    public static QuarantineDeleteRow Row(QuarantineDeleteViewModel window, string name) => Assert.Single(window.Rows, r => r.Name == name);

    public static void Check(QuarantineDeleteViewModel window, params string[] names)
    {
        foreach (var name in names)
        {
            var row = Row(window, name);
            row.IsIncluded = true;
            Assert.True(row.IsIncluded, row.ReasonsText);
        }
    }

    public static string[] Names(QuarantineDeleteViewModel window) => [.. window.Rows.Select(r => r.Name).Order(StringComparer.Ordinal)];

    public static string[] Checked(QuarantineDeleteViewModel window) =>
        [.. window.Rows.Where(r => r.IsIncluded).Select(r => r.Name).Order(StringComparer.Ordinal)];

    /// <summary>The operator types the count and presses Execute.</summary>
    public async Task ExecuteAsync(ChangePlanPreviewViewModel preview)
    {
        Inner.Harness.Dialogs.TypedConfirmAnswers.Enqueue(true);
        await preview.ExecuteCommand.ExecuteAsync(null);
    }
}
