using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Resources;
using System.Text.RegularExpressions;
using AdMng.Core.Pki.Inventory;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Pki;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Pki;
using AdMng.Presentation.Pki.Certificates;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Settings.Catalog;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;
using AdMng.Testing.Pki;
using Microsoft.Extensions.DependencyInjection;

namespace AdMng.Presentation.Tests.Pki.Certificates;

/// <summary>
/// The release's state of <see cref="CertificateFeatures.SigFiles"/>: off (docs/dev/p-certificate-services.md 3.1, decision 22).
/// The <i>Certyfikaty</i> window issues <c>.pfx</c> files only, and no page, column, check, warning, message, command or setting
/// offers or asks for a <c>.sig</c> file. The <c>.sig</c> files that exist are still read: they say whose folder it is and
/// <i>W folderze</i> lists them; the preview of a re-issue names the one that keeps the earlier certificate. The tests walk the
/// view models, the command and settings lists and the resources for leftovers.
/// </summary>
public sealed partial class SigFilesNotOfferedTests
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");
    private static readonly CultureInfo Polish = CultureInfo.GetCultureInfo("pl-PL");
    private static readonly ResourceManager Resources = new(ResxLocalizer.ResourceBaseName, typeof(ResxLocalizer).Assembly);

    /// <summary>
    /// The texts of the resources that name a <c>.sig</c> file, each with why it cannot show while the files are not offered. A new
    /// text that names one must be gated in its view model and listed here.
    /// </summary>
    private static readonly string[] SigTexts =
    [
        // The page "Create .sig from a .pfx file" and its command: the window and the shell have neither.
        "CertWindow.Page.SigFromPfx", "CertWindow.Command.SigFromPfx", "CertWindow.Description.SigFromPfx",
        // The settings card of the flag: the catalog leaves it out.
        "Settings.Card.pki.sigForcePasswordChange.Description",
        // Controls of the wizard and of the page "Create .sig", shown only while OffersSig.
        "CertIssue.Sig.Writing", "CertIssue.Command.WriteSig", "CertIssue.Label.WriteSig", "CertIssue.Label.ForcePasswordChange",
        "CertIssue.Label.PasswordChoice",
        // The command of a lone .pfx and its check: not offered and not raised.
        "CertInventory.Folder.CreateSig", "CertInventory.Check.PfxWithoutSig",
        // The kind of a lone .pfx while the files are offered; off, the row says CertInventory.Kind.PfxNotOpened.
        "CertInventory.Kind.PfxWithoutSig",
        // About a .sig file that exists (reading them is not part of the switch).
        "CertInventory.Folder.SigUnreadable", "CertInventory.Check.UnreadableSig",
    ];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Lucja => KeyFileSamples.Lucja.SamAccountName;

    [GeneratedRegex(@"\.sig\b", RegexOptions.IgnoreCase)]
    private static partial Regex Sig();

    private static async Task<CertificatesHarness> CreateAsync(CultureInfo? culture = null)
    {
        var h = await CertificatesHarness.CreateAsync(culture, sigFiles: false);
        await h.B2.Settings.UpdateAsync(s => s.Pki.KeyFileRoot = KeyFileSamples.Root, Ct);
        return h;
    }

    [Fact]
    public async Task TheShippedSwitch_IsOff_AlsoInTheServicesTheProgramRegisters()
    {
        Assert.False(CertificateFeatures.Default.SigFiles);
        Assert.False(new CertificateFeatures().SigFiles);

        var services = new ServiceCollection();
        services.AddAdMngPki();
        await using var provider = services.BuildServiceProvider();
        Assert.False(provider.GetRequiredService<CertificateFeatures>().SigFiles);

        // A host that registered its own value first keeps it.
        services = new ServiceCollection();
        services.AddSingleton(new CertificateFeatures { SigFiles = true });
        services.AddAdMngPki();
        await using var own = services.BuildServiceProvider();
        Assert.True(own.GetRequiredService<CertificateFeatures>().SigFiles);
    }

    [Fact]
    public async Task TheWindow_HasNoSigPage_AndARequestForItOpensStart()
    {
        using var h = await CreateAsync(English);
        var services = h.WindowServices();

        using var window = services.CreateWindow();
        await window.InitializeAsync();

        Assert.DoesNotContain(window.Pages, p => p.Kind == PkiPageKind.SigFromPfx);
        Assert.Equal(Enum.GetValues<PkiPageKind>().Length - 1, window.Pages.Count);
        Assert.DoesNotContain(window.Pages.SelectMany(p => new[] { p.Id, p.Title, p.Description }), t => Sig().IsMatch(t));
        await window.NavigateAsync(new PkiPageRequest(PkiPageKind.SigFromPfx) { Path = @"D:\klucze\lzolc-nowak.pfx" });
        Assert.Equal(PkiPageKind.Start, window.CurrentKind);
        Assert.Equal(PkiPageIds.Window, window.SelectedPageId);
        for (var i = 0; i < window.Pages.Count * 2; i++)
        {
            window.NextPageCommand.Execute(null);
            Assert.NotEqual(PkiPageKind.SigFromPfx, window.CurrentKind);
        }

        using var opened = services.CreateWindow(new PkiPageRequest(PkiPageKind.SigFromPfx));
        await opened.InitializeAsync();
        Assert.Equal(PkiPageKind.Start, opened.CurrentKind);
    }

    [Fact]
    public async Task TheShell_AndTheStartPage_OfferNoSigCommand()
    {
        using var h = await CreateAsync();
        var b2 = h.B2;
        using var shell = new Presentation.Shell.ShellViewModel(
            b2.Lists,
            new Presentation.Navigation.NavigationTreeViewModel(b2.Sessions, b2.Settings, b2.Localizer, b2.Dispatcher, b2.Errors, b2.Views, b2.Changes, pki: h.Pki.Factory),
            b2.Activities,
            h.Coordinator,
            b2.Views,
            b2.Dialogs,
            b2.Files,
            b2.Clipboard,
            b2.Notifications,
            new Core.Csv.CsvCodec(),
            b2.Regional,
            pkiNavigator: h.Navigator,
            issuance: h.Session,
            certificateFeatures: h.Features);
        await shell.InitializeAsync();

        Assert.True(shell.CanOpenCertificatesWindow);
        Assert.DoesNotContain(shell.CommandDescriptors, d => d.Id == PkiPageIds.SigFromPfx);
        Assert.False(shell.OpenCertificatesSigFromPfxCommand.CanExecute(null));
        Assert.True(shell.OpenCertificatesIssueCommand.CanExecute(null));
        Assert.DoesNotContain(shell.CommandDescriptors, d => Sig().IsMatch(b2.Localizer[d.TitleKey]));
        Assert.Empty(h.Navigator.Opened);

        using var start = new CertificatesStartPageViewModel(h.WindowServices());
        await start.ActivateAsync(null);
        Assert.False(start.OffersSig);
        Assert.False(start.SigFromPfxCommand.CanExecute(null));
        Assert.True(start.IssueCommand.CanExecute(null));
        AssertNoSig(start);
    }

    [Theory]
    [InlineData("pl-PL")]
    [InlineData("en-US")]
    public async Task TheSettings_HaveNoSigCard_SearchNorExport_AndKeepTheStoredValue(string culture)
    {
        var h = await B2Harness.CreateAsync(CultureInfo.GetCultureInfo(culture));
        await h.Settings.UpdateAsync(s => s.Pki.SigForceChangeAtFirstUse = true, Ct);

        Assert.DoesNotContain(SettingsCatalog.Cards, c => c.Id == "pki.sigForcePasswordChange");
        Assert.DoesNotContain(SettingsCatalog.Descriptors, d => d.Paths.Contains("pki.sigForceChangeAtFirstUse"));
        Assert.DoesNotContain(SettingsCatalog.DescriptorsOf(null), d => d.NeedsSigFiles);
        Assert.Contains(SettingsCatalog.CardsOf(new CertificateFeatures { SigFiles = true }), c => c.Id == "pki.sigForcePasswordChange");
        // The stored value stays in the file as the program's own state.
        Assert.Contains(SettingsCatalog.InternalState, i => i.Path == "pki.sigForceChangeAtFirstUse" && i.Kind == SettingKind.State);
        // Markup that names the card and hides it does not fail.
        Assert.Equal("pki.sigForcePasswordChange", SettingsCatalog.Card("pki.sigForcePasswordChange").Id);

        using var settings = new SettingsViewModel(h.Services, h.Theme);
        Assert.False(settings.Pki.OffersSig);
        Assert.DoesNotContain("pki.sigForcePasswordChange", settings.Cards.Keys);
        Assert.DoesNotContain(
            settings.Cards.Values.SelectMany(c => new[] { c.Title, c.Description, c.ValueText ?? string.Empty })
                .Concat(settings.Categories.SelectMany(c => new[] { c.Title, c.Description }))
                .Append(settings.Pki.Hint)
                .Append(settings.Pki.CertificatesHint),
            t => Sig().IsMatch(t));

        foreach (var query in (string[])["sig", ".sig", "flag", "flaga", "pfx", "hasło", "password"])
        {
            settings.SearchText = query;
            Assert.DoesNotContain(settings.Results, r => r.Card?.Id == "pki.sigForcePasswordChange");
            Assert.DoesNotContain(settings.Results.SelectMany(r => new[] { r.Title, r.Description }), t => Sig().IsMatch(t));
        }

        // Another change saves; the stored flag is not touched. An export does not carry it, and a file that does is ignored.
        settings.Pki.KeyFilePasswordLength = 20;
        await settings.SaveCommand.ExecuteAsync(null);
        Assert.Equal(20, h.Settings.Current.Pki.KeyFilePassphraseLength);
        Assert.True(h.Settings.Current.Pki.SigForceChangeAtFirstUse);
        var exported = SettingsTransfer.Export(h.Settings.Current, SettingsTransfer.Groups(mailSender: true, connections: true), "1.1.0");
        Assert.DoesNotContain("sigForce", exported, StringComparison.Ordinal);
        var draft = SettingsDraft.Clone(h.Settings.Current);
        var imported = SettingsTransfer.Apply(
            SettingsTransfer.Parse("""{ "format": "AdMng.Settings", "version": 1, "settings": { "pki": { "sigForceChangeAtFirstUse": false } } }"""), draft);
        Assert.Empty(imported.Changed);
        Assert.True(draft.Pki.SigForceChangeAtFirstUse);
    }

    [Theory]
    [InlineData("pl-PL")]
    [InlineData("en-US")]
    public async Task TheWizard_WritesOnlyThePfx_AndNoStepResultOrReportSaysSig(string culture)
    {
        using var h = await CreateAsync(CultureInfo.GetCultureInfo(culture));
        // Łucja has the scripts' .sig and .pfx of a certificate that is still valid; Jan a .pfx alone, with nothing to say whose.
        var earlier = h.AddKeyFile(KeyFileSamples.Lucja, Lucja);
        var earlierContent = h.Files.Content(earlier)!;
        h.Files.AddFile(CertificatesHarness.KeyFile(KeyFileSamples.Jan, ".pfx"), [1, 2, 3]);
        using var page = new CertificatesIssuePageViewModel(h.WindowServices());

        Assert.False(page.OffersSig);
        Assert.False(page.WriteSig);
        Assert.False(page.ForcePasswordChange);
        await page.ActivateAsync(new PkiPageRequest(PkiPageKind.Issue) { People = [h.Sample.Lucja, h.Sample.Jan] });

        // Whatever the view set, the switch holds.
        page.WriteSig = true;
        page.ForcePasswordChange = true;
        await page.NextCommand.ExecuteAsync(null);
        page.SelectedTemplate = page.Templates.Single(t => t.Cn == KeyFileTemplates.Signing);
        await page.NextCommand.ExecuteAsync(null);
        page.SelectedAgent ??= page.Agents.First(a => a.IsUsable);
        await page.NextCommand.ExecuteAsync(null);
        Assert.Equal(IssueStep.Files, page.Step);
        Assert.NotEmpty(page.LayoutPreview);
        Assert.All(page.LayoutPreview, l => Assert.EndsWith(".pfx", l.Paths, StringComparison.Ordinal));
        AssertNoSig(page);

        await page.NextCommand.ExecuteAsync(null);
        Assert.Equal(IssueStep.Preview, page.Step);
        // The folder with a lone .pfx needs the operator's tick; the earlier certificate of the .sig folder stays valid.
        var jan = page.PlanPeople.Single(p => p.DistinguishedName == h.Sample.Jan);
        Assert.True(jan.NeedsOwnerConfirmation);
        var lucja = page.PlanPeople.Single(p => p.DistinguishedName == h.Sample.Lucja);
        Assert.False(lucja.CanRevokePrevious);
        Assert.Contains(lucja.Plan.Changes[0].Issues, i => i.Code == KeyFileIssueCodes.SigKeepsPrevious);
        // The warning names the file that is there, which is the one .sig the preview mentions: nothing of it is offered.
        var existing = Path.GetFileName(earlier);
        Assert.Contains(existing, lucja.IssueText, StringComparison.Ordinal);
        Assert.DoesNotContain(lucja.Plan.Changes, c => c.Action == Core.Batch.ChangeAction.RevokeCertificate);
        Assert.All(page.PlanPeople.SelectMany(p => p.Plan.Changes), c => Assert.False(c.CertificateAuthority?.Issuance?.WriteSig));
        // The walk reaches the preview's rows and the script.
        Assert.Contains(Texts(page), t => t.Path.Contains(".PlanPeople.Rows", StringComparison.Ordinal) && t.Text.Contains(".pfx", StringComparison.Ordinal));
        Assert.NotEmpty(page.PowerShellScript);
        AssertNoSig(page, existing);

        jan.IsOwnerConfirmed = true;
        await UntilAsync(() => !page.IsPlanStale && !page.IsPlanning && !page.PlanPeople.Single(p => p.DistinguishedName == h.Sample.Jan).HasErrors);
        AssertNoSig(page, existing);

        await page.RunCommand.ExecuteAsync(null);

        Assert.Equal(IssueStep.Results, page.Step);
        Assert.Equal(2, page.Results.Count);
        Assert.All(page.Results, r => Assert.Equal(IssuanceStatus.Issued, r.Status));
        Assert.All(page.Results, r => Assert.Contains(".pfx", r.FilesText, StringComparison.Ordinal));
        AssertNoSig(page, existing);

        // The only .sig in the store is the one that was there, unchanged; new .pfx files stand beside it.
        Assert.Equal([earlier], h.Files.Files.Where(f => Sig().IsMatch(f)));
        Assert.Equal(earlierContent, h.Files.Content(earlier));
        Assert.Contains(h.Files.Files, f => f == CertificatesHarness.KeyFile(KeyFileSamples.Jan, ".pfx"));
        Assert.Contains(h.Files.Files, f => f.Contains(".bak_", StringComparison.Ordinal) && f.EndsWith(".pfx", StringComparison.Ordinal));

        var path = Path.Combine(Path.GetTempPath(), $"admng-raport-{Guid.NewGuid():N}.csv");
        try
        {
            h.B2.Files.NextSavePath = path;
            await page.SaveReportCommand.ExecuteAsync(null);
            var report = await File.ReadAllTextAsync(path, Ct);
            Assert.Contains(".pfx", report, StringComparison.Ordinal);
            Assert.DoesNotMatch(Sig(), report);
        }
        finally
        {
            File.Delete(path);
        }

        // The audit and the session log name no .sig either.
        Assert.DoesNotContain(h.B2.AuditLog.Entries, e => Sig().IsMatch($"{e.Attribute} {e.OldValue} {e.NewValue} {e.Error}"));
    }

    [Theory]
    [InlineData("pl-PL")]
    [InlineData("en-US")]
    public async Task TheFolderAndTheChecks_ReadTheSigFilesThatExist_AndAskForNone(string culture)
    {
        using var h = await CreateAsync(CultureInfo.GetCultureInfo(culture));
        var existing = h.AddKeyFile(KeyFileSamples.Lucja, Lucja);
        var lone = Path.Combine(KeyFileSamples.Root, "jan.delacruz", "jde.la.cruz.pfx");
        h.Files.AddFile(lone, [1]);
        var services = h.WindowServices();
        using var folder = new CertificatesFolderPageViewModel(services);

        await folder.ActivateAsync(null);

        Assert.False(folder.OffersSig);
        var sigRow = folder.Rows.Single(r => r.Path == existing);
        Assert.Equal(KeyFolderOwnerState.Matches, sigRow.Owner);
        Assert.Equal(CertificateState.Valid, sigRow.State);
        var pfxRow = folder.Rows.Single(r => r.Path == lone);
        Assert.False(pfxRow.IsProblem);
        Assert.Equal(h.B2.Localizer[L.CertificatesInventory.KindPfxNotOpened], pfxRow.KindText);
        Assert.DoesNotContain(
            new[] { pfxRow.KindText, pfxRow.StateText, pfxRow.SigText, pfxRow.OwnerText, pfxRow.BackupsText }, t => Sig().IsMatch(t));
        // The walk sees the rows (the existing file's name is its own), so the checks below are not empty.
        Assert.Contains(Texts(folder), t => Sig().IsMatch(t.Text) && t.Path.EndsWith(".FileName", StringComparison.Ordinal));
        folder.SelectedRow = pfxRow;
        Assert.False(folder.CreateSigCommand.CanExecute(null));
        folder.OnlyProblems = true;
        Assert.DoesNotContain(folder.Rows, r => r.Path == lone);

        using var checks = new CertificatesChecksPageViewModel(services);
        await checks.ActivateAsync(null);
        await checks.CheckAllCommand.ExecuteAsync(null);

        Assert.False(checks.OffersSig);
        Assert.NotEmpty(checks.AllRows);
        Assert.DoesNotContain(checks.AllRows, r => r.Kind == PkiCheckKind.PfxWithoutSig || r.CanCreateSig);
        Assert.DoesNotContain(checks.AllRows, r => r.TargetPage == PkiPageKind.SigFromPfx);
        Assert.False(checks.CreateSigCommand.CanExecute(checks.AllRows[0]));
        AssertNoSig(checks);
    }

    [Fact]
    public async Task NoPlanWritesASig_AndTheSigPageCannotWrite_WhateverACallerAsks()
    {
        using var h = await CreateAsync();
        var request = await h.RequestAsync(h.Sample.Lucja);
        Assert.True(request.WriteSig);

        var plan = await h.Issuance.PlanAsync(request with { SigForcePasswordChange = true }, Ct);

        var issuance = plan.Objects.Single().Changes[0].CertificateAuthority!.Issuance!;
        Assert.False(issuance.WriteSig);
        Assert.False(issuance.SigForcePasswordChange);
        using var password = KeyFilePassword.Generate(KeyFilePassword.DefaultLength);
        var (certificate, key) = KeyFileSamples.IssueSigningCertificate(KeyFileSamples.Lucja, 0x6B01);
        using (key)
        {
            var path = CertificatesHarness.KeyFile(KeyFileSamples.Lucja, ".pfx");
            h.Files.AddFile(path, KeyFilePkcs12.Build(certificate, [], key, password, Pkcs12Parameters.Aes256, "EOBO - test"));
            using var content = await h.Issuance.ReadPfxAsync(path, password, Ct);
            await Assert.ThrowsAsync<InvalidOperationException>(() => h.Issuance.WriteSigFromPfxAsync(content, new SigFromPfxRequest(path, password), Ct));
        }

        Assert.DoesNotContain(h.Files.Files, f => Sig().IsMatch(f));
    }

    [Fact]
    public void OnlyTheListedTexts_NameASigFile_InEitherLanguage()
    {
        foreach (var culture in (CultureInfo[])[CultureInfo.InvariantCulture, CultureInfo.GetCultureInfo("pl")])
        {
            var named = Resources.GetResourceSet(culture, createIfNotExists: true, tryParents: false)!
                .Cast<DictionaryEntry>()
                .Where(e => Sig().IsMatch((string)e.Value!))
                .Select(e => (string)e.Key)
                .Order(StringComparer.Ordinal)
                .ToList();

            Assert.Equal(SigTexts.Order(StringComparer.Ordinal), named);
        }
    }

    [Fact]
    public async Task AfterAReissueOverTheScriptsFiles_TheOldSigIsAnOlderCopy_AndNoFolderCheckAsksForAnotherOne()
    {
        using var h = await CreateAsync(English);
        await h.B2.Settings.UpdateAsync(s => s.Pki.CertificateExpiryWarningDays = 3650, Ct);
        var sig = h.AddKeyFile(KeyFileSamples.Lucja, Lucja, written: h.Files.Time.GetUtcNow().AddDays(-30));
        var pfx = Path.ChangeExtension(sig, ".pfx");
        var before = await FolderChecksAsync(h);
        Assert.Contains(before, c => c.Kind == PkiCheckKind.ExpiringInFolder && c.CanReissue);

        using (var page = new CertificatesIssuePageViewModel(h.WindowServices()))
        {
            await page.ActivateAsync(new PkiPageRequest(PkiPageKind.Issue) { People = [h.Sample.Lucja] });
            await page.NextCommand.ExecuteAsync(null);
            page.SelectedTemplate = page.Templates.Single(t => t.Cn == KeyFileTemplates.Signing);
            await page.NextCommand.ExecuteAsync(null);
            page.SelectedAgent ??= page.Agents.First(a => a.IsUsable);
            await page.NextCommand.ExecuteAsync(null);
            await page.NextCommand.ExecuteAsync(null);
            await page.RunCommand.ExecuteAsync(null);
            Assert.Equal(IssuanceStatus.Issued, Assert.Single(page.Results).Status);
        }

        // The .sig is the earlier certificate's, no longer the .pfx's: it is an older copy, and the .pfx has a row of its own.
        using var folder = new CertificatesFolderPageViewModel(h.WindowServices());
        await folder.ActivateAsync(null);
        var old = folder.Rows.Single(r => r.Path == sig);
        Assert.Equal((KeyFileRowKind.OlderCopy, (string?)null, pfx), (old.Row.Kind, old.Row.PfxPath, old.Row.NewerPfxPath));
        Assert.False(old.IsProblem);
        var current = folder.Rows.Single(r => r.Path == pfx);
        Assert.Equal((KeyFileRowKind.PfxWithoutSig, h.B2.Localizer[L.CertificatesInventory.KindPfxNotOpened]), (current.Row.Kind, current.KindText));
        Assert.Null(current.Row.Certificate);

        Assert.DoesNotContain(await FolderChecksAsync(h), c => c.Kind == PkiCheckKind.ExpiringInFolder);
    }

    /// <summary>The rows of <i>Kontrole</i> after the folder was read, as the pages do it.</summary>
    private static async Task<IReadOnlyList<PkiCheckRowViewModel>> FolderChecksAsync(CertificatesHarness h)
    {
        var services = h.WindowServices();
        using var folder = new CertificatesFolderPageViewModel(services);
        await folder.ActivateAsync(null);
        using var checks = new CertificatesChecksPageViewModel(services);
        await checks.ActivateAsync(null);
        await checks.CheckAllCommand.ExecuteAsync(null);
        return [.. checks.AllRows];
    }

    private static async Task UntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 500 && !condition(); i++)
        {
            await Task.Delay(10, Ct);
        }

        Assert.True(condition());
    }

    /// <summary>
    /// No string of <paramref name="root"/> or of the view models, rows and status lines it holds names a .sig file – apart from
    /// <paramref name="existing"/>, the name of a file that is in the folder.
    /// </summary>
    private static void AssertNoSig(object root, string? existing = null) =>
        Assert.DoesNotContain(Texts(root), t => Sig().IsMatch(existing is null ? t.Text : t.Text.Replace(existing, string.Empty, StringComparison.Ordinal)));

    private static IEnumerable<(string Path, string Text)> Texts(object root)
    {
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var queue = new Queue<(object Value, string Path)>();
        queue.Enqueue((root, root.GetType().Name));
        while (queue.Count > 0)
        {
            var (current, path) = queue.Dequeue();
            if (!seen.Add(current))
            {
                continue;
            }

            foreach (var property in current.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (property.GetMethod is null || property.GetIndexParameters().Length > 0)
                {
                    continue;
                }

                var value = property.GetValue(current);
                if (value is string text)
                {
                    yield return ($"{path}.{property.Name}", text);
                }
                else if (value is IEnumerable items)
                {
                    foreach (var item in items)
                    {
                        if (item is string line)
                        {
                            yield return ($"{path}.{property.Name}", line);
                        }
                        else if (item is not null && Walks(item.GetType()))
                        {
                            queue.Enqueue((item, $"{path}.{property.Name}"));
                        }
                    }
                }
                else if (value is not null && Walks(value.GetType()))
                {
                    queue.Enqueue((value, $"{path}.{property.Name}"));
                }
            }
        }
    }

    /// <summary>The view models, rows, options and statuses of the program (never its services or the directory's objects).</summary>
    private static bool Walks(Type type) =>
        type.Assembly == typeof(CertificatesIssuePageViewModel).Assembly
        && (type.Name.EndsWith("ViewModel", StringComparison.Ordinal) || type.Name.EndsWith("Row", StringComparison.Ordinal)
            || type.Name.EndsWith("Item", StringComparison.Ordinal) || type.Name.EndsWith("Total", StringComparison.Ordinal)
            || type.Name.StartsWith("Option`", StringComparison.Ordinal) || type.Name.StartsWith("PageStatus", StringComparison.Ordinal));
}
