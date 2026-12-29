using System.Globalization;
using System.Resources;
using AdMng.Core.Csv;
using AdMng.Core.Directory;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Repair;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Pki;
using AdMng.Presentation.Pki.Certificates;
using AdMng.Presentation.Pki.Repair;
using AdMng.Presentation.Tests.Pki.Certificates;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Pki;

/// <summary>
/// <i>Napraw…</i> of the AD CS security review (P3, docs/dev/p3-pki-remediation.md 4, 5 and 7) on the Polish PKI sample through
/// the real Core planner, executor and fake directory: which findings offer it, the dialog's choices and principals, the plan
/// preview with its notes, summary and typed template name, the new check after a write, Stop, the language switch and the
/// texts in both languages.
/// </summary>
public sealed class PkiRepairViewModelTests
{
    private const string Domain = "contoso.test";

    private static async Task<PkiSecurityReviewDocumentViewModel> OpenAsync(PkiHarness h, bool engines = true)
    {
        var services = new PkiServices(h.B2.Services, new CsvCodec(), h.Snapshot, h.TlsProbe, h.HealthProbe, engines ? h.B2.Engines : null);
        var review = new PkiSecurityReviewDocumentViewModel(services);
        await review.LoadAsync();
        Assert.Null(review.Error);
        return review;
    }

    private static PkiFindingRowViewModel Row(PkiSecurityReviewDocumentViewModel review, string cn, string code) =>
        review.Rows.Single(r => r.TemplateCn == cn && r.Code == code);

    private static PkiRepairChoiceViewModel Choice(PkiRepairViewModel dialog, PkiRepairKind kind) => dialog.Choices.Single(c => c.Kind == kind);

    /// <summary>Selects the finding and runs <i>Napraw…</i>; the dialog is played by <paramref name="play"/>.</summary>
    private static async Task RepairAsync(
        PkiHarness h, PkiSecurityReviewDocumentViewModel review, PkiFindingRowViewModel row, Func<PkiRepairViewModel, Task> play)
    {
        review.SelectedRow = row;
        h.B2.Dialogs.PlayRepair = play;
        Assert.True(review.RepairCommand.CanExecute(null));
        await review.RepairCommand.ExecuteAsync(null);
    }

    private static Task PrepareAsync(PkiRepairViewModel dialog, params PkiRepairKind[] kinds)
    {
        foreach (var kind in kinds)
        {
            Choice(dialog, kind).IsSelected = true;
        }

        Assert.True(dialog.PrepareCommand.CanExecute(null), dialog.PrepareHint);
        return dialog.PrepareCommand.ExecuteAsync(null);
    }

    private static async Task ExecuteAsync(PkiHarness h, ChangePlanPreviewViewModel preview)
    {
        h.B2.Dialogs.TypedConfirmAnswers.Enqueue(true);
        await preview.ExecuteCommand.ExecuteAsync(null);
        Assert.Equal(PlanPreviewStep.Results, preview.Step);
    }

    [Fact]
    public async Task Repair_IsOfferedForTemplateFindings_AndTheOthersSayWhyNot()
    {
        var h = await PkiHarness.CreateAsync();
        using var review = await OpenAsync(h);

        Assert.All(review.Rows.Where(r => r.Area == PkiFindingArea.Template), r => Assert.True(r.CanRepair && r.RepairHint is null, r.Code));
        var object_ = review.Rows.Single(r => r.Area == PkiFindingArea.PkiObject);
        Assert.False(object_.CanRepair);
        Assert.StartsWith("Tej uwagi nie da się tu naprawić: dotyczy obiektu PKI", object_.RepairHint, StringComparison.Ordinal);
        Assert.All(review.Rows.Where(r => r.Esc == "ESC14"), r =>
        {
            Assert.False(r.CanRepair);
            Assert.Contains("dotyczy kont", r.RepairHint, StringComparison.Ordinal);
        });

        Assert.False(review.RepairCommand.CanExecute(null));
        Assert.Null(review.RepairHint);
        var raised = new List<string?>();
        review.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        review.SelectedRow = object_;
        Assert.False(review.RepairCommand.CanExecute(null));
        Assert.True(review.HasRepairHint);
        Assert.Equal(object_.RepairHint, review.RepairHint);
        Assert.Contains(nameof(review.RepairHint), raised);
        review.SelectedRow = Row(review, PublicKeyTemplates.Esc1, PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth);
        Assert.True(review.RepairCommand.CanExecute(null));
        Assert.Null(review.RepairHint);
    }

    [Fact]
    public async Task Repair_NeedsTheRepairDialogsAndTheChangeEngines()
    {
        var h = await PkiHarness.CreateAsync();
        using var review = await OpenAsync(h, engines: false);

        review.SelectedRow = Row(review, PublicKeyTemplates.Esc1, PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth);

        Assert.True(review.SelectedRow!.CanRepair);
        Assert.False(review.RepairCommand.CanExecute(null));
        Assert.False(h.Services.CanRepairTemplates);
    }

    [Fact]
    public async Task TheDialog_ListsTheRepairsOfTheFinding_NonePreselected_BroadPrincipalsChecked()
    {
        var h = await PkiHarness.CreateAsync();
        using var review = await OpenAsync(h);

        await RepairAsync(h, review, Row(review, PublicKeyTemplates.Esc1, PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth), dialog =>
        {
            Assert.Equal("Naprawa szablonu – " + PublicKeyTemplates.Esc1, dialog.WindowTitle);
            Assert.Equal("ESC1 · Krytyczna · Wnioskujący podaje podmiot certyfikatu uwierzytelniania klienta", dialog.FindingHeader);
            Assert.Contains("Domain Users", dialog.FindingMessage, StringComparison.Ordinal);
            Assert.Contains("nazwy szablonu", dialog.Intro, StringComparison.Ordinal);
            Assert.Equal(
                [PkiRepairKind.RequireManagerApproval, PkiRepairKind.ClearSubjectFromRequest, PkiRepairKind.RequireAuthorizedSignature, PkiRepairKind.RemoveEnrollmentRights],
                dialog.Choices.Select(c => c.Kind));
            Assert.All(dialog.Choices, c => Assert.True(c.IsAvailable && !c.IsSelected && c.BlockerText is null && !c.LowersOnly));
            Assert.Null(dialog.NoRepairText);
            Assert.Equal("Wybierz co najmniej jedną zmianę.", dialog.PrepareHint);
            Assert.False(dialog.PrepareCommand.CanExecute(null));
            Assert.False(dialog.StopCommand.CanExecute(null));
            Assert.Empty(dialog.Problems);

            var removal = Choice(dialog, PkiRepairKind.RemoveEnrollmentRights);
            var users = Assert.Single(removal.Trustees);
            Assert.True(users.IsSelected);
            Assert.Equal("Domain Users · Szeroka grupa · kont: 8", users.Text);
            Assert.False(Choice(dialog, PkiRepairKind.RequireManagerApproval).HasTrustees);

            removal.IsSelected = true;
            Assert.Null(dialog.PrepareHint);
            Assert.True(dialog.PrepareCommand.CanExecute(null));
            users.IsSelected = false;
            Assert.Equal("Zaznacz co najmniej jedno konto lub grupę dla „Odbierz prawo rejestrowania”.", dialog.PrepareHint);
            Assert.False(dialog.PrepareCommand.CanExecute(null));
            return Task.CompletedTask;
        });

        Assert.Single(h.B2.Dialogs.RepairDialogs);
        Assert.Empty(h.B2.Dialogs.RepairPreviews);
        Assert.DoesNotContain(h.Session.Operations, o => o.IsWrite);
    }

    [Fact]
    public async Task APrincipalOutsideTheBroadGroups_IsListedButNotChecked_AndAVersion1TemplateOffersTheDaclOnly()
    {
        var h = await PkiHarness.CreateAsync();
        using var review = await OpenAsync(h);

        await RepairAsync(h, review, Row(review, PublicKeyTemplates.Esc13, PkiFindingCodes.IssuancePolicyLinkedToGroup), dialog =>
        {
            Assert.Equal([PkiRepairKind.RemoveEnrollmentRights, PkiRepairKind.RequireManagerApproval], dialog.Choices.Select(c => c.Kind));
            var group = Assert.Single(Choice(dialog, PkiRepairKind.RemoveEnrollmentRights).Trustees);
            Assert.False(group.IsSelected);
            Assert.Equal("GG_IT", group.Name);
            var approval = Choice(dialog, PkiRepairKind.RequireManagerApproval);
            Assert.True(approval.LowersOnly);
            Assert.Equal("Dla tej uwagi tylko obniża wagę: uwaga pozostanie.", approval.LowersOnlyText);
            return Task.CompletedTask;
        });

        await RepairAsync(h, review, Row(review, PublicKeyTemplates.Esc15, PkiFindingCodes.SchemaV1EnrolleeSuppliesSubject), dialog =>
        {
            var version = new[] { PkiRepairKind.RequireManagerApproval, PkiRepairKind.ClearSubjectFromRequest };
            Assert.All(version, kind =>
            {
                var choice = Choice(dialog, kind);
                Assert.False(choice.IsAvailable);
                Assert.True(choice.HasBlocker);
                Assert.StartsWith("Wersja schematu szablonu na to nie pozwala", choice.BlockerText, StringComparison.Ordinal);
                choice.IsSelected = true;
                Assert.False(choice.IsSelected);
            });
            Assert.True(Choice(dialog, PkiRepairKind.RemoveEnrollmentRights).IsAvailable);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task APreparedPlan_IsPreviewedWithItsWarnings_WhatChanges_AndTheTemplateNameToType()
    {
        var h = await PkiHarness.CreateAsync();
        using var review = await OpenAsync(h);
        var progress = new List<string>();

        h.B2.Dialogs.PlayRepairPreview = preview =>
        {
            Assert.Equal($"Naprawa szablonu certyfikatu „{PublicKeyTemplates.Esc1}”", preview.ChangeTitle);
            Assert.False(preview.IsExecuteDefault);
            Assert.True(preview.HasSettingChanges);
            var changes = preview.SettingChanges.Select(c => $"{c.Group}: {c.Setting}: {c.Before} → {c.After}").ToList();
            Assert.Contains("Ustawienia szablonu: Zatwierdzenie menedżera certyfikatów: niewymagane → wymagane", changes);
            Assert.Contains("Ustawienia szablonu: Wersja szablonu: 100.3 → 100.4", changes);
            Assert.Contains("Uprawnienia: Rejestrowanie – Domain Users: dozwolone → odebrane", changes);
            Assert.Contains("Uprawnienia: Włączone konta, które mogą się rejestrować: 8 → 1", changes);
            Assert.Contains("Prawo rejestrowania stracą: Domain Users (kont: 8). Włączone konta, które mogą się rejestrować: teraz 8, po zmianie 1.", preview.Notes);
            Assert.Contains("Z tego szablonu będą mogły się rejestrować tylko konta Tier 0.", preview.Notes);
            Assert.Contains("Każde żądanie będzie czekać na zatwierdzenie menedżera certyfikatów urzędu – także żądania autorejestracji.", preview.Notes);
            Assert.Contains("Urząd certyfikacji zastosuje zmianę dopiero po ponownym wczytaniu szablonów z Active Directory.", preview.Notes);
            return Task.CompletedTask;
        };
        await RepairAsync(h, review, Row(review, PublicKeyTemplates.Esc1, PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth), async dialog =>
        {
            dialog.Status.PropertyChanged += (_, _) => progress.Add(dialog.Status.Current.Message);
            await PrepareAsync(dialog, PkiRepairKind.RequireManagerApproval, PkiRepairKind.RemoveEnrollmentRights);
            Assert.NotNull(dialog.Plan);
            var request = dialog.PreviewRequest();
            Assert.Equal(PublicKeyTemplates.Esc1, request.ConfirmationText);
            Assert.Equal(
                $"Szablon certyfikatu „{PublicKeyTemplates.Esc1}” w domenie {Domain} zostanie zmieniony. "
                + $"Aby potwierdzić, wpisz jego nazwę ({PublicKeyTemplates.Esc1}).",
                request.ConfirmationMessage);
            Assert.False(request.ExecuteByEnter);
        });

        var shown = Assert.Single(h.B2.Dialogs.RepairPreviews);
        Assert.Contains(progress, m => m.StartsWith("Przygotowywanie planu", StringComparison.Ordinal));
        Assert.Equal(PlanPreviewStep.Preview, shown.Step);
        // Closed without executing: nothing written and no new check.
        Assert.DoesNotContain(h.Session.Operations, o => o.IsWrite);
        Assert.Equal(1, h.Snapshot.Reads);
        Assert.Equal(15, review.TotalCount);
    }

    [Fact]
    public async Task ExecutingThePreview_AsksForTheTemplateName_AndTheReviewChecksAgain()
    {
        var h = await PkiHarness.CreateAsync();
        using var review = await OpenAsync(h);
        var row = Row(review, PublicKeyTemplates.Esc1, PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth);
        h.B2.Dialogs.PlayRepairPreview = preview => ExecuteAsync(h, preview);

        await RepairAsync(h, review, row, dialog => PrepareAsync(dialog, PkiRepairKind.ClearSubjectFromRequest));

        var confirmation = Assert.Single(h.B2.Dialogs.TypedConfirmations);
        Assert.Equal(PublicKeyTemplates.Esc1, confirmation.Expected);
        Assert.Contains(Domain, confirmation.Message, StringComparison.Ordinal);
        var written = h.Session.Snapshot(h.TemplateDn(PublicKeyTemplates.Esc1))!;
        Assert.Equal("-2113929216", written.GetString("msPKI-Certificate-Name-Flag"));
        Assert.Equal(2, h.Snapshot.Reads);
        Assert.DoesNotContain(review.Rows, r => r.TemplateCn == PublicKeyTemplates.Esc1);
        Assert.Equal(14, review.TotalCount);
        Assert.NotNull(review.SelectedRow);
    }

    [Fact]
    public async Task Undo_InThePreview_RestoresTheTemplate_AndTheFindingIsBack()
    {
        var h = await PkiHarness.CreateAsync();
        using var review = await OpenAsync(h);
        var templateDn = h.TemplateDn(PublicKeyTemplates.Esc1);
        h.B2.Dialogs.PlayRepairPreview = async preview =>
        {
            await ExecuteAsync(h, preview);
            Assert.True(preview.UndoCommand.CanExecute(null));
            preview.UndoCommand.Execute(null);
            Assert.True(preview.IsRollbackPreview);
            Assert.False(preview.HasSettingChanges);
            await preview.ExecuteCommand.ExecuteAsync(null);
            Assert.Equal(PlanPreviewStep.Results, preview.Step);
        };

        await RepairAsync(h, review, Row(review, PublicKeyTemplates.Esc1, PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth),
            dialog => PrepareAsync(dialog, PkiRepairKind.ClearSubjectFromRequest, PkiRepairKind.RemoveEnrollmentRights));

        // The undo asks no name again; the template is as before and the review says so.
        Assert.Single(h.B2.Dialogs.TypedConfirmations);
        Assert.Equal("1", h.Session.Snapshot(templateDn)!.GetString("msPKI-Certificate-Name-Flag"));
        Assert.Equal(2, h.Snapshot.Reads);
        Assert.Contains(review.Rows, r => r.TemplateCn == PublicKeyTemplates.Esc1 && r.Code == PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth);
        Assert.Equal(15, review.TotalCount);
    }

    [Fact]
    public async Task TheSummary_SaysTheSubjectSource_TheSignature_AndTheSecurityExtensionInWords()
    {
        var h = await PkiHarness.CreateAsync();
        using var review = await OpenAsync(h);

        await RepairAsync(h, review, Row(review, PublicKeyTemplates.Esc1, PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth), async dialog =>
        {
            await PrepareAsync(dialog, PkiRepairKind.ClearSubjectFromRequest, PkiRepairKind.RequireAuthorizedSignature);
            var request = dialog.PreviewRequest();
            var changes = request.SettingChanges.ToDictionary(c => c.Setting, c => (c.Before, c.After));
            Assert.Equal(("Dostarcz w żądaniu", true), (changes["Nazwa podmiotu"].Before,
                changes["Nazwa podmiotu"].After!.StartsWith("Kompiluj na podstawie informacji usługi Active Directory: ", StringComparison.Ordinal)));
            Assert.Contains("UPN", changes["Nazwa podmiotu"].After, StringComparison.Ordinal);
            Assert.Equal(("0", "1, agenta rejestracji"), changes["Wymagane podpisy autoryzowane"]);
            Assert.Contains(request.Notes, n => n.StartsWith("O certyfikat będzie mógł wystąpić tylko agent rejestracji", StringComparison.Ordinal));
            Assert.Contains(request.Notes, n => n.StartsWith("Certyfikat będzie nazywał konto wnioskujące", StringComparison.Ordinal));
        });

        await RepairAsync(h, review, Row(review, PublicKeyTemplates.Esc9, PkiFindingCodes.NoSecurityExtensionClientAuth), async dialog =>
        {
            await PrepareAsync(dialog, PkiRepairKind.ClearNoSecurityExtension, PkiRepairKind.RequireManagerApproval);
            var request = dialog.PreviewRequest();
            Assert.Contains(request.SettingChanges, c => c is { Setting: "Rozszerzenie zabezpieczeń z SID", Before: "pomijane", After: "dodawane" });
            // Clearing the flag removes the finding, so approval beside it is not said to leave it.
            Assert.DoesNotContain("Zatwierdzanie tylko obniża wagę tej uwagi: uwaga pozostanie przy szablonie.", request.Notes);
        });

        await RepairAsync(h, review, Row(review, PublicKeyTemplates.Esc9, PkiFindingCodes.NoSecurityExtensionClientAuth), async dialog =>
        {
            await PrepareAsync(dialog, PkiRepairKind.RequireManagerApproval);
            Assert.Contains("Zatwierdzanie tylko obniża wagę tej uwagi: uwaga pozostanie przy szablonie.", dialog.PreviewRequest().Notes);
        });
    }

    [Fact]
    public async Task RemovingTheWriteRight_ShowsWhoLosesIt_AndTheFindingIsGoneAfterwards()
    {
        var h = await PkiHarness.CreateAsync();
        using var review = await OpenAsync(h);
        h.B2.Dialogs.PlayRepairPreview = async preview =>
        {
            Assert.Contains(preview.SettingChanges, c => c is
            {
                Setting: "Zmiana szablonu – Użytkownicy uwierzytelnieni", Before: "dozwolone", After: "odebrane", Group: "Uprawnienia",
            });
            Assert.DoesNotContain(preview.SettingChanges, c => c.Group == "Ustawienia szablonu");
            Assert.NotEmpty(preview.Rows);
            // The sample's writer cannot enroll, so nothing is said about enrollment.
            Assert.DoesNotContain(preview.Notes, n => n.Contains("rejestrować:", StringComparison.Ordinal));
            await ExecuteAsync(h, preview);
        };

        await RepairAsync(h, review, Row(review, PublicKeyTemplates.Esc4, PkiFindingCodes.TemplateWriteable), dialog =>
        {
            var writer = Assert.Single(Choice(dialog, PkiRepairKind.RemoveWriteRights).Trustees);
            Assert.True(writer.IsSelected);
            Assert.Equal("Użytkownicy uwierzytelnieni", writer.Name);
            return PrepareAsync(dialog, PkiRepairKind.RemoveWriteRights);
        });

        Assert.DoesNotContain(review.Rows, r => r.TemplateCn == PublicKeyTemplates.Esc4);
        Assert.Equal(2, h.Snapshot.Reads);
    }

    [Fact]
    public async Task ARepairThatIsAlreadyDone_KeepsTheDialogOpen_AndSaysWhy()
    {
        var h = await PkiHarness.CreateAsync();
        using var review = await OpenAsync(h);

        await RepairAsync(h, review, Row(review, PublicKeyTemplates.Esc1, PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth), async dialog =>
        {
            // Someone else set the approval meanwhile: the planner reads the template again.
            h.Session.SetValues(h.TemplateDn(PublicKeyTemplates.Esc1), "msPKI-Enrollment-Flag", "2");
            await PrepareAsync(dialog, PkiRepairKind.RequireManagerApproval);

            Assert.Null(dialog.Plan);
            Assert.True(dialog.HasProblems);
            Assert.Equal(["Szablon jest już taki, jaki zostawiłaby ta naprawa."], dialog.Problems);
            Assert.Equal(PageStatusKind.Attention, dialog.Status.Current.Kind);
            Assert.False(dialog.IsBusy);
            h.B2.Localizer.SetCulture(CultureInfo.GetCultureInfo("en-US"));
            Assert.Equal(["The template is already as the repair would leave it."], dialog.Problems);

            // A new choice drops the old reasons.
            Choice(dialog, PkiRepairKind.ClearSubjectFromRequest).IsSelected = true;
            Assert.False(dialog.HasProblems);
            Assert.Empty(dialog.Problems);
        });

        Assert.Empty(h.B2.Dialogs.RepairPreviews);
    }

    [Fact]
    public async Task ALanguageSwitch_KeepsTheChoices_AndRebuildsTheirTexts()
    {
        var h = await PkiHarness.CreateAsync();
        using var review = await OpenAsync(h);

        await RepairAsync(h, review, Row(review, PublicKeyTemplates.Esc1, PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth), dialog =>
        {
            var removal = Choice(dialog, PkiRepairKind.RemoveEnrollmentRights);
            removal.IsSelected = true;
            var raised = new List<string?>();
            removal.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

            h.B2.Localizer.SetCulture(CultureInfo.GetCultureInfo("en-US"));

            Assert.Same(removal, Choice(dialog, PkiRepairKind.RemoveEnrollmentRights));
            Assert.True(removal.IsSelected);
            Assert.Equal("Remove the right to enroll", removal.Text);
            Assert.Contains(nameof(removal.Text), raised);
            Assert.Equal("Domain Users · Broad group · accounts: 8", Assert.Single(removal.Trustees).Text);
            Assert.StartsWith("Repair template – ", dialog.WindowTitle, StringComparison.Ordinal);
            Assert.StartsWith("ESC1 · Critical · ", dialog.FindingHeader, StringComparison.Ordinal);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task Stop_WhilePreparing_KeepsTheDialogOpen_AndNothingIsPlanned()
    {
        var h = await PkiHarness.CreateAsync();
        using var review = await OpenAsync(h);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var templateDn = h.TemplateDn(PublicKeyTemplates.Esc1);

        await RepairAsync(h, review, Row(review, PublicKeyTemplates.Esc1, PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth), async dialog =>
        {
            h.Session.BeforeOperationAsync = async operation =>
            {
                if (operation.Kind == FakeOperationKind.Search && operation.DistinguishedName == templateDn)
                {
                    reading.TrySetResult();
                    await release.Task;
                }
            };
            // A bound button asks again only when told to: it must be told when Stop becomes possible.
            var stopOffered = false;
            dialog.StopCommand.CanExecuteChanged += (_, _) => stopOffered |= dialog.StopCommand.CanExecute(null);
            var preparing = PrepareAsync(dialog, PkiRepairKind.RequireManagerApproval);
            await reading.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
            Assert.True(stopOffered);
            Assert.True(dialog.IsPreparing);
            Assert.False(dialog.CanEdit);
            Assert.False(dialog.PrepareCommand.CanExecute(null));
            Assert.True(dialog.StopCommand.CanExecute(null));

            dialog.StopCommand.Execute(null);
            release.SetResult();
            await preparing;

            h.Session.BeforeOperationAsync = null;
            Assert.Null(dialog.Plan);
            Assert.False(dialog.IsPreparing);
            Assert.True(dialog.CanEdit);
            Assert.Equal("Przygotowywanie planu zatrzymano. Nic nie zostało zmienione.", dialog.Status.Current.Message);
            Assert.False(dialog.StopCommand.CanExecute(null));
            Assert.True(dialog.PrepareCommand.CanExecute(null));
        });

        Assert.Empty(h.B2.Dialogs.RepairPreviews);
        Assert.DoesNotContain(h.Session.Operations, o => o.IsWrite);
    }

    [Fact]
    public async Task ADeniedReadOfThePermissions_CanBeTriedAgain()
    {
        var h = await PkiHarness.CreateAsync();
        using var review = await OpenAsync(h);
        review.SelectedRow = Row(review, PublicKeyTemplates.Esc1, PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth);

        h.Session.BeforeOperation = operation =>
        {
            if (operation.Kind == FakeOperationKind.Search && operation.DistinguishedName.StartsWith("CN=Extended-Rights,", StringComparison.Ordinal))
            {
                throw new DirectoryException(DirectoryErrorKind.AccessDenied, "denied");
            }
        };
        await RepairAsync(h, review, review.SelectedRow!, async dialog =>
        {
            Assert.Empty(dialog.Choices);
            Assert.Null(dialog.PrepareHint);
            Assert.False(dialog.PrepareCommand.CanExecute(null));
            Assert.Equal(PageStatusKind.Error, dialog.Status.Current.Kind);
            Assert.StartsWith("Nie udało się odczytać uprawnień szablonu", dialog.Status.Current.Message, StringComparison.Ordinal);
            Assert.True(dialog.RetryCommand.CanExecute(null));

            h.Session.BeforeOperation = null;
            await dialog.RetryCommand.ExecuteAsync(null);
            Assert.Equal(4, dialog.Choices.Count);
            Assert.False(dialog.RetryCommand.CanExecute(null));
        });
    }

    [Fact]
    public async Task AFindingThatCannotBeRepaired_OpensNoDialog()
    {
        var h = await PkiHarness.CreateAsync();
        var services = new PkiServices(h.B2.Services, new CsvCodec(), h.Snapshot, batchEngines: h.B2.Engines);
        var snapshot = await h.Snapshot.GetAsync(false, null, TestContext.Current.CancellationToken);
        var expansion = await h.Snapshot.GetExpansionAsync(false, null, TestContext.Current.CancellationToken);
        var finding = new PkiFinding(PkiFindingCodes.PkiObjectWriteable, PkiFindingSeverity.Medium, PkiFindingArea.PkiObject, Guid.NewGuid(), []);

        Assert.Throws<ArgumentException>(() => new PkiRepairViewModel(services, snapshot, expansion, finding));
    }

    [Fact]
    public async Task AfterTheSessionEnds_NothingCanBePrepared_AndNoPreviewOpens()
    {
        var h = await PkiHarness.CreateAsync();
        using var review = await OpenAsync(h);

        await RepairAsync(h, review, Row(review, PublicKeyTemplates.Esc1, PkiFindingCodes.EnrolleeSuppliesSubjectClientAuth), async dialog =>
        {
            Choice(dialog, PkiRepairKind.RequireManagerApproval).IsSelected = true;
            await h.B2.Sessions.DisconnectAsync();

            Assert.True(dialog.IsSessionEnded);
            Assert.False(dialog.CanEdit);
            Assert.False(dialog.PrepareCommand.CanExecute(null));
            Assert.False(dialog.RetryCommand.CanExecute(null));
            Assert.Equal(dialog.SessionEndedMessage, dialog.Status.Current.Message);
        });

        Assert.Empty(h.B2.Dialogs.RepairPreviews);
        Assert.False(review.RepairCommand.CanExecute(null));
    }

    [Fact]
    public async Task TheCertificatesWindow_OffersTheRepairsInItsSecurityReview()
    {
        using var h = await CertificatesHarness.CreateAsync();
        using var window = h.WindowServices().CreateWindow();
        await window.InitializeAsync();

        await window.NavigateAsync(new PkiPageRequest(PkiPageKind.SecurityReview));

        var review = Assert.IsType<PkiSecurityReviewDocumentViewModel>(window.CurrentPage);
        Assert.True(review.Pki.CanRepairTemplates);
    }

    [Theory]
    [InlineData("pl-PL", PkiRepairWarningCode.StillCanEnrollFindingRemoved,
        "Nadal mogą się rejestrować (przez wpisy dziedziczone lub inne): GG_IT.")]
    [InlineData("en-US", PkiRepairWarningCode.StillCanEnrollFindingRemoved,
        "These can still enroll (through inherited or other entries): GG_IT.")]
    [InlineData("pl-PL", PkiRepairWarningCode.KeepsEnrollment,
        "Odbierane jest tylko prawo do zmiany szablonu. Nadal mogą się z niego rejestrować: GG_IT.")]
    [InlineData("en-US", PkiRepairWarningCode.KeepsEnrollment,
        "Only the right to change the template is taken away. These can still enroll from it: GG_IT.")]
    public void TheWarningsAboutWhoStillEnrolls_NameThemAndDoNotSayTheFindingStays(
        string culture, PkiRepairWarningCode code, string expected)
    {
        var warning = new PkiRepairWarning(code)
        {
            Principals = [new PkiPrincipal("S-1-5-21-1-2-3-1100", "GG_IT", PrincipalClass.Other, -1, true, null)],
        };

        Assert.Equal(expected, PkiRepairText.Warning(new ResxLocalizer(CultureInfo.GetCultureInfo(culture)), warning));
    }

    [Fact]
    public void EveryRepairKindBlockerWarningAndIssue_HasTextsInBothLanguages()
    {
        var resources = new ResourceManager(ResxLocalizer.ResourceBaseName, typeof(ResxLocalizer).Assembly);
        var keys = PkiRepairText.AllKeys().Concat(PkiRepairIssueCodes.All.Select(DisplayNames.IssueKey)).ToList();

        var missing = new[] { CultureInfo.InvariantCulture, CultureInfo.GetCultureInfo("pl") }
            .SelectMany(culture => keys
                .Where(k => string.IsNullOrWhiteSpace(resources.GetResourceSet(culture, createIfNotExists: true, tryParents: false)?.GetString(k)))
                .Select(k => $"{k} ({culture.Name})"))
            .ToList();

        Assert.Equal([], missing);
        Assert.Equal(keys.Count, keys.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal((PkiFindingCodes.All.Count - 2, "PkiRepair.NotRepairable.PkiObject"), (
            PkiFindingCodes.All.Count(d => PkiRepairCatalog.KindsFor(d.Code).Count > 0),
            PkiRepairText.NotRepairableKey(PkiFindingCodes.PkiObjectWriteable)));
        Assert.Equal(L.PkiRepair.NotRepairableAccount, PkiRepairText.NotRepairableKey(PkiFindingCodes.WeakExplicitMapping));
    }
}
