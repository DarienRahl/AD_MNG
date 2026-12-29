using AdMng.Core.Directory;
using AdMng.Core.EventLogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using AdMng.Testing;
using AdMng.Testing.EventLogs;

namespace AdMng.Presentation.Tests.EventLogs;

/// <summary>
/// The domain's list of DCs cannot be read (the search fails) or is empty (no sites container): only the window's DC is
/// read, so every event log document says which one and claims nothing about the others - no "all domain controllers",
/// no "nothing found" for the domain, in the summary, the empty lists, the status line or a file.
/// </summary>
public class ControllerListUnreadTests
{
    public static TheoryData<DirectoryErrorKind> Unreadable => new()
    {
        DirectoryErrorKind.Timeout,
        DirectoryErrorKind.NoSuchObject, // no sites container: the list is empty
    };

    internal static void BreakDomainControllerList(FakeDirectorySession session, DirectoryErrorKind kind) =>
        session.BeforeOperation = operation =>
        {
            if (operation.Search?.Filter.Contains("objectClass=server", StringComparison.Ordinal) == true)
            {
                throw new DirectoryException(kind, "list");
            }
        };

    private static string Window(EventLogHarness harness) => harness.Session.Info.Server;

    private static void AssertListAttention(PageStatus status, string window)
    {
        Assert.Equal(PageStatusKind.Attention, status.Kind);
        Assert.StartsWith($"Nie udało się odczytać listy kontrolerów domeny. Sprawdzono tylko: {window}.", status.Message, StringComparison.Ordinal);
        Assert.Equal("EvtLog.DcListUnread", status.Log.ToString());
    }

    private static async Task<string> ExportCsvAsync(EventLogHarness harness, Func<Task> export)
    {
        var path = Path.Combine(Path.GetTempPath(), "admng-test-" + Guid.NewGuid().ToString("N") + ".csv");
        try
        {
            harness.B2.Files.NextSavePath = path;
            await export();
            return await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [MemberData(nameof(Unreadable))]
    public async Task FailedLogons_SayOnlyTheWindowsDcWasChecked_AndClaimNothingAboutTheDomain(DirectoryErrorKind kind)
    {
        var harness = await EventLogHarness.CreateAsync();
        harness.Connector.Add(EventLogSamples.FailedLogonScenario());
        BreakDomainControllerList(harness.Session, kind);
        var window = Window(harness);
        var document = harness.Services.CreateFailedLogons();

        await document.RunAsync();

        Assert.Equal([window], document.Hosts.Select(h => h.Host));
        Assert.Equal([window], harness.Connector.OpenedHosts.Distinct(StringComparer.OrdinalIgnoreCase));
        Assert.StartsWith($"Nie udało się odczytać listy kontrolerów domeny. Sprawdzono tylko: {window}.", document.Notes[0].Text, StringComparison.Ordinal);
        Assert.True(document.Notes[0].IsWarning);
        Assert.StartsWith("Innych kontrolerów domeny nie da się rozpoznać wśród źródeł", document.Notes[1].Text, StringComparison.Ordinal);
        Assert.EndsWith($" · sprawdzono tylko: {window} (nie udało się odczytać listy kontrolerów domeny)", document.SummaryText, StringComparison.Ordinal);
        AssertListAttention(document.Status.Current, window);

        var csv = await ExportCsvAsync(harness, () => document.ExportCsvCommand.ExecuteAsync(null));
        Assert.Contains("Nie udało się odczytać listy kontrolerów domeny", csv, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Unreadable))]
    public async Task FailedLogons_WithNoFindings_DoNotSayThereAreNone(DirectoryErrorKind kind)
    {
        var harness = await EventLogHarness.CreateAsync();
        BreakDomainControllerList(harness.Session, kind);
        var window = Window(harness);
        var document = harness.Services.CreateFailedLogons();

        await document.RunAsync();

        Assert.Empty(document.Findings);
        Assert.Equal(
            $"W tym, co udało się odczytać z kontrolera domeny {window}, nie ma ustaleń. Listy kontrolerów domeny nie udało się odczytać, więc nie wynika z tego, że nie ma ataku.",
            document.ListNote);

        // The one log asked for cannot be read either: nothing can be said.
        harness.Connector.FailHost(window, EventLogAccessError.AccessDenied);
        await document.RunAsync();
        Assert.StartsWith("Żadnego dziennika nie odczytano w całości, a listy kontrolerów domeny nie udało się odczytać", document.ListNote, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Unreadable))]
    public async Task Lockout_NeverSaysTheAccountIsNotLockedOrHasNoSources_ForTheDomain(DirectoryErrorKind kind)
    {
        var harness = await EventLogHarness.CreateAsync();
        BreakDomainControllerList(harness.Session, kind);
        var window = Window(harness);
        var jan = harness.Company.JanKowalski;
        var document = harness.Services.CreateLockout(jan, "Jan Kowalski");

        await document.RunAsync();

        Assert.Null(document.Error);
        Assert.Equal([window], document.Hosts.Select(h => h.Host));
        Assert.Equal([window], document.DomainControllerRows.Select(r => r.Host));
        Assert.Equal($"Konto nie jest zablokowane na: {window}. Listy kontrolerów domeny nie udało się odczytać, więc może być zablokowane na innym.",
            document.LockStateText);
        Assert.Equal($"Brak blokady w przedziale na: {window}. Listy kontrolerów domeny nie udało się odczytać, więc mogła być na innym.",
            document.LastLockoutText);
        Assert.EndsWith($" Sprawdzono tylko: {window}.", document.CountsText, StringComparison.Ordinal);
        Assert.Equal($"W tym, co udało się odczytać z: {window}, nie znaleziono źródeł nieudanych prób. Listy kontrolerów domeny nie udało się odczytać, więc nie wynika z tego, że ich nie ma.",
            document.SourcesNote);
        Assert.StartsWith($"Nie udało się odczytać listy kontrolerów domeny. Sprawdzono tylko: {window}.", document.Notes[0].Text, StringComparison.Ordinal);
        Assert.DoesNotContain(document.Notes, n => n.Text.StartsWith("Żaden kontroler domeny", StringComparison.Ordinal));
        Assert.Contains(document.Notes, n => n.Text.StartsWith("W przedziale nie znaleziono zdarzenia blokady", StringComparison.Ordinal));
        Assert.EndsWith($" · sprawdzono tylko: {window} (nie udało się odczytać listy kontrolerów domeny)", document.StatusText, StringComparison.Ordinal);
        AssertListAttention(document.Status.Current, window);
    }

    [Theory]
    [MemberData(nameof(Unreadable))]
    public async Task Lockout_OfALockedAccount_KeepsTheAnswer_AndSaysWhereItCame(DirectoryErrorKind kind)
    {
        var harness = await EventLogHarness.CreateAsync();
        var jan = harness.Company.JanKowalski;
        harness.Session.SetValues(jan, Core.ActiveDirectory.Attr.LockoutTime, EventLogHarness.FileTime(harness.B2.Time.GetUtcNow().AddMinutes(-1)));
        harness.Connector.Add(EventLogSamples.LockoutScenario());
        BreakDomainControllerList(harness.Session, kind);
        var window = Window(harness);
        var document = harness.Services.CreateLockout(jan, "Jan Kowalski");

        await document.RunAsync();

        Assert.True(document.IsLockedNow);
        Assert.StartsWith("Konto jest teraz zablokowane na: DC01", document.LockStateText, StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith($". Sprawdzono tylko: {window}.", document.LastLockoutText, StringComparison.Ordinal);
        Assert.Equal([window], harness.Connector.OpenedHosts.Distinct(StringComparer.OrdinalIgnoreCase));

        var csv = await ExportCsvAsync(harness, () => document.ExportCsvCommand.ExecuteAsync(null));
        Assert.Contains("Nie udało się odczytać listy kontrolerów domeny", csv, StringComparison.Ordinal);

        // The texts follow the language.
        harness.B2.Localizer.SetCulture(System.Globalization.CultureInfo.GetCultureInfo("en-US"));
        await EventLogHarness.WaitAsync(() => document.LastLockoutText.EndsWith($". Checked only: {window}.", StringComparison.Ordinal));
        Assert.EndsWith($" · checked only: {window} (the list of domain controllers could not be read)", document.StatusText, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Unreadable))]
    public async Task DcHistory_NeverSaysNothingChanged_OrThatAllDomainControllersWereRead(DirectoryErrorKind kind)
    {
        var harness = await EventLogHarness.CreateAsync();
        BreakDomainControllerList(harness.Session, kind);
        var window = Window(harness);
        var document = harness.Services.CreateHistory(harness.Company.JanKowalski, "Jan Kowalski");

        await document.RunAsync();

        Assert.Equal([window], document.Hosts.Select(h => h.Host));
        Assert.Equal($"Zmiany: 0, logowania: 0 (nieudane: 0), sprawdzono tylko: {window} (nie udało się odczytać listy kontrolerów domeny)", document.StatusText);
        Assert.Equal(
            $"W tym, co udało się odczytać z kontrolera domeny {window}, nie znaleziono zdarzeń zmian. Listy kontrolerów domeny nie udało się odczytać, więc nie wynika z tego, że nic się nie zmieniło.",
            document.ChangesNote);
        Assert.Equal(
            $"W tym, co udało się odczytać z kontrolera domeny {window}, nie znaleziono zdarzeń logowania. Listy kontrolerów domeny nie udało się odczytać, więc nie wynika z tego, że logowań nie było.",
            document.LogonsNote);
        Assert.StartsWith($"Nie udało się odczytać listy kontrolerów domeny. Sprawdzono tylko: {window}.", document.Notes[0].Text, StringComparison.Ordinal);
        AssertListAttention(document.Status.Current, window);
    }

    [Theory]
    [MemberData(nameof(Unreadable))]
    public async Task DcHistory_OfAGroup_AndOfAnUnreadableLog(DirectoryErrorKind kind)
    {
        var harness = await EventLogHarness.CreateAsync();
        BreakDomainControllerList(harness.Session, kind);
        var window = Window(harness);
        var group = harness.Services.CreateHistory(harness.Company.GroupIt, "IT");

        await group.RunAsync();

        Assert.Equal($"Zmiany członków: 0, sprawdzono tylko: {window} (nie udało się odczytać listy kontrolerów domeny)", group.StatusText);

        harness.Connector.FailHost(window, EventLogAccessError.AccessDenied);
        var document = harness.Services.CreateHistory(harness.Company.JanKowalski, "Jan Kowalski");
        await document.RunAsync();

        Assert.StartsWith("Żadnego dziennika nie odczytano w całości, a listy kontrolerów domeny nie udało się odczytać", document.ChangesNote, StringComparison.Ordinal);
        Assert.Contains(document.Notes, n => n.Text.StartsWith($"Dziennika Zabezpieczenia na {window} nie odczytano w całości", StringComparison.Ordinal));
        Assert.DoesNotContain(document.Notes, n => n.Text.Contains("1 z 1", StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Unreadable))]
    public async Task Reader_SaysTheOneDomainControllerItOffers_AndThatNoMatchProvesNothing(DirectoryErrorKind kind)
    {
        var harness = await EventLogHarness.CreateAsync();
        BreakDomainControllerList(harness.Session, kind);
        var window = Window(harness);
        var reader = harness.Services.CreateReader();

        await reader.OpenAsync();

        Assert.Equal([window], reader.Sources.Select(s => s.Host));
        Assert.True(reader.HasControllerListNote);
        Assert.Equal($"Nie udało się odczytać listy kontrolerów domeny, więc jako kontroler domeny na liście jest tylko {window}. Mogą istnieć inne kontrolery domeny; można je dodać po pełnej nazwie DNS.",
            reader.ControllerListNote);
        Assert.Null(reader.SourceError);

        await reader.RunCommand.ExecuteAsync(null);

        Assert.Empty(reader.Rows);
        Assert.StartsWith($"W tym, co odczytano z: {window}, żadne zdarzenie nie pasuje do zapytania.", reader.ListNote, StringComparison.Ordinal);
        Assert.EndsWith($" · sprawdzono tylko: {window} (nie udało się odczytać listy kontrolerów domeny)", reader.StatusText, StringComparison.Ordinal);
        AssertListAttention(reader.Status.Current, window);

        // A computer alone is no claim about the domain's DCs.
        reader.ComputerText = "waw-pc001.contoso.test";
        reader.AddComputerCommand.Execute(null);
        reader.Sources[0].IsSelected = false;
        harness.Connector.AddHost("waw-pc001.contoso.test", "Security");
        await reader.RunCommand.ExecuteAsync(null);
        Assert.DoesNotContain("listy kontrolerów", reader.StatusText, StringComparison.Ordinal);
        Assert.Equal(harness.B2.Localizer[L.EventLogs.NoRecords], reader.ListNote);
        Assert.Equal(PageStatusKind.Idle, reader.Status.Current.Kind);
    }

    [Theory]
    [MemberData(nameof(Unreadable))]
    public async Task Reader_WithAnotherDomainControllerAddedByName_NamesEverySourceItRead(DirectoryErrorKind kind)
    {
        var harness = await EventLogHarness.CreateAsync();
        harness.Connector.Add(EventLogSamples.LockoutScenario());
        BreakDomainControllerList(harness.Session, kind);
        var window = Window(harness);
        var reader = harness.Services.CreateReader();
        await reader.OpenAsync();
        reader.ComputerText = EventLogHarness.Dc02;
        reader.AddComputerCommand.Execute(null);
        foreach (var source in reader.Sources)
        {
            source.IsSelected = true;
        }

        await reader.RunCommand.ExecuteAsync(null);

        var both = $"{window}, {EventLogHarness.Dc02}";
        Assert.NotEmpty(reader.Rows);
        Assert.EndsWith($" · sprawdzono tylko: {both} (nie udało się odczytać listy kontrolerów domeny)", reader.StatusText, StringComparison.Ordinal);
        AssertListAttention(reader.Status.Current, both);
        var csv = await ExportCsvAsync(harness, () => reader.ExportCsvCommand.ExecuteAsync(null));
        Assert.Contains($"Sprawdzono tylko: {both}.", csv, StringComparison.Ordinal);

        // The window's DC cannot be read, the one added by name is read whole: something was read.
        harness.Connector.FailHost(window, EventLogAccessError.AccessDenied);
        reader.EventIdsText = "1";
        await reader.RunCommand.ExecuteAsync(null);

        Assert.Empty(reader.Rows);
        Assert.StartsWith($"W tym, co odczytano z: {both}, żadne zdarzenie nie pasuje do zapytania.", reader.ListNote, StringComparison.Ordinal);
        Assert.EndsWith($" · sprawdzono tylko: {both} (nie udało się odczytać listy kontrolerów domeny)", reader.StatusText, StringComparison.Ordinal);

        // Nothing read at all: nothing can be said.
        harness.Connector.FailHost(EventLogHarness.Dc02, EventLogAccessError.AccessDenied);
        await reader.RunCommand.ExecuteAsync(null);
        Assert.StartsWith("Żadnego dziennika nie odczytano w całości, a listy kontrolerów domeny nie udało się odczytać", reader.ListNote, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Unreadable))]
    public async Task Lockout_KeepsTheAuditHint_OfWhatWasRead(DirectoryErrorKind kind)
    {
        var harness = await EventLogHarness.CreateAsync();
        var jan = harness.Company.JanKowalski;
        harness.Session.SetValues(jan, Core.ActiveDirectory.Attr.BadPwdCount, "3");
        harness.Session.SetValues(jan, Core.ActiveDirectory.Attr.BadPasswordTime, EventLogHarness.FileTime(harness.B2.Time.GetUtcNow().AddMinutes(-1)));
        BreakDomainControllerList(harness.Session, kind);
        var document = harness.Services.CreateLockout(jan, "Jan Kowalski");

        await document.RunAsync();

        Assert.Contains(document.Notes, n => n.Text.StartsWith("Nie znaleziono nieudanych prób konta", StringComparison.Ordinal)
            && n.Text.Contains("inspekcja niepowodzeń może być wyłączona", StringComparison.Ordinal));
        Assert.DoesNotContain(document.Notes, n => n.Text.StartsWith("Żaden kontroler domeny", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Reader_WithTheList_HasNoNote()
    {
        var harness = await EventLogHarness.CreateAsync();
        var reader = harness.Services.CreateReader();

        await reader.OpenAsync();

        Assert.False(reader.HasControllerListNote);
        Assert.Null(reader.ControllerListNote);
    }

    [Theory]
    [MemberData(nameof(Unreadable))]
    public async Task Reader_Export_CarriesTheWarning(DirectoryErrorKind kind)
    {
        var harness = await EventLogHarness.CreateAsync();
        harness.Connector.Add(EventLogSamples.LockoutScenario());
        BreakDomainControllerList(harness.Session, kind);
        var reader = harness.Services.CreateReader();
        await reader.OpenAsync();
        await reader.RunCommand.ExecuteAsync(null);

        var csv = await ExportCsvAsync(harness, () => reader.ExportCsvCommand.ExecuteAsync(null));

        Assert.Contains("Nie udało się odczytać listy kontrolerów domeny", csv, StringComparison.Ordinal);
    }
}
