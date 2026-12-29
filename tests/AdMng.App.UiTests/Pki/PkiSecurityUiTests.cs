using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using AdMng.App.GroupPolicy;
using AdMng.App.Infrastructure;
using AdMng.App.Pki;
using AdMng.App.Services;
using AdMng.App.UiTests.Infrastructure;
using AdMng.App.Views;
using AdMng.App.Views.Pki;
using AdMng.Core.Pki;
using AdMng.Core.Pki.Tls;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Pki;
using AdMng.Presentation.Pki.Certificates;
using AdMng.Testing;
using AdMng.Testing.Pki;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AdMng.App.UiTests.Pki;

/// <summary>
/// <i>Przegląd bezpieczeństwa AD CS</i> and <i>Gotowość na silne mapowanie i NTAuth</i> as pages of the <i>Certyfikaty</i> window
/// (P1 W6 and P2a, design note docs/dev/p-certificate-services.md 2.5, 2.10, 3.4) over the Polish PKI sample: the review's virtualized list grouped by object
/// with severity dots, the chips, the details behind a splitter with the navigation and <i>Napraw…</i> (P3: the repair dialog,
/// the change plan preview with the typed template name and the new check), Ctrl+F into the search; the readiness report's six
/// areas, the LDAPS check only on its button; binding-error free.
/// </summary>
[Collection(UiTestCollection.Name)]
public sealed class PkiSecurityUiTests
{
    [Fact]
    public Task SecurityReview_ShowsTheFindingsGroupedByObject_TheDetails_TheChips_AndTheSearch() => WpfTestHost.RunAsync(async () =>
    {
        var probe = new FakeDomainControllerTlsProbe();
        await using var context = await UiTestContext.CreateAsync(language: "pl", PkiSecurityUiSupport.Configure(probe));
        context.Directory.AddPublicKeySample(context.Company);
        await context.ConnectAsync();
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        var shell = main.Shell;
        await shell.InitializeAsync();

        var review = await PkiSecurityUiSupport.OpenReviewAsync(context);
        Assert.Same(review, PkiSecurityUiSupport.Open(context, PkiDocumentKind.SecurityReview));
        var window = PkiSecurityUiSupport.Window(context);
        Assert.Single(Application.Current.Windows.OfType<CertificatesWindow>());
        Assert.DoesNotContain(shell.Documents, d => d is PkiDocumentBase);
        window.UpdateLayout();
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        var view = Assert.Single(UiWait.Descendants<PkiSecurityReviewView>(window), v => v.IsVisible);

        Assert.Equal("Przegląd bezpieczeństwa AD CS", view.TitleText.Text);
        Assert.Equal(TextTrimming.CharacterEllipsis, view.TitleText.TextTrimming);
        Assert.Equal(review.Rows.Count, view.FindingsList.Items.Count);
        Assert.Equal(review.Rows.Select(r => r.GroupText).Distinct(StringComparer.Ordinal).Count(), view.FindingsList.Items.Groups!.Count);
        Assert.True(VirtualizingPanel.GetIsVirtualizing(view.FindingsList));
        Assert.True(VirtualizingPanel.GetIsVirtualizingWhenGrouping(view.FindingsList));
        Assert.Equal(5, view.ChipsList.Items.Count);
        Assert.True(view.NotesBar.IsVisible);
        Assert.Equal(review.ScopeNote, view.ScopeNoteText.Text);
        Assert.False(view.NotesList.IsVisible);
        Assert.Single(UiWait.Descendants<PaneSplitter>(view));
        Assert.True(view.DetailsEmptyText.IsVisible);
        Assert.False(view.NoFixNoteText.IsVisible);
        Assert.False(view.RepairButton.IsEnabled);
        Assert.Empty(probe.Calls);

        // Headers wider than their texts (nothing trimmed).
        var gridView = (GridView)view.FindingsList.View;
        foreach (var column in gridView.Columns)
        {
            var text = Assert.IsType<string>(column.Header);
            var header = new TextBlock { Text = text };
            header.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Assert.True(column.Width > header.DesiredSize.Width + 16, text);
        }

        // A template finding: its details and the navigation to the template and the CA; nothing to open as an object.
        var esc1 = review.Rows.Single(r => r.TemplateCn == PublicKeyTemplates.Esc1);
        view.FindingsList.SelectedItem = esc1;
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Same(esc1, review.SelectedRow);
        Assert.True(view.DetailsScroll.IsVisible);
        Assert.Equal(("ESC1", esc1.Title, esc1.Message), (view.DetailsEsc.Text, view.DetailsTitle.Text, view.DetailsMessage.Text));
        Assert.Equal("Certipy: ESC1 · Locksmith: ESC1 · MDI: –", view.DetailsIds.Text);
        Assert.Equal((1, 1, 1), (view.PrincipalsList.Items.Count, view.FindingNotesList.Items.Count, view.RelatedList.Items.Count));
        Assert.True(view.OpenTemplateButton.IsEnabled);
        Assert.True(view.OpenCaButton.IsEnabled);
        Assert.False(view.OpenObjectButton.IsEnabled);
        Assert.Equal("Otwórz obiekt", view.OpenObjectButton.Content);
        Assert.True(view.RepairButton.IsEnabled);
        Assert.Equal("Napraw…", view.RepairButton.Content);
        Assert.Same(review.RepairCommand, view.RepairButton.Command);
        Assert.False(view.NoFixNoteText.IsVisible);

        // The first item of the list's context menu is the same command.
        var menu = view.FindingsList.ContextMenu!;
        menu.PlacementTarget = view.FindingsList;
        menu.IsOpen = true;
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Same(view.RepairMenuItem, menu.Items[0]);
        Assert.Equal("Napraw…", view.RepairMenuItem.Header);
        Assert.Same(review.RepairCommand, view.RepairMenuItem.Command);
        Assert.True(view.RepairMenuItem.IsEnabled);
        menu.IsOpen = false;
        await UiTestSupport.WaitForIdleAsync(rounds: 2);

        // An account finding opens the account.
        view.FindingsList.SelectedItem = review.Rows.First(r => r.Esc == "ESC14" && r.OpenDn is not null);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Equal("Otwórz konto", view.OpenObjectButton.Content);
        Assert.True(view.OpenObjectButton.IsEnabled);
        Assert.False(view.OpenTemplateButton.IsEnabled);

        // An account finding has no repair: the button is off and the details say why.
        Assert.False(view.RepairButton.IsEnabled);
        Assert.True(view.NoFixNoteText.IsVisible);
        Assert.Equal(review.SelectedRow!.RepairHint, view.NoFixNoteText.Text);
        Assert.Contains("dotyczy kont", view.NoFixNoteText.Text, StringComparison.Ordinal);

        // A chip filters; Ctrl+F reaches the document's search box.
        var high = review.Chips.Single(c => c.Severity == PkiFindingSeverity.High);
        high.IsSelected = true;
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Equal(high.Count, view.FindingsList.Items.Count);
        Assert.True(view.ClearFiltersButton.IsVisible);
        Assert.True(window.FocusSearch());
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.Same(view.SearchBox, FocusManager.GetFocusedElement(FocusManager.GetFocusScope(view.SearchBox)));
        review.ClearFiltersCommand.Execute(null);
        await UiTestSupport.WaitForIdleAsync(rounds: 2);
        Assert.Equal(review.TotalCount, view.FindingsList.Items.Count);
        Assert.False(view.ClearFiltersButton.IsVisible);
        context.AssertHealthy();
    });

    [Fact]
    public Task Repair_ShowsItsChoices_PreviewsThePlan_WritesItAfterTheTypedName_AndChecksAgain() => WpfTestHost.RunAsync(async () =>
    {
        await using var context = await UiTestContext.CreateAsync(language: "pl", PkiSecurityUiSupport.Configure(new FakeDomainControllerTlsProbe()));
        var sample = context.Directory.AddPublicKeySample(context.Company);
        await context.ConnectAsync();
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        await main.Shell.InitializeAsync();

        var review = await PkiSecurityUiSupport.OpenReviewAsync(context);
        var window = PkiSecurityUiSupport.Window(context);
        window.UpdateLayout();
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        var view = Assert.Single(UiWait.Descendants<PkiSecurityReviewView>(window), v => v.IsVisible);
        var localizer = context.Services.GetRequiredService<ILocalizer>();

        // The repair dialog is owned by the connection's active window (else by the main window), so activate it first.
        async Task PressRepairAsync()
        {
            window.Activate();
            await UiWait.UntilAsync(() => window.IsActive, "the Certificates window to be active");
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
            ControlHost.Press(view.RepairButton);
        }

        // A version 1 template: its settings are never edited - the boxes are off and say why; the permission repair is offered.
        view.FindingsList.SelectedItem = review.Rows.Single(r => r.TemplateCn == PublicKeyTemplates.Esc15 && r.Code == PkiFindingCodes.SchemaV1EnrolleeSuppliesSubject);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        var version1Checked = false;
        var version1 = UiWait.DriveModalAsync<PkiRepairWindow>(async dialog =>
        {
            await UiWait.InitializedAsync(dialog.Initialization);
            await UiWait.UntilAsync(() => dialog.ViewModel.Choices.Count > 0, "the repairs of the version 1 template");
            await UiTestSupport.WaitForIdleAsync(rounds: 3);
            var boxes = Boxes(dialog, "ChoiceBox");
            Assert.Equal(dialog.ViewModel.Choices.Select(c => c.IsAvailable), boxes.Select(b => b.IsEnabled));
            Assert.Equal(2, boxes.Count(b => !b.IsEnabled));
            var blockers = UiWait.Descendants<TextBlock>(dialog.ChoiceList).Where(t => t.Name == "ChoiceBlocker" && t.IsVisible).ToList();
            Assert.Equal(2, blockers.Count);
            Assert.All(blockers, t => Assert.StartsWith("Wersja schematu szablonu na to nie pozwala", t.Text, StringComparison.Ordinal));
            Assert.False(dialog.PrepareButton.IsEnabled);
            ControlHost.Press(dialog.CancelButton);
            await UiWait.UntilAsync(() => !dialog.IsVisible, "the repair dialog closes without a plan");
            version1Checked = true;
        });
        await PressRepairAsync();
        await version1;
        Assert.True(version1Checked); // DriveModalAsync returns quietly when no dialog appears
        Assert.DoesNotContain(context.Directory.Session.Operations, o => o.IsWrite);
        Assert.Empty(Application.Current.Windows.OfType<ChangePlanPreviewWindow>());

        // The ESC1 template: nothing is preselected, the broad group is checked; a language switch keeps the boxes; the plan is
        // previewed and written only after the template name was typed.
        var esc1 = review.Rows.Single(r => r.TemplateCn == PublicKeyTemplates.Esc1);
        view.FindingsList.SelectedItem = esc1;
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Task? previewDrive = null;
        var previewed = false;
        var dialogDrive = UiWait.DriveModalAsync<PkiRepairWindow>(async dialog =>
        {
            await UiWait.InitializedAsync(dialog.Initialization);
            await UiWait.UntilAsync(() => dialog.ViewModel.Choices.Count > 0, "the repairs of the finding");
            await UiTestSupport.WaitForIdleAsync(rounds: 3);
            Assert.Same(window, dialog.Owner);
            Assert.StartsWith(dialog.ViewModel.WindowTitle, dialog.Title, StringComparison.Ordinal);
            Assert.Equal(dialog.ViewModel.FindingHeader, dialog.FindingHeaderText.Text);
            Assert.Equal(esc1.Message, dialog.FindingMessageText.Text);
            var choices = Boxes(dialog, "ChoiceBox");
            Assert.Equal(4, choices.Count);
            Assert.All(choices, c => Assert.Equal((false, true), (c.IsChecked, c.IsEnabled)));
            var trustee = Assert.Single(Boxes(dialog, "TrusteeBox"));
            Assert.True(trustee.IsChecked);
            Assert.False(dialog.PrepareButton.IsEnabled);
            Assert.Equal("Wybierz co najmniej jedną zmianę.", dialog.PrepareHintText.Text);
            Assert.False(dialog.ProblemsNote.IsVisible);
            Assert.False(dialog.NoRepairNote.IsVisible);

            Toggle(choices[1]); // clear subject
            await UiTestSupport.WaitForIdleAsync(rounds: 2);
            Assert.True(dialog.ViewModel.Choices[1].IsSelected);
            Assert.True(dialog.PrepareButton.IsEnabled);
            localizer.SetCulture(CultureInfo.GetCultureInfo("en-US"));
            await UiTestSupport.WaitForIdleAsync(rounds: 3);
            Assert.StartsWith(dialog.ViewModel.WindowTitle, dialog.Title, StringComparison.Ordinal);
            Assert.Equal(localizer[L.PkiRepair.Prepare], dialog.PrepareButton.Content);
            Assert.Equal(dialog.ViewModel.FindingMessage, dialog.FindingMessageText.Text);
            Assert.Equal([false, true, false, false], choices.Select(c => c.IsChecked == true));
            localizer.SetCulture(CultureInfo.GetCultureInfo("pl-PL"));
            await UiTestSupport.WaitForIdleAsync(rounds: 3);

            previewDrive = UiWait.DriveModalAsync<ChangePlanPreviewWindow>(async preview =>
            {
                await UiTestSupport.WaitForIdleAsync(rounds: 3);
                Assert.False(preview.ExecuteButton.IsDefault);
                Assert.Contains(preview.ViewModel.Notes, n => n.StartsWith("Certyfikat będzie nazywał konto wnioskujące", StringComparison.Ordinal));
                var confirm = UiWait.DriveModalAsync<MessageDialogWindow>(message =>
                {
                    Assert.True(message.ViewModel.RequiresTypedConfirmation);
                    Assert.Equal(PublicKeyTemplates.Esc1, message.ViewModel.ExpectedText);
                    message.ViewModel.TypedText = PublicKeyTemplates.Esc1;
                    message.ViewModel.ConfirmCommand.Execute(null);
                    return Task.CompletedTask;
                });
                await preview.ViewModel.ExecuteCommand.ExecuteAsync(null);
                await confirm;
                await UiWait.UntilAsync(() => preview.ViewModel.Step == PlanPreviewStep.Results, "the results of the repair");
                previewed = true;
                preview.ViewModel.CloseCommand.Execute(null);
            });
            ControlHost.Press(dialog.PrepareButton);
            await UiWait.UntilAsync(() => !dialog.IsVisible, "the repair dialog closes with its plan");
        });
        await PressRepairAsync();
        await dialogDrive;
        Assert.NotNull(previewDrive);
        await previewDrive;
        Assert.True(previewed);

        // Written: the enrollee no longer supplies the subject, and the check ran again.
        Assert.Equal("-2113929216", context.Directory.Session.Snapshot(sample.Template(PublicKeyTemplates.Esc1))!.GetString("msPKI-Certificate-Name-Flag"));
        await UiWait.UntilAsync(
            () => !review.IsLoading && review.HasResult && review.Rows.All(r => r.TemplateCn != PublicKeyTemplates.Esc1),
            "the new check after the repair");
        context.AssertHealthy();
    });

    /// <summary>The check boxes of the repair dialog by their name in the XAML (the choices or the principals).</summary>
    private static List<CheckBox> Boxes(PkiRepairWindow dialog, string name) =>
        [.. UiWait.Descendants<CheckBox>(dialog).Where(b => b.Name == name)];

    private static void Toggle(CheckBox box) =>
        ((IToggleProvider)new CheckBoxAutomationPeer(box).GetPattern(PatternInterface.Toggle)!).Toggle();

    [Fact]
    public Task Readiness_ShowsTheSixAreas_AndProbesTheDomainControllersOnlyOnItsButton() => WpfTestHost.RunAsync(async () =>
    {
        var probe = new FakeDomainControllerTlsProbe();
        await using var context = await UiTestContext.CreateAsync(language: "pl", PkiSecurityUiSupport.Configure(probe));
        context.Directory.AddPublicKeySample(context.Company);
        PkiSecurityUiSupport.PresentTheSampleCertificate(probe);
        await context.ConnectAsync();
        var main = context.Services.GetRequiredService<MainWindow>();
        UiTestSupport.ShowOffScreen(main);
        var shell = main.Shell;
        await shell.InitializeAsync();

        var readiness = await PkiSecurityUiSupport.OpenReadinessAsync(context);
        var window = PkiSecurityUiSupport.Window(context);
        window.UpdateLayout();
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        var view = Assert.Single(UiWait.Descendants<PkiReadinessView>(window), v => v.IsVisible);

        Assert.Equal("Gotowość na silne mapowanie i NTAuth", view.TitleText.Text);
        Assert.Equal(6, view.GroupsList.Items.Count);
        Assert.Equal($"{readiness.SummaryText} · {readiness.LastRunText}", view.PageStatus.Message);
        Assert.True(view.ReadOnlyNoteText.IsVisible);
        Assert.False(view.PageStatus.IsWorking);
        Assert.Equal(PkiReadinessStatus.NotChecked, readiness.Groups.Single(g => g.Area == PkiReadinessArea.DomainControllerLdaps).Status);
        Assert.Empty(probe.Calls);

        Assert.True(view.CheckLdapsButton.IsEnabled);
        await PkiSecurityUiSupport.CheckLdapsAsync(readiness);
        await UiTestSupport.WaitForIdleAsync(rounds: 3);
        Assert.NotEmpty(probe.Calls);
        Assert.All(probe.Calls, c => Assert.Equal("dc01.contoso.test", c.Host, ignoreCase: true));
        var ldaps = readiness.Groups.Single(g => g.Area == PkiReadinessArea.DomainControllerLdaps);
        Assert.Equal(PkiReadinessStatus.Ok, ldaps.Status);
        Assert.All(ldaps.AllRows, r => Assert.StartsWith("Wystawca: Kontoso Wystawiający CA", r.Detail, StringComparison.Ordinal));
        Assert.Equal(PkiReadinessStatus.Problem, readiness.Groups.Single(g => g.Area == PkiReadinessArea.NtAuth).Status);
        Assert.Equal(6, view.GroupsList.Items.Count);
        context.AssertHealthy();
    });
}

/// <summary>The shared set-up of the PKI UI and screenshot tests (the sample's clock, the fake TLS probe, opening the pages).</summary>
internal static class PkiSecurityUiSupport
{
    /// <summary>
    /// The application on the sample's clock (2026-10-13 12:00 UTC, UTC as the local zone: the certificates' validity and the
    /// shown dates do not depend on the day the tests run) and with <paramref name="probe"/> as the DC LDAPS probe.
    /// </summary>
    public static Action<IServiceCollection> Configure(FakeDomainControllerTlsProbe probe) => services =>
    {
        services.Replace(ServiceDescriptor.Singleton<TimeProvider>(new ManualTimeProvider(PkiSamples.Now)));
        services.Replace(ServiceDescriptor.Singleton<IDomainControllerTlsProbe>(probe));
    };

    /// <summary>The sample DC presents its LDAPS certificate (issued by the issuing CA) on 636 and 3269.</summary>
    public static void PresentTheSampleCertificate(FakeDomainControllerTlsProbe probe)
    {
        foreach (var port in (int[])[636, 3269])
        {
            probe.Set(PkiSamples.DcHost, port, TlsProbeOutcome.Ok, PkiSamples.DcLdapsDer(), PkiSamples.IssuingCaDer);
        }
    }

    /// <summary>The connection's <i>Certyfikaty</i> window, once the navigator opened it.</summary>
    public static CertificatesWindow Window(UiTestContext context) =>
        Assert.IsType<CertificatesWindow>(context.Services.GetRequiredService<IWindowService>().FindOpen(ToolWindows.CertificatesKey));

    public static PkiDocumentBase Open(UiTestContext context, PkiDocumentKind kind) => Open(context, new PkiDocumentRequest(kind));

    /// <summary>
    /// The P1 document of <paramref name="request"/> on its page of the connection's <i>Certyfikaty</i> window, which the App's
    /// navigator opens or activates (as the shell's commands do).
    /// </summary>
    public static PkiDocumentBase Open(UiTestContext context, PkiDocumentRequest request)
    {
        context.Services.GetRequiredService<IPkiNavigator>().Open(PkiPageRequest.From(request));
        return Assert.IsAssignableFrom<PkiDocumentBase>(Window(context).ViewModel.CurrentPage);
    }

    /// <summary>Opens the security review and waits for its check.</summary>
    public static async Task<PkiSecurityReviewDocumentViewModel> OpenReviewAsync(UiTestContext context)
    {
        var review = Assert.IsType<PkiSecurityReviewDocumentViewModel>(Open(context, PkiDocumentKind.SecurityReview));
        await UiWait.UntilAsync(() => !review.IsLoading && review.HasResult, "the AD CS security review");
        Assert.Null(review.Error);
        return review;
    }

    /// <summary>Opens the readiness report and waits for its reads.</summary>
    public static async Task<PkiReadinessDocumentViewModel> OpenReadinessAsync(UiTestContext context)
    {
        var readiness = Assert.IsType<PkiReadinessDocumentViewModel>(Open(context, PkiDocumentKind.Readiness));
        await UiWait.UntilAsync(() => !readiness.IsLoading && readiness.HasResult, "the strong mapping and NTAuth readiness report");
        Assert.Null(readiness.Error);
        return readiness;
    }

    /// <summary>
    /// The <i>Certyfikaty</i> window on the page of <paramref name="request"/>, off-screen with a client area of the given size (the
    /// release pictures), not limited by the work area of the desktop of the build agent.
    /// </summary>
    public static async Task<CertificatesWindow> ShowForScreenshotAsync(UiTestContext context, PkiDocumentRequest request, double width, double height)
    {
        var viewModel = context.Services.GetRequiredService<CertificatesServices>().CreateWindow(PkiPageRequest.From(request));
        var window = Assert.IsType<CertificatesWindow>(context.Services.GetRequiredService<IWindowService>().CreateWindow(viewModel));
        window.MaxHeight = double.PositiveInfinity;
        await ScreenshotWriter.ShowWithClientSizeAsync(window, width, height);
        await UiWait.InitializedAsync(window.Initialization);
        return window;
    }

    /// <summary><i>Sprawdź certyfikaty LDAPS</i> and the wait for its probe.</summary>
    public static async Task CheckLdapsAsync(PkiReadinessDocumentViewModel readiness)
    {
        Assert.True(readiness.CheckLdapsCommand.CanExecute(null));
        await readiness.CheckLdapsCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => !readiness.IsCheckingLdaps, "the LDAPS check");
        Assert.Null(readiness.Error);
    }
}
