using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch.Renaming;
using AdMng.Core.Directory;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Wizards;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Wizards;

/// <summary>
/// The surname change window (docs/dev/p3-wizards.md 3, 9, 11) over the real engines and the fake directory: proposals and
/// typed values, stale values on <em>Next</em>, the plan into preview, execution, undo and <em>Back</em>, a failed or stopped
/// read, the global catalog and the end of the session.
/// </summary>
public sealed class SurnameChangeViewModelTests
{
    private static NameFieldViewModel Field(SurnameChangeViewModel window, NameChangeField field) => WizardTestBed.Field(window, field);

    // ---- Reading and proposals -------------------------------------------------------------------------------

    [Fact]
    public async Task AnAccount_IsReadWithItsValues_AndNothingIsProposedWithoutANewName()
    {
        var bed = await WizardTestBed.CreateAsync();
        using var window = bed.Harness.Factory.CreateSurnameChange(bed.Anna);
        Assert.Equal("Surname change", window.WindowTitle);
        Assert.False(window.IsReady);
        Assert.False(window.CanEdit);
        Assert.False(window.NextCommand.CanExecute(null));

        await window.InitializeAsync();

        Assert.True(window.IsReady);
        Assert.True(window.CanEdit);
        Assert.Equal("Surname change: Anna Kowalska", window.WindowTitle);
        Assert.Equal(Enum.GetValues<NameChangeField>(), window.Fields.Select(f => f.Field));
        Assert.Equal("Last Name", Field(window, NameChangeField.Surname).Label);
        Assert.Equal("Kowalska", Field(window, NameChangeField.Surname).Current);
        Assert.Equal("Anna Kowalska", Field(window, NameChangeField.FullName).Current);
        Assert.Equal("anna.kowalska@contoso.test", Field(window, NameChangeField.Mail).Current);
        Assert.Equal("anna.kowalska", Field(window, NameChangeField.SamAccountName).Current);
        Assert.All(window.Fields, f => Assert.False(f.IsApplied));
        Assert.True(window.HasCurrentAddress);
        Assert.True(window.KeepOldAddress);
        Assert.Equal(NameChangeMode.KeepFormat, window.Mode);
        Assert.Equal("Naming profile: Standard", window.ProfileText);
        Assert.Equal("Enter the new surname or given name.", window.Status.Current.Message);
        Assert.Null(window.ScopeNote);
        Assert.False(window.NextCommand.CanExecute(null));
        Assert.Empty(bed.Session.Writes);
        Assert.Equal(0, bed.Harness.Connector.GlobalCatalogConnectCount);
    }

    [Fact]
    public async Task ANewSurname_IsProposedEverywhere_ButTheLogonNameBeforeWindows2000IsOff()
    {
        var bed = await WizardTestBed.CreateAsync();
        using var window = await bed.OpenSurnameAsync();

        window.NewSurname = "Nowak";

        Assert.Equal("Nowak", Field(window, NameChangeField.Surname).Value);
        Assert.Equal("Anna Nowak", Field(window, NameChangeField.DisplayName).Value);
        Assert.Equal("Anna Nowak", Field(window, NameChangeField.FullName).Value);
        Assert.Equal("anna.nowak@contoso.test", Field(window, NameChangeField.UserPrincipalName).Value);
        Assert.Equal("anna.nowak@contoso.test", Field(window, NameChangeField.Mail).Value);
        var sam = Field(window, NameChangeField.SamAccountName);
        Assert.Equal("anna.nowak", sam.Value);
        Assert.False(sam.IsApplied);
        Assert.True(sam.CanApply);
        Assert.Equal("Changed only when you check the box.", sam.Note);
        Assert.False(Field(window, NameChangeField.GivenName).CanApply);
        Assert.False(Field(window, NameChangeField.GivenName).IsApplied);
        Assert.Equal("Values to write: 5.", window.Status.Current.Message);
        Assert.Equal("New logon names and addresses are checked in the whole forest (one domain).", window.ScopeNote);
        Assert.True(window.NextCommand.CanExecute(null));

        sam.IsApplied = true;

        Assert.StartsWith("The pre-Windows 2000 logon name changes", sam.Note, StringComparison.Ordinal);
        Assert.Equal("Values to write: 6.", window.Status.Current.Message);
    }

    [Fact]
    public async Task ATypedValueIsKept_AnEmptiedOneFollowsTheProposalsAgain_AndAnUncheckedBoxStays()
    {
        var bed = await WizardTestBed.CreateAsync();
        using var window = await bed.OpenSurnameAsync();
        window.NewSurname = "Now";
        var display = Field(window, NameChangeField.DisplayName);
        var full = Field(window, NameChangeField.FullName);

        display.Value = "Anna Nowak-Kowalska";
        full.IsApplied = false;
        window.NewSurname = "Nowak";

        Assert.True(display.IsTyped);
        Assert.Equal("Anna Nowak-Kowalska", display.Value);
        Assert.True(display.IsApplied);
        Assert.Equal("Anna Nowak", full.Value);
        Assert.False(full.IsApplied);
        Assert.Equal("anna.nowak@contoso.test", Field(window, NameChangeField.Mail).Value);

        display.Value = string.Empty;
        Assert.False(display.IsTyped);
        Assert.False(display.CanApply);
        window.NewSurname = "Wójcik";

        Assert.Equal("Anna Wójcik", display.Value);
        Assert.Equal("anna.wojcik@contoso.test", Field(window, NameChangeField.Mail).Value);
    }

    [Fact]
    public async Task TheNamingRules_AreUsedOnlyWithANewName_AndSaySo()
    {
        var bed = await WizardTestBed.CreateAsync();
        bed.Session.SetValues(bed.Anna, Attr.DisplayName, "Kowalska Anna");
        using var window = await bed.OpenSurnameAsync();

        window.Mode = NameChangeMode.NamingRules;

        Assert.True(window.UsesNamingRules);
        Assert.All(window.Fields, f => Assert.False(f.IsApplied));

        window.NewSurname = "Nowak";

        var display = Field(window, NameChangeField.DisplayName);
        Assert.Equal("Anna Nowak", display.Value);
        Assert.Equal(NameChangeOrigin.Rule, display.Origin);
        Assert.Equal("From the naming rules.", display.Note);

        window.Mode = NameChangeMode.KeepFormat;

        Assert.Equal("Nowak Anna", display.Value);
        Assert.Null(display.Note);
    }

    [Fact]
    public async Task AValueWithoutTheOldName_SaysSo_AndAnAccountWithoutAnAddressGetsNoProposal()
    {
        var bed = await WizardTestBed.CreateAsync();
        var dn = bed.Builder.AddUser("Jan", "Mazur", bed.Company.ItOu, new Dictionary<string, object?> { [Attr.SamAccountName] = "kd201" });
        using var window = await bed.OpenSurnameAsync(dn);
        window.NewSurname = "Nowak";

        var sam = Field(window, NameChangeField.SamAccountName);
        Assert.Equal("kd201", sam.Value);
        Assert.False(sam.CanApply);
        Assert.Equal("Does not contain the old name; it stays.", sam.Note);
        Assert.False(window.HasCurrentAddress);
        var mail = Field(window, NameChangeField.Mail);
        Assert.Empty(mail.Value);
        Assert.Equal("The account has no value; nothing is proposed.", mail.Note);
    }

    // ---- Next, the preview, execution, undo and Back ---------------------------------------------------------

    [Fact]
    public async Task AValueThatHoldsTheNewSurnameAlready_IsNotOffered_AndSaysSo()
    {
        var bed = await WizardTestBed.CreateAsync();
        bed.Session.SetValues(bed.Anna, Attr.DisplayName, "Anna Kowalska-Nowak");
        using var window = await bed.OpenSurnameAsync();

        window.NewSurname = "Kowalska-Nowak";

        var display = Field(window, NameChangeField.DisplayName);
        Assert.Equal("Anna Kowalska-Nowak", display.Value);
        Assert.False(display.CanApply);
        Assert.False(display.IsApplied);
        Assert.Equal("Already holds the new name; it stays.", display.Note);
        Assert.Equal("Anna Kowalska-Nowak", Field(window, NameChangeField.FullName).Value);
    }

    [Fact]
    public async Task ATypedLogonName_WithoutASuffix_IsNotPlanned()
    {
        var bed = await WizardTestBed.CreateAsync();
        using var window = await bed.OpenSurnameAsync();
        window.NewSurname = "Nowak";
        var logonName = Field(window, NameChangeField.UserPrincipalName);

        foreach (var typed in new[] { "a.nowak", "a.nowak@" })
        {
            logonName.Value = typed;
            await window.NextCommand.ExecuteAsync(null);

            Assert.True(window.IsDetailsStep);
            Assert.Equal("Type the logon name as name@suffix; the current suffix is @contoso.test.", window.Error);
            Assert.Null(window.Preview);
        }

        // Switched off, the typed text is not written and does not stand in the way.
        logonName.IsApplied = false;
        Assert.Null(window.Error);
        await WizardTestBed.NextAsync(window);
        window.BackCommand.Execute(null);

        logonName.IsApplied = true;
        logonName.Value = "a.nowak@firma.example";
        await WizardTestBed.NextAsync(window);
        Assert.Empty(bed.Session.Writes);
    }

    [Fact]
    public async Task ALogonNameForAnAccountWithoutOne_NeedsASuffixToo()
    {
        var bed = await WizardTestBed.CreateAsync();
        bed.Session.SetValues(bed.Anna, Attr.UserPrincipalName);
        using var window = await bed.OpenSurnameAsync();
        window.NewSurname = "Nowak";

        Field(window, NameChangeField.UserPrincipalName).Value = "a.nowak";
        await window.NextCommand.ExecuteAsync(null);

        Assert.True(window.IsDetailsStep);
        Assert.Equal("Type the logon name as name@suffix.", window.Error);

        Field(window, NameChangeField.UserPrincipalName).Value = "a.nowak@contoso.test";
        await WizardTestBed.NextAsync(window);
    }

    [Fact]
    public async Task Next_Preview_Execute_Undo_AndBack()
    {
        var bed = await WizardTestBed.CreateAsync();
        using var window = await bed.OpenSurnameAsync();
        var closed = new List<bool?>();
        window.CloseRequested += (_, result) => closed.Add(result);
        window.NewSurname = "Nowak";

        var preview = await WizardTestBed.NextAsync(window);

        Assert.Equal("Surname change: Anna Kowalska", preview.ChangeTitle);
        Assert.False(preview.IsExecuteDefault);
        Assert.Contains("New logon names and addresses are checked in the whole forest (one domain).", preview.Notes);
        Assert.Contains(preview.Notes, n => n.StartsWith("An Exchange email address policy", StringComparison.Ordinal));
        Assert.Contains("The path still holds the old name", WizardTestBed.PreviewText(preview), StringComparison.Ordinal);
        Assert.Same(preview.Status, window.Status.Front);
        Assert.False(window.CanEdit);
        Assert.Empty(bed.Session.Writes);

        await WizardTestBed.ExecuteAsync(preview);

        var renamed = $"CN=Anna Nowak,{bed.Company.ItOu}";
        Assert.Equal("Nowak", bed.Value(renamed, Attr.Sn));
        Assert.Equal("Anna Nowak", bed.Value(renamed, Attr.DisplayName));
        Assert.Equal("anna.nowak@contoso.test", bed.Value(renamed, Attr.UserPrincipalName));
        Assert.Equal("anna.nowak@contoso.test", bed.Value(renamed, Attr.Mail));
        Assert.Equal("anna.kowalska", bed.Value(renamed, Attr.SamAccountName));
        Assert.Equal(
            new[] { "SMTP:anna.nowak@contoso.test", "smtp:a.kowalska@contoso.test", "smtp:anna.kowalska@contoso.test" },
            bed.Values(renamed, Attr.ProxyAddresses).Order(StringComparer.Ordinal));
        Assert.True(window.ChangedDirectory);
        Assert.False(window.BackCommand.CanExecute(null));

        await WizardTestBed.UndoAsync(preview);

        Assert.Equal("Kowalska", bed.Value(bed.Anna, Attr.Sn));
        Assert.Equal("anna.kowalska@contoso.test", bed.Value(bed.Anna, Attr.UserPrincipalName));
        Assert.Equal("anna.kowalska@contoso.test", bed.Value(bed.Anna, Attr.Mail));
        Assert.True(window.BackCommand.CanExecute(null));
        Assert.True(window.ChangedDirectory);

        window.BackCommand.Execute(null);

        Assert.True(window.IsDetailsStep);
        Assert.Null(window.Status.Front);
        Assert.Equal("Nowak", window.NewSurname);
        var again = await WizardTestBed.NextAsync(window);
        Assert.Equal(bed.Anna, Assert.Single(again.Plan.Objects).DistinguishedName);

        await window.CancelCommand.ExecuteAsync(null);
        Assert.Equal([true], closed);
    }

    [Fact]
    public async Task TheSwitchesAreRespected_OnlyCheckedValuesAreWritten_AndTheOldAddressCanBeDropped()
    {
        var bed = await WizardTestBed.CreateAsync();
        using var window = await bed.OpenSurnameAsync();
        window.NewSurname = "Nowak";
        window.KeepOldAddress = false;
        Field(window, NameChangeField.FullName).IsApplied = false;
        Field(window, NameChangeField.UserPrincipalName).IsApplied = false;
        Field(window, NameChangeField.SamAccountName).IsApplied = true;

        var preview = await WizardTestBed.NextAsync(window);
        await WizardTestBed.ExecuteAsync(preview);

        Assert.Equal("Anna Nowak", bed.Value(bed.Anna, Attr.DisplayName));
        Assert.Equal("anna.nowak", bed.Value(bed.Anna, Attr.SamAccountName));
        Assert.Equal("anna.kowalska@contoso.test", bed.Value(bed.Anna, Attr.UserPrincipalName));
        Assert.Equal(["smtp:a.kowalska@contoso.test", "SMTP:anna.nowak@contoso.test"], bed.Values(bed.Anna, Attr.ProxyAddresses));
    }

    [Fact]
    public async Task AValueThatChangedMeanwhile_RenewsTheProposals_AndNothingIsPlanned()
    {
        var bed = await WizardTestBed.CreateAsync();
        using var window = await bed.OpenSurnameAsync();
        window.NewSurname = "Nowak";
        Field(window, NameChangeField.FullName).IsApplied = false;
        bed.Session.SetValues(bed.Anna, Attr.DisplayName, "Kowalska Anna");

        await window.NextCommand.ExecuteAsync(null);

        Assert.True(window.IsDetailsStep);
        Assert.Null(window.Preview);
        Assert.Equal("The account changed since it was read. The proposals were renewed: check them and press Next again.",
            window.Status.Current.Message);
        Assert.Equal("Kowalska Anna", Field(window, NameChangeField.DisplayName).Current);
        Assert.Equal("Nowak Anna", Field(window, NameChangeField.DisplayName).Value);
        Assert.False(Field(window, NameChangeField.FullName).IsApplied);

        var preview = await WizardTestBed.NextAsync(window);
        await WizardTestBed.ExecuteAsync(preview);
        Assert.Equal("Nowak Anna", bed.Value(bed.Anna, Attr.DisplayName));
    }

    [Fact]
    public async Task AnAccountThatIsGoneOnNext_CannotBeChanged()
    {
        var bed = await WizardTestBed.CreateAsync();
        using var window = await bed.OpenSurnameAsync();
        window.NewSurname = "Nowak";
        await bed.Session.DeleteAsync(bed.Anna, subtree: false, TestContext.Current.CancellationToken);

        await window.NextCommand.ExecuteAsync(null);

        Assert.True(window.IsDetailsStep);
        Assert.False(window.IsReady);
        Assert.Equal(PageStatusKind.Error, window.Status.Current.Kind);
        Assert.StartsWith("The name of “Anna Kowalska” cannot be changed", window.Status.Current.Message, StringComparison.Ordinal);
        Assert.False(window.NextCommand.CanExecute(null));
    }

    [Fact]
    public async Task AComputer_CannotBeChanged()
    {
        var bed = await WizardTestBed.CreateAsync();

        using var window = await bed.OpenSurnameAsync(bed.Company.Computer1);

        Assert.False(window.IsReady);
        Assert.Empty(window.Fields);
        Assert.Equal(PageStatusKind.Error, window.Status.Current.Kind);
        Assert.False(window.Status.Current.CanClose);
    }

    [Fact]
    public async Task AFailedRead_SaysWhy_AndCanBeReadAgain()
    {
        var bed = await WizardTestBed.CreateAsync();
        bed.Session.FailNext(FakeOperationKind.Get, bed.Anna, DirectoryErrorKind.AccessDenied);

        using var window = await bed.OpenSurnameAsync();

        Assert.False(window.IsReady);
        Assert.StartsWith("Could not read the data", window.Status.Current.Message, StringComparison.Ordinal);
        Assert.Equal("Read again", window.Status.Current.Action!.Label);

        await window.ReadAgainCommand.ExecuteAsync(null);

        Assert.True(window.IsReady);
        Assert.Equal("Enter the new surname or given name.", window.Status.Current.Message);
    }

    [Fact]
    public async Task AStoppedRead_LeavesNothing_AndCanBeReadAgain()
    {
        var bed = await WizardTestBed.CreateAsync();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bed.Session.BeforeOperationAsync = operation =>
            operation.Kind == FakeOperationKind.Get && operation.DistinguishedName == bed.Anna ? gate.Task : Task.CompletedTask;
        using var window = bed.Harness.Factory.CreateSurnameChange(bed.Anna);

        var opening = window.InitializeAsync();
        await Dialogs.B2Harness.WaitUntilAsync(() => window.Status.IsWorking);
        Assert.True(window.IsLoading);
        Assert.False(window.ReadAgainCommand.CanExecute(null));
        window.Status.CancelCommand.Execute(null);
        gate.SetResult();
        await opening;

        Assert.False(window.IsReady);
        Assert.Empty(window.Fields);
        Assert.Equal("Reading was stopped. Nothing is planned from a part of the data.", window.Status.Current.Message);

        bed.Session.BeforeOperationAsync = null;
        await window.ReadAgainCommand.ExecuteAsync(null);
        Assert.True(window.IsReady);
    }

    [Fact]
    public async Task Stop_DuringTheCheck_PlansNothing()
    {
        var bed = await WizardTestBed.CreateAsync();
        using var window = await bed.OpenSurnameAsync();
        window.NewSurname = "Nowak";
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bed.Session.BeforeOperationAsync = operation => operation.Kind == FakeOperationKind.Get ? gate.Task : Task.CompletedTask;

        var next = window.NextCommand.ExecuteAsync(null);
        await Dialogs.B2Harness.WaitUntilAsync(() => window.Status.IsWorking);
        Assert.True(window.IsBusy);
        Assert.False(window.CanEdit);
        window.Status.CancelCommand.Execute(null);
        gate.SetResult();
        await next;

        Assert.True(window.IsDetailsStep);
        Assert.Equal("The check was stopped. Nothing was changed.", window.Status.Current.Message);
        Assert.Empty(bed.Session.Writes);

        bed.Session.BeforeOperationAsync = null;
        await WizardTestBed.NextAsync(window);
    }

    // ---- The forest and the session --------------------------------------------------------------------------

    [Fact]
    public async Task InAForestOfSeveralDomains_TheGlobalCatalogFindsTheOwnerOfTheNewNames()
    {
        var bed = await WizardTestBed.CreateAsync();
        var (child, catalog) = bed.AddChildDomain();
        child.AddUser("Adam", "Nowicki", attributes: new Dictionary<string, object?> { [Attr.UserPrincipalName] = "anna.nowak@contoso.test" });
        using var window = await bed.OpenSurnameAsync();
        window.NewSurname = "Nowak";
        Assert.Equal(1, bed.Harness.Connector.GlobalCatalogConnectCount);
        Assert.Equal("New logon names and addresses are checked in the whole forest (global catalog on dc01.contoso.test).", window.ScopeNote);

        var preview = await WizardTestBed.NextAsync(window);

        Assert.Equal(1, preview.Plan.ErrorCount);
        Assert.Contains("already used", WizardTestBed.PreviewText(preview), StringComparison.Ordinal);
        Assert.Contains("Objects with errors stay unchanged: 1.", preview.Notes);
        Assert.Contains(window.ScopeNote!, preview.Notes);

        window.Dispose();
        await Dialogs.B2Harness.WaitUntilAsync(() => catalog.IsDisposed);
    }

    [Fact]
    public async Task WithoutAReadyGlobalCatalog_TheNewNamesAreCheckedInThisDomainOnly()
    {
        var bed = await WizardTestBed.CreateAsync();
        bed.AddChildDomain(globalCatalogReady: false);
        using var window = await bed.OpenSurnameAsync();
        window.NewSurname = "Nowak";
        Assert.Equal(0, bed.Harness.Connector.GlobalCatalogConnectCount);
        Assert.Equal("New logon names and addresses are checked in this domain only.", window.ScopeNote);

        var preview = await WizardTestBed.NextAsync(window);

        Assert.Contains("New logon names and addresses are checked in this domain only.", preview.Notes);
    }

    [Fact]
    public async Task WhenTheSessionEnds_TheGlobalCatalogCloses_AndNothingMoreIsPlanned()
    {
        var bed = await WizardTestBed.CreateAsync();
        var (_, catalog) = bed.AddChildDomain();
        using var window = await bed.OpenSurnameAsync();
        window.NewSurname = "Nowak";

        await bed.Harness.Sessions.DisconnectAsync();

        await Dialogs.B2Harness.WaitUntilAsync(() => catalog.IsDisposed);
        Assert.True(window.IsSessionEnded);
        Assert.False(window.CanEdit);
        Assert.False(window.NextCommand.CanExecute(null));
        Assert.False(window.ReadAgainCommand.CanExecute(null));
        Assert.Equal(window.SessionEndedMessage, window.Status.Current.Message);
        Assert.Null(window.ScopeNote);
    }

    [Fact]
    public async Task TheTextsFollowTheLanguage_AndNothingOfTheAccountIsSaved()
    {
        var bed = await WizardTestBed.CreateAsync(CultureInfo.GetCultureInfo("pl-PL"));
        using var window = await bed.OpenSurnameAsync();
        window.NewSurname = "Nowak";

        Assert.Equal("Zmiana nazwiska: Anna Kowalska", window.WindowTitle);
        Assert.Equal("Nazwisko", Field(window, NameChangeField.Surname).Label);
        Assert.Contains(window.Modes, m => m.Text == "Zachowaj format konta");
        Assert.Equal("Wartości do zapisania: 5.", window.Status.Current.Message);

        bed.Harness.Localizer.SetCulture(CultureInfo.GetCultureInfo("en-US"));

        Assert.Equal("Surname change: Anna Kowalska", window.WindowTitle);
        Assert.Equal("Last Name", Field(window, NameChangeField.Surname).Label);
        Assert.Contains(window.Modes, m => m.Text == "Keep the account’s format");
        Assert.Equal("Values to write: 5.", window.Status.Current.Message);
        Assert.DoesNotContain("Nowak", window.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Kowalska", window.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Nowak", Field(window, NameChangeField.Surname).ToString(), StringComparison.Ordinal);
        Assert.Empty(bed.Harness.Settings.Current.BulkCreate.LastProfileIds);
    }
}
