using System.Globalization;
using AdMng.Core.Delegation;
using AdMng.Presentation.Delegation;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Wizards;

namespace AdMng.Presentation.Tests.Delegation;

/// <summary>The Delegate Control wizard (docs/dev/p6-delegation.md 5.1 and 7) over the delegation sample.</summary>
public class DelegateControlViewModelTests
{
    private static async Task<(DelegationTestBed Bed, DelegateControlViewModel Wizard)> OpenAsync(
        string culture = "en-US", Func<DelegationTestBed, string>? target = null)
    {
        var bed = await DelegationTestBed.CreateAsync(culture);
        var wizard = await bed.ControlAsync(target?.Invoke(bed) ?? bed.Company.AccountingOu);
        return (bed, wizard);
    }

    [Theory]
    [InlineData("en-US", "Delegate Control – Księgowość", "Add principals and choose tasks to see the entries.", "Allow")]
    [InlineData("pl-PL", "Deleguj kontrolę – Księgowość", "Dodaj podmioty i wybierz zadania, aby zobaczyć wpisy.", "Zezwalaj")]
    public async Task TheList_HoldsTheEntriesOfTheChoice_AsItChanges(string culture, string title, string hint, string allow)
    {
        var (bed, wizard) = await OpenAsync(culture);

        Assert.True(wizard.IsReady);
        Assert.Equal(title, wizard.WindowTitle);
        Assert.Equal("Księgowość", wizard.TargetName);
        Assert.Equal("contoso.test/Firma/Pracownicy/Księgowość", wizard.TargetPath);
        Assert.Equal(DelegationTaskCatalog.All, wizard.Tasks.Select(t => t.Task));
        Assert.All(wizard.Tasks, t => Assert.NotEmpty(t.Text));
        Assert.Empty(wizard.Entries);
        Assert.Equal(hint, wizard.EntriesHint);
        Assert.False(wizard.NextCommand.CanExecute(null));

        await bed.AddPrincipalsAsync(wizard, bed.Sample.Helpdesk);
        var principal = Assert.Single(wizard.Principals);
        Assert.Equal(@"CONTOSO\GG_Helpdesk", principal.Account);
        Assert.False(principal.HasNote);
        Assert.Empty(wizard.Entries);

        DelegationTestBed.Check(wizard, DelegationTask.ResetPasswords);
        Assert.Equal(2, wizard.Entries.Count);
        Assert.Empty(wizard.EntriesHint);
        Assert.All(wizard.Entries, e =>
        {
            Assert.Equal(@"CONTOSO\GG_Helpdesk", e.Principal);
            Assert.Equal(allow, e.AccessText);
            Assert.NotEmpty(e.AccessibleName);
        });
        Assert.True(wizard.NextCommand.CanExecute(null));

        // Read all user information is among the entries of ManageUsers, and each entry is listed once.
        DelegationTestBed.Check(wizard, DelegationTask.ReadUsers, DelegationTask.ManageUsers);
        Assert.Equal(3, wizard.Entries.Count);

        await bed.AddPrincipalsAsync(wizard, bed.Company.GroupAccounting, bed.Sample.Helpdesk);
        Assert.Equal(2, wizard.Principals.Count);
        Assert.Equal(6, wizard.Entries.Count);
        Assert.Contains("6", wizard.Status.Current.Message, StringComparison.Ordinal);

        wizard.RemovePrincipalCommand.Execute(wizard.Principals[1]);
        wizard.RemovePrincipalCommand.Execute("not a row");
        Assert.Equal(3, wizard.Entries.Count);
    }

    [Fact]
    public async Task ALanguageChange_ReTextsTheChoicesAndTheList()
    {
        var (bed, wizard) = await OpenAsync();
        await bed.AddPrincipalsAsync(wizard, bed.Sample.Helpdesk);
        DelegationTestBed.Check(wizard, DelegationTask.JoinComputers);

        bed.B2.Localizer.SetCulture(CultureInfo.GetCultureInfo("pl-PL"));

        Assert.Equal("Deleguj kontrolę – Księgowość", wizard.WindowTitle);
        Assert.Equal("Dołączanie komputerów (tworzenie obiektów komputerów)", wizard.Tasks.Single(t => t.Task == DelegationTask.JoinComputers).Text);
        Assert.Equal("tworzenie obiektów klasy „Komputer”", Assert.Single(wizard.Entries).Rights);
        Assert.True(wizard.Tasks.Single(t => t.Task == DelegationTask.JoinComputers).IsSelected);
    }

    [Fact]
    public async Task Principals_SayWhyTheyNeedCareOrCannotGetRights()
    {
        var (bed, wizard) = await OpenAsync();
        var distribution = bed.B2.Builder.AddGroup("DL_Kontakt", bed.Company.GroupsOu, security: false);
        var contact = bed.B2.Builder.AddContact("Ewa", "Zielińska", bed.Company.GroupsOu);

        await bed.AddPrincipalsAsync(
            wizard, distribution, contact, bed.Company.JanKowalski, bed.B2.Builder.DomainAdminsDn, bed.B2.Builder.DomainUsersDn);

        DelegationPrincipalRow Row(string name) => wizard.Principals.Single(p => p.Name == name);
        Assert.Equal("A distribution group: it cannot hold rights.", Row("DL_Kontakt").Note);
        Assert.False(Row("DL_Kontakt").CanReceive);
        Assert.Equal("No security identifier: it cannot hold rights.", Row("Ewa Zielińska").Note);
        Assert.Equal("An account, not a group.", Row("Jan Kowalski").Note);
        Assert.Contains("Privileged (Tier 0).", Row("Domain Admins").Note, StringComparison.Ordinal);
        Assert.Contains("Includes nearly everybody", Row("Domain Users").Note, StringComparison.Ordinal);

        // Entries only for those that can get them.
        DelegationTestBed.Check(wizard, DelegationTask.JoinComputers);
        Assert.Equal(3, wizard.Entries.Count);

        // The plan says it, too: errors, nothing to execute.
        await wizard.NextCommand.ExecuteAsync(null);
        Assert.Equal(PlanWizardStep.Preview, wizard.Step);
        Assert.False(wizard.Preview!.ExecuteCommand.CanExecute(null));
    }

    [Fact]
    public async Task ThePlan_IsPreviewedWithItsNotes_NotStartedByEnter_ExecutedAndUndone()
    {
        var (bed, wizard) = await OpenAsync();
        var target = bed.Company.AccountingOu;
        var before = bed.Explicit(target).Count;
        await bed.AddPrincipalsAsync(wizard, bed.Sample.Helpdesk);
        DelegationTestBed.Check(wizard, DelegationTask.ResetPasswords, DelegationTask.LinkPolicies);

        await wizard.NextCommand.ExecuteAsync(null);

        var preview = wizard.Preview!;
        Assert.Equal(PlanWizardStep.Preview, wizard.Step);
        Assert.False(preview.IsExecuteDefault);
        Assert.Equal("Delegate control on Księgowość", preview.ChangeTitle);
        Assert.Equal(4, preview.Rows.Count);
        Assert.All(preview.Rows, r => Assert.Equal(@"CONTOSO\GG_Helpdesk", r.Attribute));
        Assert.Contains(preview.Rows, r => r.After == "added: Allow – reset password (descendant “User” objects only)");
        Assert.Contains(preview.Notes, n => n.StartsWith("Objects with inheritance turned off", StringComparison.Ordinal));

        await preview.ExecuteCommand.ExecuteAsync(null);

        Assert.Empty(bed.Dialogs.TypedConfirmations);
        Assert.True(wizard.ChangedDirectory);
        Assert.Equal(before + 4, bed.Explicit(target).Count);

        preview.UndoCommand.Execute(null);
        await preview.ExecuteCommand.ExecuteAsync(null);
        Assert.Equal(before, bed.Explicit(target).Count);
        Assert.Empty(bed.Dialogs.TypedConfirmations);
    }

    [Fact]
    public async Task ATier0Principal_IsConfirmedWithTheDomainName_AlsoForTheUndo()
    {
        var (bed, wizard) = await OpenAsync();
        await bed.AddPrincipalsAsync(wizard, bed.B2.Builder.DomainAdminsDn);
        DelegationTestBed.Check(wizard, DelegationTask.ReadUsers);
        bed.Dialogs.TypedConfirmAnswers.Enqueue(true);
        bed.Dialogs.TypedConfirmAnswers.Enqueue(true);

        await wizard.NextCommand.ExecuteAsync(null);
        await DelegationTestBed.ExecuteAsync(wizard.Preview!, undo: true);

        Assert.Equal(2, bed.Dialogs.TypedConfirmations.Count);
        Assert.All(bed.Dialogs.TypedConfirmations, c => Assert.Equal("contoso.test", c.Expected));
        Assert.Contains("Delegate control on Księgowość", bed.Dialogs.TypedConfirmations[0].Message, StringComparison.Ordinal);
        Assert.StartsWith("Undoing", bed.Dialogs.TypedConfirmations[1].Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADeclinedConfirmation_WritesNothing()
    {
        var (bed, wizard) = await OpenAsync(target: b => b.DomainDn);
        await bed.AddPrincipalsAsync(wizard, bed.Sample.Helpdesk);
        DelegationTestBed.Check(wizard, DelegationTask.ReadUsers);
        var before = bed.Explicit(bed.DomainDn).Count;

        await wizard.NextCommand.ExecuteAsync(null);
        await wizard.Preview!.ExecuteCommand.ExecuteAsync(null);

        Assert.Equal("contoso.test", wizard.TargetName);
        Assert.Single(bed.Dialogs.TypedConfirmations);
        Assert.Equal(before, bed.Explicit(bed.DomainDn).Count);
        Assert.False(wizard.ChangedDirectory);
    }

    [Fact]
    public async Task EntriesThatAreThere_AreNothingToChange()
    {
        var (bed, wizard) = await OpenAsync(target: b => b.Company.CompanyOu);
        await bed.AddPrincipalsAsync(wizard, bed.Sample.Helpdesk);
        DelegationTestBed.Check(wizard, DelegationTask.ResetPasswords);

        await wizard.NextCommand.ExecuteAsync(null);

        Assert.Equal(PlanWizardStep.Details, wizard.Step);
        Assert.Equal("There is nothing to change.", wizard.Status.Current.Message);
    }

    [Theory]
    [InlineData("CN=Users,DC=contoso,DC=test", "Control can be delegated on an OU or the domain.")]
    [InlineData("OU=Nie ma,DC=contoso,DC=test", "The container does not exist any more.")]
    public async Task OnlyAnOuOrTheDomain_CanBeTheTarget(string dn, string message)
    {
        var (_, wizard) = await OpenAsync(target: _ => dn);

        Assert.False(wizard.IsReady);
        Assert.Equal(message, wizard.Status.Current.Message);
        Assert.Equal(PageStatusKind.Error, wizard.Status.Current.Kind);
        Assert.False(wizard.AddPrincipalsCommand.CanExecute(null));
        Assert.False(wizard.NextCommand.CanExecute(null));
        Assert.Empty(wizard.EntriesHint);
    }

    [Fact]
    public async Task ReadingAgain_KeepsThePrincipals()
    {
        var (bed, wizard) = await OpenAsync();
        await bed.AddPrincipalsAsync(wizard, bed.Sample.Helpdesk);
        DelegationTestBed.Check(wizard, DelegationTask.JoinComputers);

        await wizard.ReadAgainCommand.ExecuteAsync(null);

        Assert.Equal(@"CONTOSO\GG_Helpdesk", Assert.Single(wizard.Principals).Account);
        Assert.Single(wizard.Entries);
    }

    [Fact]
    public async Task TheSessionEnding_DisablesTheWizard()
    {
        var (bed, wizard) = await OpenAsync();
        await bed.AddPrincipalsAsync(wizard, bed.Sample.Helpdesk);
        DelegationTestBed.Check(wizard, DelegationTask.JoinComputers);

        await bed.B2.Sessions.DisconnectAsync();

        Assert.True(wizard.IsSessionEnded);
        Assert.False(wizard.CanEdit);
        Assert.False(wizard.NextCommand.CanExecute(null));
        Assert.False(wizard.AddPrincipalsCommand.CanExecute(null));
    }

    [Fact]
    public async Task ToString_ShowsNoNames()
    {
        var (bed, wizard) = await OpenAsync();
        await bed.AddPrincipalsAsync(wizard, bed.Sample.Helpdesk);
        DelegationTestBed.Check(wizard, DelegationTask.JoinComputers);

        var texts = new[] { wizard.ToString(), wizard.Principals[0].ToString(), wizard.Entries[0].ToString() };

        Assert.All(texts, t => Assert.DoesNotContain("Helpdesk", t, StringComparison.Ordinal));
    }
}
