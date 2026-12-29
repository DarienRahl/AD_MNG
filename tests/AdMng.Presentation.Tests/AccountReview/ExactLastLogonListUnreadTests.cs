using AdMng.Core.ActiveDirectory;
using AdMng.Core.Computers;
using AdMng.Core.Directory;
using AdMng.Presentation.AccountReview;
using AdMng.Presentation.Computers;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.PropertySheets;
using AdMng.Presentation.Tests.Computers;
using AdMng.Presentation.Tests.Connection;
using AdMng.Presentation.Tests.EventLogs;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.AccountReview;

/// <summary>
/// "Exact last logon" and "Check on all DCs" when the domain's list of DCs cannot be read (the search fails) or is empty:
/// only the window's DC is asked, so no status, column or line claims that every DC was.
/// </summary>
public class ExactLastLogonListUnreadTests
{
    public static TheoryData<DirectoryErrorKind> Unreadable => ControllerListUnreadTests.Unreadable;

    [Theory]
    [MemberData(nameof(Unreadable))]
    public async Task AccountReview_SaysOneDcWasAsked_InTheStatusAndTheColumn(DirectoryErrorKind kind)
    {
        var scenario = await ReviewScenario.CreateAsync();
        var harness = scenario.Harness;
        ControllerListUnreadTests.BreakDomainControllerList(harness.Session, kind);
        var window = harness.Session.Info.Server;
        using var review = scenario.FactoryWithConnector().CreateAccountReview();
        await review.InitializeAsync();
        await review.RunCommand.ExecuteAsync(null);
        review.SelectedTile = review.Tiles.Single(t => t.Check == AccountCheck.NeverLoggedOn);
        var never = review.Items.Count;
        Assert.True(never > 0);

        await review.ReadExactLastLogonCommand.ExecuteAsync(null);

        var said = review.Status.Current;
        Assert.Equal(PageStatusKind.Attention, said.Kind);
        Assert.StartsWith($"The list of domain controllers could not be read, so only {window} was asked. Accounts that are active after all: ", said.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(" of 1 ", said.Message, StringComparison.Ordinal);
        Assert.StartsWith("AccountReview.Status.ExactNotListed (", said.Log.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("contoso", said.Log.ToString(), StringComparison.OrdinalIgnoreCase);
        var row = review.Items[0];
        Assert.Equal($"never on {window} (other DCs not asked)", row[AccountReviewColumns.ExactLastLogon]);
    }

    [Theory]
    [MemberData(nameof(Unreadable))]
    public async Task AccountReview_WithNoAnswerAtAll_LeavesTheListAsItWas(DirectoryErrorKind kind)
    {
        var scenario = await ReviewScenario.CreateAsync();
        var harness = scenario.Harness;
        using var review = scenario.FactoryWithConnector().CreateAccountReview();
        await review.InitializeAsync();
        await review.RunCommand.ExecuteAsync(null);
        review.SelectedTile = review.Tiles.Single(t => t.Check == AccountCheck.NeverLoggedOn);
        var listed = review.Items.Count;
        harness.Session.BeforeOperation = operation =>
        {
            if (operation.Search?.Filter.Contains("objectClass=server", StringComparison.Ordinal) == true)
            {
                throw new DirectoryException(kind, "list");
            }

            if (operation.Attributes?.Contains(Attr.LastLogon) == true)
            {
                throw new DirectoryException(DirectoryErrorKind.ServerUnavailable, "down");
            }
        };

        await review.ReadExactLastLogonCommand.ExecuteAsync(null);

        Assert.Equal(PageStatusKind.Error, review.Status.Current.Kind);
        Assert.Equal(listed, review.Items.Count);
        Assert.All(review.Items, r => Assert.Equal(string.Empty, r[AccountReviewColumns.ExactLastLogon]));
    }

    [Theory]
    [MemberData(nameof(Unreadable))]
    public async Task ComputerReview_SaysOneDcWasAsked_InTheStatusAndTheColumn(DirectoryErrorKind kind)
    {
        var scenario = await ComputerScenario.CreateAsync();
        var harness = scenario.Harness;
        harness.ConnectToServer = (_, server, _) => Task.FromResult<IDirectorySession>(new FakeDomainControllerSession(harness.Session, server));
        using var review = await scenario.RunAsync();
        ControllerListUnreadTests.BreakDomainControllerList(harness.Session, kind);
        var window = harness.Session.Info.Server;
        review.SelectedTile = review.Tiles.Single(t => t.Report == ComputerReport.Inactive);

        await review.ReadExactLastLogonCommand.ExecuteAsync(null);

        var said = review.Status.Current;
        Assert.Equal(PageStatusKind.Attention, said.Kind);
        Assert.StartsWith($"The list of domain controllers could not be read, so only {window} was asked. Computers that were active after all: ", said.Message, StringComparison.Ordinal);
        Assert.StartsWith("ComputerReview.Status.ExactNotListed (", said.Log.ToString(), StringComparison.Ordinal);
        var row = review.Items.Count > 0 ? review.Items[0] : null;
        Assert.NotNull(row);
        Assert.Contains("other DCs not asked", row[ComputerReviewColumns.ExactLastLogon], StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Unreadable))]
    public async Task ComputerStatusPage_SaysOneDcWasAsked(DirectoryErrorKind kind)
    {
        var scenario = await ComputerScenario.CreateAsync();
        var harness = scenario.Harness;
        var sheet = new PropertySheetViewModel(scenario.Services, harness.Planner, scenario.Sample.Windows7)
        {
            DomainControllers = new DomainControllerReader(new ServerConnector(harness), harness.Errors),
        };
        using var disposing = sheet;
        await sheet.InitializeAsync();
        var page = Assert.Single(sheet.Pages.OfType<ComputerStatusPageViewModel>());
        sheet.SelectedPage = page;
        ControllerListUnreadTests.BreakDomainControllerList(harness.Session, kind);
        var window = harness.Session.Info.Server;

        await page.ReadExactLastLogonCommand.ExecuteAsync(null);

        Assert.Equal($"The list of domain controllers could not be read, so only {window} was asked", page.Error);
        Assert.Equal(PageStatusKind.Attention, sheet.Status.Current.Kind);
        Assert.Equal("Computers.Status.ExactNotListed", sheet.Status.Current.Log.ToString());
        var detail = Assert.Single(page.Details, d => d.Label == "Exact last logon").Value;
        Assert.True(
            detail == $"never on {window} (other DCs not asked)" || detail.EndsWith("; other DCs not asked)", StringComparison.Ordinal),
            detail);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ComputerStatusPage_WithNoAnswerAtAll_SaysItCouldNotRead(bool listUnread)
    {
        var scenario = await ComputerScenario.CreateAsync();
        var harness = scenario.Harness;
        var window = harness.Session.Info.Server;
        if (!listUnread)
        {
            DomainControllerSeed.Add(harness.Session, window);
        }

        var sheet = new PropertySheetViewModel(scenario.Services, harness.Planner, scenario.Sample.Windows7)
        {
            DomainControllers = new DomainControllerReader(new ServerConnector(harness), harness.Errors),
        };
        using var disposing = sheet;
        await sheet.InitializeAsync();
        var page = Assert.Single(sheet.Pages.OfType<ComputerStatusPageViewModel>());
        sheet.SelectedPage = page;
        harness.Session.BeforeOperation = operation =>
        {
            if (listUnread && operation.Search?.Filter.Contains("objectClass=server", StringComparison.Ordinal) == true)
            {
                throw new DirectoryException(DirectoryErrorKind.Timeout, "list");
            }

            if (operation.Attributes?.Contains(Attr.LastLogon) == true)
            {
                throw new DirectoryException(DirectoryErrorKind.AccessDenied, "denied");
            }
        };

        await page.ReadExactLastLogonCommand.ExecuteAsync(null);

        var said = sheet.Status.Current;
        Assert.Equal(PageStatusKind.Error, said.Kind);
        Assert.Equal("Computers.Status.ExactFailed", said.Log.ToString());
        Assert.Equal(said.Message, page.Error);
        Assert.StartsWith($"Could not read the last logon on all domain controllers: {window} (", said.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("newest logon", said.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(listUnread, said.Message.Contains($"so only {window} was asked", StringComparison.Ordinal));
        Assert.Equal("not read yet", Assert.Single(page.Details, d => d.Label == "Exact last logon").Value);
    }

    [Theory]
    [MemberData(nameof(Unreadable))]
    public async Task AccountTab_SaysOneDcWasAsked_AndNeverNotLockedOnAny(DirectoryErrorKind kind)
    {
        var scenario = await ReviewScenario.CreateAsync();
        var harness = scenario.Harness;
        var sheet = scenario.FactoryWithConnector().CreatePropertySheet(scenario.Company.PawelLewandowski);
        await sheet.InitializeAsync();
        var page = Assert.IsType<FieldsPageViewModel>(Assert.Single(sheet.Pages, p => p.Key == Presentation.Localization.L.Pages.Account));
        var status = Assert.Single(page.Fields.OfType<AccountStatusFieldViewModel>());
        sheet.SelectedPage = page;
        ControllerListUnreadTests.BreakDomainControllerList(harness.Session, kind);
        var window = harness.Session.Info.Server;

        await status.CheckDomainControllersCommand.ExecuteAsync(null);

        var lines = status.DomainControllersText.Split(Environment.NewLine);
        Assert.Equal($"The list of domain controllers could not be read, so only {window} was asked.", lines[0]);
        Assert.Equal($"Not locked out on {window}; it may be locked out on another domain controller.", lines[1]);
        Assert.DoesNotContain("any of", status.DomainControllersText, StringComparison.Ordinal);
        Assert.DoesNotContain("any DC", status.DomainControllersText, StringComparison.Ordinal);
        Assert.Equal(PageStatusKind.Attention, sheet.Status.Current.Kind);
        Assert.Equal("AccountStatus.DcListNotRead", sheet.Status.Current.Log.ToString());
    }
}
