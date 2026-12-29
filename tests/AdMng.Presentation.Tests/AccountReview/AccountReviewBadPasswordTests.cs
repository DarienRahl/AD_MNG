using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Model;
using AdMng.Presentation.AccountReview;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Tests.Connection;
using AdMng.Presentation.Tests.EventLogs;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.AccountReview;

/// <summary>
/// "Bad password attempts (all DCs)" of the locked accounts (docs/dev/p3-daily-small.md 3): <c>badPwdCount</c> and
/// <c>badPasswordTime</c> are not replicated, so every DC is asked and shown on its own; a DC that did not answer is named
/// and a DC list that was not read claims nothing about the other DCs.
/// </summary>
public class AccountReviewBadPasswordTests
{
    private const string Dc01 = "dc01.contoso.test";
    private const string Dc02 = "dc02.contoso.test";
    private const string Dc03 = "dc03.contoso.test";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheLockedList_HasTheTwoColumns_AndTheButtonOnlyThere()
    {
        var scenario = await ReviewScenario.CreateAsync();
        using var review = await scenario.RunAsync();

        review.SelectedTile = review.Tiles.Single(t => t.Check == AccountCheck.Locked);

        Assert.Equal(["Name", "Login", "LockedSince", "BadPasswords", "LastBadPassword", "LastLogon", "Mail", "Location"], review.Columns.Select(c => c.Id));
        Assert.Equal("Bad passwords (per DC)", review.Columns[3].Header);
        Assert.Equal("Last bad password", review.Columns[4].Header);
        Assert.True(review.ShowBadPasswords);
        Assert.True(review.ReadBadPasswordsCommand.CanExecute(null));
        var row = Assert.Single(review.Items);
        Assert.Equal(string.Empty, row[AccountReviewColumns.BadPasswords]);
        Assert.Equal(string.Empty, row[AccountReviewColumns.LastBadPassword]);

        foreach (var check in Enum.GetValues<AccountCheck>().Where(c => c != AccountCheck.Locked))
        {
            review.SelectedTile = review.Tiles.Single(t => t.Check == check);
            Assert.False(review.ShowBadPasswords);
            Assert.False(review.ReadBadPasswordsCommand.CanExecute(null));
            Assert.DoesNotContain(AccountReviewColumns.BadPasswords, AccountReviewColumns.For(check));
        }
    }

    [Fact]
    public async Task EveryDomainController_IsShownOnItsOwn_AndTheOnesThatFailedAreNamed()
    {
        var scenario = await ReviewScenario.CreateAsync();
        var harness = scenario.Harness;
        var session = harness.Session;
        var zaneta = scenario.Company.ZanetaSzymanska;
        var now = harness.Time.GetUtcNow();
        SeedControllers(session, Dc01, Dc02, Dc03);
        Counters(session, zaneta, 5, now.AddHours(-1));
        var opened = new List<HookedSession>();
        harness.ConnectToServer = (_, server, _) =>
        {
            if (server == Dc03)
            {
                throw new DirectoryException(DirectoryErrorKind.ServerUnavailable, "dc03 is down");
            }

            var other = new HookedSession(new FakeDomainControllerSession(session, server)) { Change = Changed(zaneta, 2, now.AddMinutes(-10)) };
            opened.Add(other);
            return Task.FromResult<IDirectorySession>(other);
        };
        using var review = await LockedAsync(scenario);

        await review.ReadBadPasswordsCommand.ExecuteAsync(null);

        var row = Assert.Single(review.Items);
        Assert.Equal($"{Dc01}: 5; {Dc02}: 2; {Dc03}: not read", row[AccountReviewColumns.BadPasswords]);
        Assert.Equal($"{At(now.AddMinutes(-10))} ({Dc02})", row[AccountReviewColumns.LastBadPassword]);
        Assert.Equal(5, row.Facts.BadPasswords!.HighestCount);
        Assert.Null(row.Facts.BadPasswordsOnlyServer);
        var said = review.Status.Current;
        Assert.Equal(PageStatusKind.Attention, said.Kind);
        Assert.Same(review.AccountsStatus.Current, said);
        Assert.Equal(
            "The bad password attempts were read on 2 of 3 domain controllers. Accounts with bad passwords counted now: 1. Could not read from: dc03.contoso.test (The domain controller is not available).",
            said.Message);
        Assert.Equal("AccountReview.Status.BadPasswordsDone (2, 3, 1)", said.Log.ToString());
        Assert.False(review.IsReadingDomainControllers);
        Assert.All(opened, s => Assert.True(s.IsDisposed));

        // The read changes nothing: no write, no dialog, the list stays.
        Assert.DoesNotContain(session.Operations, o => o.Kind == FakeOperationKind.Modify);
        Assert.Empty(harness.Dialogs.Errors);

        // The columns go into the file the operator asks for, with everything else.
        var path = Path.Combine(Path.GetTempPath(), $"admng-badpasswords-{Guid.NewGuid():N}.csv");
        harness.Files.NextSavePath = path;
        try
        {
            await review.ExportCsvCommand.ExecuteAsync(null);
            var lines = await File.ReadAllLinesAsync(path, Ct);
            Assert.Contains("Bad passwords (per DC),Last bad password", lines[0], StringComparison.Ordinal);
            Assert.Contains($"{Dc01}: 5; {Dc02}: 2; {Dc03}: not read", lines[1], StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task NoCountAnywhere_IsNoneCounted_EvenNextToTheTimeOfAnEarlierAttempt()
    {
        var scenario = await ReviewScenario.CreateAsync();
        var harness = scenario.Harness;
        var session = harness.Session;
        var zaneta = scenario.Company.ZanetaSzymanska;
        var now = harness.Time.GetUtcNow();
        SeedControllers(session, Dc01, Dc02);
        Counters(session, zaneta, 0, now.AddHours(-2));
        harness.ConnectToServer = (_, server, _) => Task.FromResult<IDirectorySession>(
            new HookedSession(new FakeDomainControllerSession(session, server)) { Change = Changed(zaneta, 0, null) });
        using var review = await LockedAsync(scenario);

        await review.ReadBadPasswordsCommand.ExecuteAsync(null);

        var row = Assert.Single(review.Items);
        Assert.Equal("None counted", row[AccountReviewColumns.BadPasswords]);
        Assert.Equal($"{At(now.AddHours(-2))} ({Dc01})", row[AccountReviewColumns.LastBadPassword]);
        var said = review.Status.Current;
        Assert.Equal(PageStatusKind.Done, said.Kind);
        Assert.Equal("The bad password attempts were read on 2 of 2 domain controllers. Accounts with bad passwords counted now: 0.", said.Message);
    }

    [Fact]
    public async Task NoCountOnTheAnswering_AndADcThatDoesNotHaveTheAccount_AreSaidSo()
    {
        var scenario = await ReviewScenario.CreateAsync();
        var harness = scenario.Harness;
        var session = harness.Session;
        var zaneta = scenario.Company.ZanetaSzymanska;
        SeedControllers(session, Dc01, Dc02, Dc03);
        harness.ConnectToServer = (_, server, _) => server == Dc03
            ? throw new DirectoryException(DirectoryErrorKind.Timeout, "dc03")
            : Task.FromResult<IDirectorySession>(new HookedSession(new FakeDomainControllerSession(session, server))
            {
                Change = o => string.Equals(o.DistinguishedName, zaneta, StringComparison.OrdinalIgnoreCase) ? null : o,
            });
        using var review = await LockedAsync(scenario);

        await review.ReadBadPasswordsCommand.ExecuteAsync(null);

        var row = Assert.Single(review.Items);
        Assert.Equal($"None counted on the DCs that answered; {Dc02}: not found; {Dc03}: not read", row[AccountReviewColumns.BadPasswords]);
        Assert.Equal("Never on the DCs that answered", row[AccountReviewColumns.LastBadPassword]);
    }

    [Theory]
    [MemberData(nameof(ControllerListUnreadTests.Unreadable), MemberType = typeof(ControllerListUnreadTests))]
    public async Task AnUnreadDcList_SaysOneDcWasAsked_InTheCellsAndTheStatus(DirectoryErrorKind kind)
    {
        var scenario = await ReviewScenario.CreateAsync();
        var harness = scenario.Harness;
        var session = harness.Session;
        var now = harness.Time.GetUtcNow();
        ControllerListUnreadTests.BreakDomainControllerList(session, kind);
        var window = session.Info.Server;
        Counters(session, scenario.Company.ZanetaSzymanska, 3, now.AddMinutes(-30));
        using var review = await LockedAsync(scenario);

        await review.ReadBadPasswordsCommand.ExecuteAsync(null);

        var row = Assert.Single(review.Items);
        Assert.Equal($"3 on {window} (other DCs not asked)", row[AccountReviewColumns.BadPasswords]);
        Assert.Equal($"{At(now.AddMinutes(-30))} ({window}; other DCs not asked)", row[AccountReviewColumns.LastBadPassword]);
        var said = review.Status.Current;
        Assert.Equal(PageStatusKind.Attention, said.Kind);
        Assert.Equal(
            $"The list of domain controllers could not be read, so only {window} was asked. Accounts with bad passwords counted there: 1.",
            said.Message);
        Assert.Equal("AccountReview.Status.BadPasswordsNotListed (1)", said.Log.ToString());
        Assert.DoesNotContain("contoso", said.Log.ToString(), StringComparison.OrdinalIgnoreCase);

        // Nothing counted on the one DC asked: still nothing about the others.
        session.SetValues(scenario.Company.ZanetaSzymanska, Attr.BadPwdCount, "0");
        session.SetValues(scenario.Company.ZanetaSzymanska, Attr.BadPasswordTime);
        await review.ReadBadPasswordsCommand.ExecuteAsync(null);
        Assert.Equal($"None counted on {window} (other DCs not asked)", row[AccountReviewColumns.BadPasswords]);
        Assert.Equal($"never on {window} (other DCs not asked)", row[AccountReviewColumns.LastBadPassword]);
    }

    [Fact]
    public async Task NoDomainControllerAnswers_IsAnError_WithRetry_AndNoValues()
    {
        var scenario = await ReviewScenario.CreateAsync();
        var harness = scenario.Harness;
        using var review = await LockedAsync(scenario);
        harness.Session.BeforeOperation = operation =>
        {
            if (operation.Attributes?.Contains(Attr.BadPwdCount) == true)
            {
                throw new DirectoryException(DirectoryErrorKind.AccessDenied, "denied");
            }
        };

        await review.ReadBadPasswordsCommand.ExecuteAsync(null);

        var said = review.Status.Current;
        Assert.Equal(PageStatusKind.Error, said.Kind);
        Assert.StartsWith(
            $"Could not read the bad password attempts on all domain controllers: {harness.Session.Info.Server} (Access is denied)", said.Message, StringComparison.Ordinal);
        Assert.Equal("AccountReview.Status.BadPasswordsFailed", said.Log.ToString());
        var retry = Assert.IsType<PageStatusAction>(said.Action);
        Assert.Same(review.ReadBadPasswordsCommand, retry.Command);
        var row = Assert.Single(review.Items);
        Assert.Equal(string.Empty, row[AccountReviewColumns.BadPasswords]);
        Assert.Null(row.Facts.BadPasswords);
    }

    [Fact]
    public async Task TheRead_IsOneAtATimeWithTheExactLastLogon_AndCanBeStopped()
    {
        var scenario = await ReviewScenario.CreateAsync();
        var harness = scenario.Harness;
        var session = harness.Session;
        SeedControllers(session, Dc01, Dc02);
        Counters(session, scenario.Company.ZanetaSzymanska, 4, harness.Time.GetUtcNow());
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.ConnectToServer = async (_, server, ct) =>
        {
            asked.TrySetResult();
            await answer.Task.WaitAsync(ct).ConfigureAwait(false);
            return new HookedSession(new FakeDomainControllerSession(session, server));
        };
        using var review = await LockedAsync(scenario);

        var reading = review.ReadBadPasswordsCommand.ExecuteAsync(null);
        await asked.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);

        Assert.True(review.IsReadingDomainControllers);
        Assert.True(review.AccountsStatus.IsWorking);
        Assert.Equal(
            "Reading the bad password attempts of the accounts (1) on all domain controllers…", review.Status.Current.Message);
        Assert.False(review.ReadBadPasswordsCommand.CanExecute(null));
        Assert.True(review.StopCommand.CanExecute(null));

        // The other list shares the read: no exact last logon beside it.
        review.SelectedTile = review.Tiles.Single(t => t.Check == AccountCheck.Inactive);
        Assert.False(review.ReadExactLastLogonCommand.CanExecute(null));
        review.SelectedTile = review.Tiles.Single(t => t.Check == AccountCheck.Locked);

        review.StopCommand.Execute(null);
        await reading.WaitAsync(TimeSpan.FromSeconds(20), Ct);

        var stopped = review.Status.Current;
        Assert.Equal(PageStatusKind.Attention, stopped.Kind);
        Assert.Equal(
            "Reading the bad password attempts was stopped: the list was not changed. Press “Bad password attempts (all DCs)” to read them again.",
            stopped.Message);
        Assert.Equal("AccountReview.Status.BadPasswordsStopped", stopped.Log.ToString());
        var again = Assert.IsType<PageStatusAction>(stopped.Action);
        Assert.Equal("Bad password attempts (all DCs)", again.Label);
        Assert.Same(review.ReadBadPasswordsCommand, again.Command);
        Assert.False(review.IsReadingDomainControllers);
        Assert.Equal(string.Empty, Assert.Single(review.Items)[AccountReviewColumns.BadPasswords]);

        // Read again, and this time the other domain controller answers.
        answer.SetResult();
        await review.ReadBadPasswordsCommand.ExecuteAsync(null);
        Assert.Equal($"{Dc01}: 4; {Dc02}: 4", Assert.Single(review.Items)[AccountReviewColumns.BadPasswords]);
    }

    [Fact]
    public async Task TheValues_AreDroppedByAChangeOfTheAccount_AndByANewCheck()
    {
        var scenario = await ReviewScenario.CreateAsync();
        var harness = scenario.Harness;
        var zaneta = scenario.Company.ZanetaSzymanska;
        Counters(harness.Session, zaneta, 3, harness.Time.GetUtcNow());
        using var review = await LockedAsync(scenario);
        await review.ReadBadPasswordsCommand.ExecuteAsync(null);
        Assert.NotEqual(string.Empty, Assert.Single(review.Items)[AccountReviewColumns.BadPasswords]);

        // The account was changed elsewhere and is read again: its values are gone, not carried over.
        harness.Changes.Publish([new DirectoryChange(DirectoryChangeKind.Modified, zaneta)]);
        await review.Refreshing;
        var row = Assert.Single(review.Items);
        Assert.Null(row.Facts.BadPasswords);
        Assert.Equal(string.Empty, row[AccountReviewColumns.BadPasswords]);
        Assert.Equal(string.Empty, row[AccountReviewColumns.LastBadPassword]);

        await review.ReadBadPasswordsCommand.ExecuteAsync(null);
        await review.RunCommand.ExecuteAsync(null);
        review.SelectedTile = review.Tiles.Single(t => t.Check == AccountCheck.Locked);
        Assert.Equal(string.Empty, Assert.Single(review.Items)[AccountReviewColumns.BadPasswords]);
    }

    [Fact]
    public async Task AnAccountReadAgainWhileTheDcsAnswer_GetsNoValuesFromBefore()
    {
        var scenario = await ReviewScenario.CreateAsync();
        var harness = scenario.Harness;
        var session = harness.Session;
        var zaneta = scenario.Company.ZanetaSzymanska;
        SeedControllers(session, Dc01, Dc02);
        Counters(session, zaneta, 3, harness.Time.GetUtcNow());
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.ConnectToServer = async (_, server, ct) =>
        {
            asked.TrySetResult();
            await answer.Task.WaitAsync(ct).ConfigureAwait(false);
            return new HookedSession(new FakeDomainControllerSession(session, server));
        };
        using var review = await LockedAsync(scenario);
        var reading = review.ReadBadPasswordsCommand.ExecuteAsync(null);
        await asked.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);

        harness.Changes.Publish([new DirectoryChange(DirectoryChangeKind.Modified, zaneta)]);
        await review.Refreshing;
        answer.SetResult();
        await reading.WaitAsync(TimeSpan.FromSeconds(20), Ct);

        var row = Assert.Single(review.Items);
        Assert.Null(row.Facts.BadPasswords);
        Assert.Equal(string.Empty, row[AccountReviewColumns.BadPasswords]);

        // The count does not speak for the account without values: the line says so and offers the read again.
        var said = review.Status.Current;
        Assert.Equal(PageStatusKind.Attention, said.Kind);
        Assert.Equal(
            "The bad password attempts were read on 2 of 2 domain controllers. Accounts with bad passwords counted now: 0. Accounts that changed while the domain controllers answered got no values: 1. Press “Bad password attempts (all DCs)” to read again.",
            said.Message);
        Assert.Equal("AccountReview.Status.BadPasswordsDone (2, 2, 0, 1)", said.Log.ToString());
        var again = Assert.IsType<PageStatusAction>(said.Action);
        Assert.Equal("Bad password attempts (all DCs)", again.Label);
        Assert.Same(review.ReadBadPasswordsCommand, again.Command);

        await review.ReadBadPasswordsCommand.ExecuteAsync(null);
        Assert.Equal($"{Dc01}: 3; {Dc02}: 3", row[AccountReviewColumns.BadPasswords]);
        Assert.Equal(PageStatusKind.Done, review.Status.Current.Kind);
    }

    [Fact]
    public async Task AnAccountReadAgainWhileTheOnlyDcAnswers_IsSaidSoToo()
    {
        var scenario = await ReviewScenario.CreateAsync();
        var harness = scenario.Harness;
        var session = harness.Session;
        var zaneta = scenario.Company.ZanetaSzymanska;
        ControllerListUnreadTests.BreakDomainControllerList(session, DirectoryErrorKind.AccessDenied);
        Counters(session, zaneta, 3, harness.Time.GetUtcNow());
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var review = await LockedAsync(scenario);
        var hold = 1;
        session.BeforeOperationAsync = async operation =>
        {
            if (operation.Attributes?.Contains(Attr.BadPwdCount) == true && Interlocked.Exchange(ref hold, 0) == 1)
            {
                asked.TrySetResult();
                await answer.Task.ConfigureAwait(false);
            }
        };
        var reading = review.ReadBadPasswordsCommand.ExecuteAsync(null);
        await asked.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);

        harness.Changes.Publish([new DirectoryChange(DirectoryChangeKind.Modified, zaneta)]);
        await review.Refreshing;
        answer.SetResult();
        await reading.WaitAsync(TimeSpan.FromSeconds(20), Ct);

        Assert.Equal(string.Empty, Assert.Single(review.Items)[AccountReviewColumns.BadPasswords]);
        var said = review.Status.Current;
        Assert.Equal(PageStatusKind.Attention, said.Kind);
        Assert.Equal(
            $"The list of domain controllers could not be read, so only {session.Info.Server} was asked. Accounts with bad passwords counted there: 0. Accounts that changed while the domain controllers answered got no values: 1. Press “Bad password attempts (all DCs)” to read again.",
            said.Message);
        Assert.Equal("AccountReview.Status.BadPasswordsNotListed (0, 1)", said.Log.ToString());
        Assert.Same(review.ReadBadPasswordsCommand, Assert.IsType<PageStatusAction>(said.Action).Command);
    }

    [Fact]
    public async Task TheSelectionIsAsked_AndTheListSortsByTheHighestCount()
    {
        var scenario = await ReviewScenario.CreateAsync();
        var harness = scenario.Harness;
        var session = harness.Session;
        var now = harness.Time.GetUtcNow();
        var jan = scenario.Company.JanKowalski;
        SeedControllers(session, Dc01);
        session.SetValues(jan, Attr.LockoutTime, ReviewScenario.FileTime(now.AddHours(-1)));
        Counters(session, jan, 1, now.AddHours(-1));
        Counters(session, scenario.Company.ZanetaSzymanska, 7, now.AddHours(-3));
        using var review = await LockedAsync(scenario);
        Assert.Equal(["Jan Kowalski", "Żaneta Szymańska"], review.Items.Select(r => r.Name));

        // Only the selected account is asked about.
        review.SelectedItem = review.Items[0];
        await review.ReadBadPasswordsCommand.ExecuteAsync(null);
        Assert.Equal($"{session.Info.Server}: 1", review.Items[0][AccountReviewColumns.BadPasswords]);
        Assert.Equal(string.Empty, review.Items[1][AccountReviewColumns.BadPasswords]);

        // The whole list when nothing is selected.
        review.SelectedItem = null;
        await review.ReadBadPasswordsCommand.ExecuteAsync(null);
        review.SortCommand.Execute(AccountReviewColumns.BadPasswords);
        Assert.Equal(["Jan Kowalski", "Żaneta Szymańska"], review.Items.Select(r => r.Name));
        review.SortCommand.Execute(AccountReviewColumns.BadPasswords);
        Assert.Equal(["Żaneta Szymańska", "Jan Kowalski"], review.Items.Select(r => r.Name));
        review.SortCommand.Execute(AccountReviewColumns.LastBadPassword);
        Assert.Equal(["Żaneta Szymańska", "Jan Kowalski"], review.Items.Select(r => r.Name));
    }

    [Fact]
    public async Task Polish_ColumnsCellsAndStatus()
    {
        var scenario = await ReviewScenario.CreateAsync(CultureInfo.GetCultureInfo("pl-PL"));
        var harness = scenario.Harness;
        using var review = await LockedAsync(scenario);

        await review.ReadBadPasswordsCommand.ExecuteAsync(null);

        Assert.Equal("Błędne hasła (na DC)", review.Columns[3].Header);
        Assert.Equal("Ostatnie błędne hasło", review.Columns[4].Header);
        var row = Assert.Single(review.Items);
        Assert.StartsWith("Brak zliczonych na ", row[AccountReviewColumns.BadPasswords], StringComparison.Ordinal);
        Assert.StartsWith(
            "Nie udało się odczytać listy kontrolerów domeny, więc zapytano tylko ", review.Status.Current.Message, StringComparison.Ordinal);
        Assert.Contains(harness.Session.Info.Server, review.Status.Current.Message, StringComparison.Ordinal);
    }

    private static void SeedControllers(FakeDirectorySession session, params string[] hosts)
    {
        for (var i = 0; i < hosts.Length; i++)
        {
            DomainControllerSeed.Add(session, hosts[i], pdc: i == 0);
        }
    }

    private static void Counters(FakeDirectorySession session, string dn, int count, DateTimeOffset time)
    {
        session.SetValues(dn, Attr.BadPwdCount, count.ToString(CultureInfo.InvariantCulture));
        session.SetValues(dn, Attr.BadPasswordTime, ReviewScenario.FileTime(time));
    }

    /// <summary>What another DC says about <paramref name="dn"/>: its own count and time (null: it has none).</summary>
    private static Func<DirectoryObject, DirectoryObject?> Changed(string dn, int count, DateTimeOffset? time) => obj =>
        string.Equals(obj.DistinguishedName, dn, StringComparison.OrdinalIgnoreCase)
            ? obj.With([
                new AttributeValues(Attr.BadPwdCount, [count.ToString(CultureInfo.InvariantCulture)]),
                new AttributeValues(Attr.BadPasswordTime, time is { } at ? [ReviewScenario.FileTime(at)] : []),
            ])
            : obj;

    private static async Task<AccountReviewViewModel> LockedAsync(ReviewScenario scenario)
    {
        var review = scenario.FactoryWithConnector().CreateAccountReview();
        await review.InitializeAsync();
        await review.RunCommand.ExecuteAsync(null);
        review.SelectedTile = review.Tiles.Single(t => t.Check == AccountCheck.Locked);
        return review;
    }

    private static string At(DateTimeOffset instant) => instant.UtcDateTime.ToString("g", CultureInfo.GetCultureInfo("en-US"));
}
