using System.Globalization;
using System.IO;
using System.Reflection;
using System.Resources;
using System.Text.RegularExpressions;
using AdMng.App.Services;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Pki.Certificates;

namespace AdMng.App.UiTests;

/// <summary>
/// Checks of the XAML sources that WPF only reports at runtime (as "[key]" texts, silently missing commands or a
/// resource that cannot be found): every <c>{l:Tr Key}</c> / <c>TrBinding Key</c> exists in both languages, every
/// <c>b:CommandMenu.Id</c> names a shell command descriptor, every <c>Ad.*</c> resource key that is used is defined, and
/// the Fluent brush keys in use are a closed, documented set read with <c>DynamicResource</c> (track V, stage V1). And
/// the one source of motion (design note 5.3, rule 6): no XAML file writes a storyboard, an animation or a visual
/// state, and durations and easings are entries of Themes/Motion.xaml only. And the one place of feedback (stage V2,
/// design note 6.1 and goal G2): a page that was converted says its status through one status line named PageStatus,
/// and no XAML file says a status in a progress bar (V2b-5a). What is about the running application rather than the
/// markup - the controls take their styles, the banner styles of before are gone - is <c>ControlStyleUiTests</c>.
/// </summary>
public sealed partial class XamlSourceTests
{
    private static readonly ResourceManager Resources = new(ResxLocalizer.ResourceBaseName, typeof(ResxLocalizer).Assembly);

    /// <summary>
    /// The brushes of the Fluent theme the application uses, sorted (the design note docs/dev/v-interface-renewal.md 4.1
    /// groups them: surfaces and strokes, text, accent, status). The views name the Fluent keys themselves - there are no
    /// colour aliases, because a brush must follow a live switch of light, dark and High Contrast. A new key is a
    /// deliberate edit of this list: first check that the three theme dictionaries (light, dark, High Contrast) have it.
    /// </summary>
    private static readonly string[] FluentBrushKeys =
    [
        "AccentFillColorDefaultBrush",
        "AccentTextFillColorPrimaryBrush",
        "CardBackgroundFillColorDefaultBrush",
        "CardStrokeColorDefaultBrush",
        "ControlFillColorSecondaryBrush",
        "ControlStrokeColorDefaultBrush",
        "ControlStrongFillColorDisabledBrush",
        "DividerStrokeColorDefaultBrush",
        "FocusStrokeColorOuterBrush",
        "LayerFillColorDefaultBrush",
        "SmokeFillColorDefaultBrush",
        "SolidBackgroundFillColorQuarternaryBrush",
        "SolidBackgroundFillColorSecondaryBrush",
        "SubtleFillColorSecondaryBrush",
        "SubtleFillColorTertiaryBrush",
        "SurfaceStrokeColorFlyoutBrush",
        "SystemFillColorAttentionBackgroundBrush",
        "SystemFillColorAttentionBrush",
        "SystemFillColorCautionBackgroundBrush",
        "SystemFillColorCautionBrush",
        "SystemFillColorCriticalBackgroundBrush",
        "SystemFillColorCriticalBrush",
        "SystemFillColorSuccessBackgroundBrush",
        "SystemFillColorSuccessBrush",
        "TextFillColorDisabledBrush",
        "TextFillColorPrimaryBrush",
        "TextFillColorSecondaryBrush",
        "TextFillColorTertiaryBrush",
        "TextOnAccentFillColorPrimaryBrush",
    ];

    /// <summary>
    /// The views that say their status through the status line (track V, stage V2; design note 6.1), sorted. The list
    /// grows with every page that is converted (the sweep of stage V2b and later); a view that gets a status line
    /// must be put on it, so the rule of <see cref="APageWithAStatusLine_SaysItsStatusThere_AndNowhereElse"/> holds for it.
    /// </summary>
    private static readonly string[] PagesWithAStatusLine =
    [
        "Cards/CardOwnerWindow.xaml",
        "Computers/ComputerReviewWindow.xaml",
        "Computers/RemoteComputerWindow.xaml",
        "Correspondence/CorrespondenceWindow.xaml",
        "Delegation/DelegateControlWindow.xaml",
        "Delegation/DelegationReviewWindow.xaml",
        "Dhcp/DhcpLeasesView.xaml",
        "Dhcp/DhcpServerView.xaml",
        "Dhcp/DhcpServersView.xaml",
        "DnsZones/DnsRecordsView.xaml",
        "DnsZones/DnsReviewView.xaml",
        "DnsZones/DnsZonesView.xaml",
        "EventLogs/ComputerLogonsView.xaml",
        "EventLogs/DcHistoryView.xaml",
        "EventLogs/EventLogReaderView.xaml",
        "EventLogs/FailedLogonsView.xaml",
        "EventLogs/HardeningView.xaml",
        "EventLogs/LockoutView.xaml",
        "GroupPolicy/AdministrativeTemplatesEditorView.xaml",
        "GroupPolicy/CentralStoreUpdateWindow.xaml",
        "GroupPolicy/GpoBackupWindow.xaml",
        "GroupPolicy/GpoCleanupView.xaml",
        "GroupPolicy/GpoComparisonWindow.xaml",
        "GroupPolicy/GpoPickerWindow.xaml",
        "GroupPolicy/GpoSettingsSearchView.xaml",
        "GroupPolicy/GroupPolicyDiagnosticsView.xaml",
        "GroupPolicy/GroupPolicyModelingView.xaml",
        "GroupPolicy/GroupPolicyObjectView.xaml",
        "GroupPolicy/GroupPolicyObjectsView.xaml",
        "GroupPolicy/GroupPolicyScopeView.xaml",
        "GroupPolicy/SecuritySettingsEditorView.xaml",
        "GroupPolicy/WmiFiltersView.xaml",
        "Helpdesk/BitLockerSearchWindow.xaml",
        "Helpdesk/PasswordPoliciesWindow.xaml",
        "Permissions/PermissionOptionsWindow.xaml",
        "Pki/PkiOverviewView.xaml",
        "Pki/PkiReadinessView.xaml",
        "Pki/PkiSecurityReviewView.xaml",
        "Pki/PkiTemplatesView.xaml",
        "PowerShell/PowerShellGridWindow.xaml",
        "PowerShell/PowerShellWindow.xaml",
        "Readiness/ReadinessView.xaml",
        "Reports/ContainerCountsWindow.xaml",
        "Reports/LargeGroupsWindow.xaml",
        "Reports/MembershipReportWindow.xaml",
        "Views/AccountReviewWindow.xaml",
        "Views/BasketWindow.xaml",
        "Views/BatchEditorWindow.xaml",
        "Views/ChangeDomainControllerWindow.xaml",
        "Views/ChangePlanPreviewWindow.xaml",
        "Views/CompareObjectsWindow.xaml",
        "Views/CompareOusWindow.xaml",
        "Views/ConnectWindow.xaml",
        "Views/ContainerPickerWindow.xaml",
        "Views/CopyMembershipsWindow.xaml",
        "Views/CopyUserWindow.xaml",
        "Views/ExtractValuesWindow.xaml",
        "Views/FilterEditorWindow.xaml",
        "Views/FindWindow.xaml",
        "Views/GroupSyncWindow.xaml",
        "Views/InactiveAccountsWindow.xaml",
        "Views/MailAddressesWindow.xaml",
        "Views/NewObjectWindow.xaml",
        "Views/ObjectListView.xaml",
        "Views/ObjectPickerWindow.xaml",
        "Views/PasteListWindow.xaml",
        "Views/Pki/CertificatesCaDatabaseView.xaml",
        "Views/Pki/CertificatesChecksView.xaml",
        "Views/Pki/CertificatesDirectoryView.xaml",
        "Views/Pki/CertificatesFolderView.xaml",
        "Views/Pki/CertificatesIssueView.xaml",
        "Views/Pki/CertificatesRequestView.xaml",
        "Views/Pki/CertificatesStartView.xaml",
        "Views/Pki/PkiRepairWindow.xaml",
        "Views/PropertiesWindow.xaml",
        "Views/QuarantineDeleteWindow.xaml",
        "Views/RecycleBinWindow.xaml",
        "Views/ResetPasswordWindow.xaml",
        "Views/SavedViewEditorWindow.xaml",
        "Views/SessionLogWindow.xaml",
        "Views/SettingsWindow.xaml",
        "Views/SheetEditorWindow.xaml",
        "Views/SurnameChangeWindow.xaml",
        "Views/UpnSuffixWindow.xaml",
        "Views/UserMessagesWindow.xaml",
        "Views/Watchdog/WatchdogView.xaml",
    ];

    /// <summary>
    /// The views that were converted in stage V2b and have no status line (design note "V2b-2 as built", Dialogs 11),
    /// sorted: a dialog that starts no operation - it collects input and hands it to its opener - has no status to say;
    /// what it says is true of its fields for as long as they are shown, and stands next to them as a note (V2b-3: the
    /// WMI filter editor, the copy and merge window, the name of a GPO - what they ask for is planned and previewed by
    /// their opener, which says how that went in the line of its document). The same holds for a control that a converted
    /// window hosts (the rendered preview of a message): its sentence is a note, and what the window does is said by the
    /// line of the window. (V2b-4: the six views of the bulk creation wizard - the wizard is hosted in the first step of the
    /// batch editor and says its status in that window's one line. The dialog that asks for the restart of a computer hands its
    /// request to the remote actions window, which says what became of it. The pages of the Watchdog tab and its trust window:
    /// the tab has one line, and the pages it hosts say their reads, saves and tests there. The two small windows of the
    /// correspondence window: a read-only report and a prompt for text - they start no operation. The body of the change plan
    /// preview, hosted by the preview window and by "Copy user": the line of the window says how the plan is executed. The card step and its settings
    /// pane of docs/dev/phase3-card-assignment.md, unit 4: the walk is hosted in the first step of the batch editor and says its
    /// summary and its reads in that window's one line; what stays in the step are notes. The body of the pasted list, hosted
    /// by "Paste a list" and "Synchronise group members": the line of the window says what the list does. The Security tab of
    /// the property sheets: the sheet's line says its read, its count and Stop, as for the other tabs. The DNS record
    /// editor hands its request to the records tab, which plans, previews and says how it went.)
    /// <see cref="AConvertedViewWithoutAStatusLine_HasNoStatusLine"/> keeps a status line out of it, and
    /// <see cref="NoXamlFile_HasAProgressBarThatSaysStatus"/> the progress bars - as it does for every view.
    /// </summary>
    private static readonly string[] ConvertedViewsWithoutAStatusLine =
    [
        "BulkCreate/BulkCheckView.xaml",
        "BulkCreate/BulkColumnsView.xaml",
        "BulkCreate/BulkCreateView.xaml",
        "BulkCreate/BulkResultsView.xaml",
        "BulkCreate/BulkRulesView.xaml",
        "BulkCreate/BulkSourceView.xaml",
        "Cards/CardSettingsView.xaml",
        "Cards/CardWalkView.xaml",
        "Computers/RestartComputerWindow.xaml",
        "Controls/HtmlPreviewView.xaml",
        "Correspondence/ReportWindow.xaml",
        "Correspondence/TextPromptWindow.xaml",
        "DnsZones/DnsRecordEditorWindow.xaml",
        "GroupPolicy/GpoCopySettingsWindow.xaml",
        "GroupPolicy/GroupPolicyHealthPanel.xaml",
        "GroupPolicy/GroupPolicyNotes.xaml",
        "GroupPolicy/NewGpoWindow.xaml",
        "GroupPolicy/WmiFilterEditorWindow.xaml",
        "PowerShell/PowerShellEditor.xaml",
        "SecurityView/SecurityPageView.xaml",
        "Views/ChangePlanPreviewBody.xaml",
        "Views/LogonHoursWindow.xaml",
        "Views/PasteListBody.xaml",
        "Views/Watchdog/WatchdogCertificateTrustWindow.xaml",
        "Views/Watchdog/WatchdogChannelEditorView.xaml",
        "Views/Watchdog/WatchdogChannelsView.xaml",
        "Views/Watchdog/WatchdogConfigBar.xaml",
        "Views/Watchdog/WatchdogDeliveryTestView.xaml",
        "Views/Watchdog/WatchdogDigestView.xaml",
        "Views/Watchdog/WatchdogEventDetailsView.xaml",
        "Views/Watchdog/WatchdogEventsView.xaml",
        "Views/Watchdog/WatchdogRuleEditorView.xaml",
        "Views/Watchdog/WatchdogRulesView.xaml",
        "Views/Watchdog/WatchdogSecretFieldView.xaml",
        "Views/Watchdog/WatchdogSourcesView.xaml",
        "Views/Watchdog/WatchdogStatusView.xaml",
    ];

    /// <summary>
    /// The only progress bars of the application, as "file: number of bars", sorted: a bar that says how far one item of a
    /// list is, in its row (design note 6.7). The bar of one activity in the list of background operations of the main
    /// window (<c>MainWindowFeedbackUiTests</c> looks at it in the running window). Anything that says what a page is doing
    /// is its status line, and a place that only shows "busy" is a <c>ProgressRing</c>.
    /// </summary>
    private static readonly string[] ProgressBarsOfARow =
    [
        "Views/MainWindow.xaml: 1",
    ];

    [Fact]
    public void EveryLocalizationKeyUsedInXaml_ExistsInEnglishAndPolish()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Runs with the Windows test suite.");
        var english = Keys(CultureInfo.InvariantCulture);
        var polish = Keys(CultureInfo.GetCultureInfo("pl"));
        var used = XamlFiles()
            .SelectMany(file => TrKey().Matches(File.ReadAllText(file)).Select(m => (File: Path.GetFileName(file), Key: m.Groups["key"].Value)))
            .ToList();

        Assert.True(used.Count > 100);
        Assert.Equal([], used.Where(u => !english.Contains(u.Key) || !polish.Contains(u.Key)).Select(u => $"{u.File}: {u.Key}"));
    }

    [Fact]
    public void EveryCommandIdUsedInXaml_IsAShellCommand()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Runs with the Windows test suite.");
        // The palette and the descriptor lists of the feature partials (ShellViewModel.GroupPolicy.cs, ...) it spreads in.
        // An id is written as a literal, or as a constant of PkiPageIds (the Certificates window and its navigator share them).
        var pageIds = typeof(PkiPageIds).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral)
            .ToDictionary(f => f.Name, f => (string)f.GetRawConstantValue()!, StringComparer.Ordinal);
        var ids = System.IO.Directory.EnumerateFiles(Path.Combine(SourceDirectory(), "..", "AdMng.Presentation", "Shell"), "ShellViewModel*.cs")
            .Select(File.ReadAllText)
            .SelectMany(text => DescriptorId().Matches(text).Select(m => m.Groups["id"].Value)
                .Concat(PageIdDescriptor().Matches(text).Select(m => pageIds[m.Groups["name"].Value])))
            .ToHashSet(StringComparer.Ordinal);
        var used = XamlFiles()
            .SelectMany(file => CommandId().Matches(File.ReadAllText(file)).Select(m => (File: Path.GetFileName(file), Id: m.Groups["id"].Value)))
            .ToList();

        Assert.NotEmpty(used);
        Assert.Equal([], used.Where(u => !ids.Contains(u.Id)).Select(u => $"{u.File}: {u.Id}"));
    }

    [Fact]
    public void EveryAdResourceKeyUsedInXaml_IsDefined()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Runs with the Windows test suite.");
        var files = XamlFiles().Select(file => (Path: file, Text: File.ReadAllText(file))).ToList();

        // Application-wide keys: the dictionaries of Themes/ and App.xaml, and the resource the code sets (Ad.IconStyle).
        var shared = files.Where(f => IsApplicationDictionary(f.Path))
            .SelectMany(f => DefinedKeys(f.Text))
            .ToHashSet(StringComparer.Ordinal);
        Assert.Contains("Ad.Card", shared);
        Assert.Contains("Ad.Radius.Card", shared);
        shared.Add(IconStyleService.ResourceKey);

        var used = 0;
        var missing = new List<string>();
        foreach (var (path, text) in files)
        {
            // A view may also define a key for itself (window or control resources).
            var local = DefinedKeys(text).ToHashSet(StringComparer.Ordinal);
            foreach (var key in ResourceReference().Matches(text).Select(m => m.Groups["key"].Value).Where(k => k.StartsWith("Ad.", StringComparison.Ordinal)))
            {
                used++;
                if (!shared.Contains(key) && !local.Contains(key))
                {
                    missing.Add($"{Path.GetFileName(path)}: {key}");
                }
            }
        }

        Assert.True(used > 1000, $"only {used} references found");
        Assert.Equal([], missing.Distinct(StringComparer.Ordinal));
    }

    [Fact]
    public void AStaticResource_NamesAKeyDefinedAboveIt_WhenItsOwnFileDefinesTheKey()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Runs with the Windows test suite.");

        // WPF reads a dictionary from the top: a {StaticResource} that names a key defined further down the same file is
        // not found, and the template that holds it throws when it is first applied ("Cannot find resource named ...").
        // The settings renewal did this once (Ad.HorizontalDivider in Ad.SettingsNavItem) and every settings test failed.
        var checkedReferences = 0;
        var forward = new List<string>();
        foreach (var file in XamlFiles())
        {
            // Comments become blanks of the same length, so the offsets of the markup stay as they were.
            var text = XmlComment().Replace(File.ReadAllText(file), m => new string(' ', m.Length));
            var defined = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (Match definition in ResourceKeyDefinition().Matches(text))
            {
                defined.TryAdd(definition.Groups["key"].Value, definition.Index);
            }

            foreach (Match reference in ResourceReference().Matches(text))
            {
                var key = reference.Groups["key"].Value;
                if (reference.Groups["kind"].Value != "StaticResource" || !defined.TryGetValue(key, out var definedAt))
                {
                    continue;
                }

                checkedReferences++;
                if (definedAt > reference.Index)
                {
                    forward.Add($"{Path.GetFileName(file)}: {key}");
                }
            }
        }

        Assert.True(checkedReferences > 100, $"only {checkedReferences} references found");
        Assert.Equal([], forward.Distinct(StringComparer.Ordinal));
    }

    [Fact]
    public void FluentBrushKeysInUse_AreTheDocumentedSet()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Runs with the Windows test suite.");
        var references = XamlFiles()
            .SelectMany(file => ResourceReference().Matches(File.ReadAllText(file))
                .Select(m => (File: Path.GetFileName(file), Kind: m.Groups["kind"].Value, Key: m.Groups["key"].Value)))
            .Where(r => r.Key.EndsWith("Brush", StringComparison.Ordinal)
                && !r.Key.StartsWith("Ad.", StringComparison.Ordinal)
                && !r.Key.StartsWith("Wd.", StringComparison.Ordinal))
            .ToList();

        Assert.True(references.Count > 100, $"only {references.Count} references found");
        Assert.Equal(FluentBrushKeys.Order(StringComparer.Ordinal).ToArray(), FluentBrushKeys);
        Assert.Equal(FluentBrushKeys, references.Select(r => r.Key).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray());

        // A theme brush is always a dynamic reference: a static one keeps the brush of the theme it was first read in.
        Assert.Equal([], references.Where(r => r.Kind != "DynamicResource").Select(r => $"{r.File}: {r.Key}").Distinct(StringComparer.Ordinal));
    }

    [Fact]
    public void NoXamlFile_AliasesAResourceWithAnElement()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Runs with the Windows test suite.");

        // <StaticResource x:Key="A" ResourceKey="B" /> as a dictionary entry: the markup compiler of the SDK writes a wrong
        // key table for it (the entry loses its key or takes the place of the dictionary), and an alias of a brush would
        // not follow a theme switch. Resources are referenced with the attribute form {StaticResource B} only.
        var aliases = XamlFiles()
            .Where(file => ResourceElement().IsMatch(File.ReadAllText(file)))
            .Select(file => Path.GetFileName(file));

        Assert.Equal([], aliases);
    }

    [Fact]
    public void NoViewWritesAMotion()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Runs with the Windows test suite.");

        // Rule 6 of docs/dev/v-interface-renewal.md 5.3: outside Themes/ no XAML file has a storyboard, an animation
        // element, a visual state, a duration, a key spline or an easing. A view asks for motion with the attached
        // properties of Behaviors/Motion.cs, which read the tokens of Themes/Motion.xaml behind the one switch.
        var views = XamlFiles().Where(file => !IsThemeDictionary(file)).ToList();
        Assert.True(views.Count > 50, $"only {views.Count} XAML files outside Themes/ found");

        var written = views.SelectMany(file => TimelineMarkup().Matches(WithoutComments(File.ReadAllText(file)))
            .Concat(TimingMarkup().Matches(WithoutComments(File.ReadAllText(file))))
            .Select(m => $"{Path.GetFileName(file)}: {m.Value.Trim()}"));

        Assert.Equal([], written.Distinct(StringComparer.Ordinal));
    }

    [Fact]
    public void MotionDictionary_IsTheOnlyPlaceOfDurationsAndEasings()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Runs with the Windows test suite.");
        var themes = XamlFiles().Where(IsThemeDictionary)
            .Select(file => (Name: Path.GetFileName(file), Text: WithoutComments(File.ReadAllText(file))))
            .ToList();
        Assert.Contains(themes, theme => theme.Name == "Tokens.xaml");
        Assert.Contains(themes, theme => theme.Name == "Controls.xaml");

        // Durations and easings are entries of Themes/Motion.xaml and of no other dictionary.
        Assert.Equal(["Motion.xaml"], themes.Where(theme => TimingMarkup().IsMatch(theme.Text)).Select(theme => theme.Name));

        // No storyboard, animation element or visual state of ours in any XAML file, the dictionaries included: every
        // motion is started from code (Behaviors/Motion.cs), where "off" sets the final values directly.
        Assert.Equal([], XamlFiles().Where(file => TimelineMarkup().IsMatch(WithoutComments(File.ReadAllText(file)))).Select(Path.GetFileName));

        // What the dictionary holds are the motion tokens: every key is "Motion.<name>".
        var keys = DefinedKeys(themes.Single(theme => theme.Name == "Motion.xaml").Text).ToList();
        Assert.True(keys.Count >= 18, $"only {keys.Count} motion tokens found");
        Assert.All(keys, key => Assert.StartsWith("Motion.", key, StringComparison.Ordinal));
    }

    [Fact]
    public void APageWithAStatusLine_SaysItsStatusThere_AndNowhereElse()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Runs with the Windows test suite.");
        var views = XamlFiles().Where(file => !IsApplicationDictionary(file)).ToDictionary(
            file => Path.GetRelativePath(SourceDirectory(), file).Replace('\\', '/'),
            file => WithoutComments(File.ReadAllText(file)),
            StringComparer.Ordinal);
        Assert.True(views.Count > 50, $"only {views.Count} views found");
        Assert.Equal(PagesWithAStatusLine.Order(StringComparer.Ordinal).ToArray(), PagesWithAStatusLine);

        foreach (var page in PagesWithAStatusLine)
        {
            Assert.True(views.TryGetValue(page, out var xaml), $"{page} is not a view of the application");

            // Exactly one status line, with the fixed name of design note 6.1, over the status holder of the page. (That
            // the page says what happened in no other place - no banner, no progress bar - is the rule of
            // NoXamlFile_HasAProgressBarThatSaysStatus and of EveryAdResourceKeyUsedInXaml_IsDefined - the banner styles of before
            // are no resources any more, ControlStyleUiTests - which hold for every view.)
            AssertOneStatusLine(page, xaml!);
        }

        // The other way round: a view with a status line is on the list, and nothing else takes the name PageStatus.
        Assert.Equal(
            PagesWithAStatusLine.Order(StringComparer.Ordinal).ToArray(),
            views.Where(view => StatusLineElement().IsMatch(view.Value)).Select(view => view.Key).Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(
            [],
            views.SelectMany(view => PageStatusName().Matches(view.Value)
                    .Where(match => match.Groups["tag"].Value != "StatusLine")
                    .Select(match => $"{view.Key}: {match.Groups["tag"].Value}")));
    }

    [Fact]
    public void AConvertedViewWithoutAStatusLine_HasNoStatusLine()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Runs with the Windows test suite.");
        var views = XamlFiles().Where(file => !IsApplicationDictionary(file)).ToDictionary(
            file => Path.GetRelativePath(SourceDirectory(), file).Replace('\\', '/'),
            file => WithoutComments(File.ReadAllText(file)),
            StringComparer.Ordinal);
        Assert.True(views.Count > 50, $"only {views.Count} views found");
        Assert.NotEmpty(ConvertedViewsWithoutAStatusLine);
        Assert.Equal(ConvertedViewsWithoutAStatusLine.Order(StringComparer.Ordinal).ToArray(), ConvertedViewsWithoutAStatusLine);

        // A view is on one of the two lists, never on both.
        Assert.Equal([], ConvertedViewsWithoutAStatusLine.Intersect(PagesWithAStatusLine, StringComparer.Ordinal));

        foreach (var view in ConvertedViewsWithoutAStatusLine)
        {
            Assert.True(views.TryGetValue(view, out var xaml), $"{view} is not a view of the application");

            // No status line (a view that gets one moves to PagesWithAStatusLine): what the view says, it says in notes.
            Assert.False(StatusLineElement().IsMatch(xaml!), $"{view} has a status line: it belongs on PagesWithAStatusLine");
        }
    }

    /// <summary>
    /// A status does not come as a progress bar: a page says what it is doing in its status line (the ring and the part
    /// done are the line's) and its "busy" as a <c>ProgressRing</c>. The only <c>ProgressBar</c> of the application is the
    /// bar of one activity in the list of background operations of the main window - how far one item of a list is stays
    /// in its row (design note 6.7); its own rule is <c>MainWindowFeedbackUiTests</c>. A new row with a bar is a
    /// deliberate edit of <see cref="ProgressBarsOfARow"/>. (The banners of before stage V2 are gone since V2b-5a: their
    /// styles are no resources of the application - <c>ControlStyleUiTests</c> asserts it at run time - so a view that names
    /// one fails <see cref="EveryAdResourceKeyUsedInXaml_IsDefined"/>, and when it is loaded as a missing StaticResource.)
    /// </summary>
    [Fact]
    public void NoXamlFile_HasAProgressBarThatSaysStatus()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Runs with the Windows test suite.");
        var files = XamlFiles()
            .Select(file => (Name: Path.GetRelativePath(SourceDirectory(), file).Replace('\\', '/'), Text: File.ReadAllText(file)))
            .ToList();
        Assert.True(files.Count > 50, $"only {files.Count} XAML files found");
        Assert.Contains(files, file => file.Name == "Themes/Controls.xaml");

        // A progress bar in an element (a comment may name one): only the rows that are listed, as many as listed.
        var bars = files
            .Select(file => (file.Name, Count: ProgressBarElement().Matches(WithoutComments(file.Text)).Count))
            .Where(file => file.Count > 0)
            .Select(file => $"{file.Name}: {file.Count}")
            .Order(StringComparer.Ordinal);
        Assert.Equal(ProgressBarsOfARow, bars);
    }

    /// <summary>
    /// The three controls of stage V2b-5b - the status pill, the empty state and the placeholder rows - are styled in
    /// Themes/Controls.xaml under the key each of them takes by itself, with the colours of the theme and no colour of their
    /// own: no hex colour, no solid brush, no animation (the other source rules - the closed set of Fluent brush keys as dynamic
    /// resources, no storyboard, no duration outside Themes/Motion.xaml - hold for these styles as for every other).
    /// </summary>
    [Fact]
    public void TheStatusPill_TheEmptyState_AndTheSkeleton_AreStyledInControlsXaml_WithNoColourOfTheirOwn()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Runs with the Windows test suite.");
        var controls = WithoutComments(File.ReadAllText(Path.Combine(SourceDirectory(), "Themes", "Controls.xaml")));
        (Type Control, string Key)[] styled =
        [
            (typeof(AdMng.App.Controls.StatusPill), AdMng.App.Controls.StatusPill.StyleKey),
            (typeof(AdMng.App.Controls.EmptyState), AdMng.App.Controls.EmptyState.StyleKey),
            (typeof(AdMng.App.Controls.Skeleton), AdMng.App.Controls.Skeleton.StyleKey),
        ];

        foreach (var (control, key) in styled)
        {
            Assert.Equal($"Ad.{control.Name}", key);
            var match = StyleOf(key).Match(controls);
            Assert.True(match.Success, $"{key} is not defined in Themes/Controls.xaml");
            var style = match.Value;
            Assert.Contains($"TargetType=\"{{x:Type c:{control.Name}}}\"", style, StringComparison.Ordinal);
            Assert.False(HexColour().IsMatch(style), $"{key} writes a colour of its own");
            Assert.DoesNotContain("SolidColorBrush", style, StringComparison.Ordinal);
            Assert.False(StaticBrush().IsMatch(style), $"{key} reads a brush of the theme with StaticResource");
        }
    }

    /// <summary>
    /// Every status pill in the markup names its kind and its word - the picture and the word are what tell the state, so a pill
    /// without one of them would tell it by colour alone - every empty state its sentence (an action has a label and a command
    /// together), and every skeleton the state that makes it active.
    /// </summary>
    [Fact]
    public void EveryStatusPill_EveryEmptyState_AndEverySkeleton_InTheViews_IsBoundToWhatItShows()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Runs with the Windows test suite.");
        var views = XamlFiles().Where(file => !IsThemeDictionary(file))
            .Select(file => (Name: Path.GetRelativePath(SourceDirectory(), file).Replace('\\', '/'), Text: WithoutComments(File.ReadAllText(file))))
            .ToList();
        var problems = new List<string>();
        var counts = new[] { 0, 0, 0 };
        foreach (var (name, text) in views)
        {
            foreach (var pill in StatusPillElement().Matches(text).Select(m => m.Value))
            {
                counts[0]++;
                if (!pill.Contains(" Kind=\"", StringComparison.Ordinal) || !pill.Contains(" Text=\"", StringComparison.Ordinal))
                {
                    problems.Add($"{name}: a status pill without its kind or its word");
                }
            }

            foreach (var state in EmptyStateElement().Matches(text).Select(m => m.Value))
            {
                counts[1]++;
                var hasText = state.Contains(" ActionText=\"", StringComparison.Ordinal);
                var hasCommand = state.Contains(" ActionCommand=\"", StringComparison.Ordinal);
                if (!state.Contains(" Message=\"", StringComparison.Ordinal) || hasText != hasCommand)
                {
                    problems.Add($"{name}: an empty state without its sentence, or an action without its label or its command");
                }
            }

            foreach (var skeleton in SkeletonElement().Matches(text).Select(m => m.Value))
            {
                counts[2]++;
                if (!skeleton.Contains(" IsActive=\"", StringComparison.Ordinal))
                {
                    problems.Add($"{name}: a skeleton that is never active");
                }
            }
        }

        // The first uses of the three controls are in the views (a control nobody uses would not be built).
        Assert.True(counts[0] > 0, "no view has a status pill");
        Assert.True(counts[1] > 0, "no view has an empty state");
        Assert.True(counts[2] > 0, "no view has a skeleton");
        Assert.Equal([], problems);
    }

    /// <summary>
    /// The card step (docs/dev/phase3-card-assignment.md D3, D4, D15): the batch editor keeps its one status line and the step adds
    /// none; the scan box takes no input method and has no undo of its own, and Ctrl+Z on it is <em>Undo last scan</em>; the
    /// notes are live regions (the ready note and the attribute's attention note polite); no button of the step is a default button, every key binding with a
    /// letter has Ctrl or Alt (a reader in keyboard mode sends no modifiers), and no text of the step has an underscore, so no
    /// button gets a plain-letter access key.
    /// </summary>
    [Fact]
    public void TheCardStep_AddsNoStatusLine_ItsScanBoxTakesNoImeAndNoUndo_ItsNotesAreLiveRegions_AndNoKeyOfAScanPressesAButton()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Runs with the Windows test suite.");
        var step = WithoutComments(File.ReadAllText(Path.Combine(SourceDirectory(), "Cards", "CardWalkView.xaml")));
        var pane = WithoutComments(File.ReadAllText(Path.Combine(SourceDirectory(), "Cards", "CardSettingsView.xaml")));
        var editor = WithoutComments(File.ReadAllText(Path.Combine(SourceDirectory(), "Views", "BatchEditorWindow.xaml")));

        Assert.Contains("<cards:CardWalkView />", editor, StringComparison.Ordinal);
        AssertOneStatusLine("Views/BatchEditorWindow.xaml", editor);

        // The keyboard of the card window (D4) is the window's, not the step's; the note of a card read on a later step is an
        // assertive live region of the window (unit 4b).
        Assert.Contains("b:CardScanInput.Target=\"{Binding Cards, Mode=OneWay}\"", editor, StringComparison.Ordinal);
        Assert.DoesNotContain("CardScanInput", step, StringComparison.Ordinal);
        Assert.Matches(@"x:Name=""CardsStepNoteText""\s+AutomationProperties.LiveSetting=""Assertive""", editor);
        Assert.DoesNotMatch(StatusLineElement(), step);
        Assert.DoesNotMatch(StatusLineElement(), pane);

        var scanBox = Regex.Match(step, @"<TextBox x:Name=""ScanBox""[^>]*>.*?</TextBox>", RegexOptions.Singleline).Value;
        Assert.Contains("InputMethod.IsInputMethodEnabled=\"False\"", scanBox, StringComparison.Ordinal);
        Assert.Contains("IsUndoEnabled=\"False\"", scanBox, StringComparison.Ordinal);
        Assert.Matches(@"<KeyBinding Key=""Z""\s+Command=""\{Binding UndoLastScanCommand\}""\s+Modifiers=""Control"" />", scanBox);

        Assert.Matches(@"x:Name=""ReadyNoteText""\s+AutomationProperties.LiveSetting=""Polite""", step);
        Assert.Matches(@"x:Name=""AttributeWarningText""\s+AutomationProperties.LiveSetting=""Polite""", step);
        Assert.Matches(@"x:Name=""NoteText""\s+AutomationProperties.LiveSetting=""Polite""", step);
        Assert.Matches(@"x:Name=""ConflictText""\s+AutomationProperties.LiveSetting=""Assertive""", step);
        Assert.Equal(2, Regex.Matches(step, @"Property=""AutomationProperties.LiveSetting"" Value=""Assertive""").Count);

        foreach (var xaml in (string[])[step, pane, editor])
        {
            Assert.DoesNotContain("IsDefault", xaml, StringComparison.Ordinal);
        }

        var letters = Regex.Matches(step, @"<KeyBinding Key=""[A-Z]""[^>]*>").Select(m => m.Value).ToList();
        Assert.True(letters.Count >= 9, $"only {letters.Count} letter key bindings");
        Assert.All(letters, binding => Assert.Matches(@"Modifiers=""(Control|Alt)""", binding));

        var english = Resources.GetResourceSet(CultureInfo.InvariantCulture, createIfNotExists: true, tryParents: false)!;
        var polish = Resources.GetResourceSet(CultureInfo.GetCultureInfo("pl"), createIfNotExists: true, tryParents: false)!;
        var keys = TrKey().Matches(step + pane).Select(m => m.Groups["key"].Value).Distinct(StringComparer.Ordinal).ToList();
        Assert.True(keys.Count > 50, $"only {keys.Count} texts");
        Assert.Equal([], keys.Where(k => (english.GetString(k) ?? string.Empty).Contains('_') || (polish.GetString(k) ?? string.Empty).Contains('_')));
    }

    /// <summary>
    /// The window of <em>Find card owner</em> (docs/dev/phase3-card-lookup.md L2, L3, L8): one status line; the window is a card
    /// window of the keyboard (<c>b:CardScanInput.Target</c>); its scan box takes no input method and has no undo of its own, and
    /// there is no Ctrl+Z (the lookup has no undo); the ready note is a polite live region with the guard's note as its tool tip,
    /// the summary an assertive one; <em>Find</em> is an action button; the empty state shows the card picture; no button is a
    /// default button, every key binding with a letter has Ctrl or Alt and no text of the window has an underscore, so no key of a
    /// scan presses a button.
    /// </summary>
    [Fact]
    public void TheLookupWindow_HasOneStatusLine_IsACardWindowOfTheKeyboard_AndNoKeyOfAScanPressesAButton()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Runs with the Windows test suite.");
        var window = WithoutComments(File.ReadAllText(Path.Combine(SourceDirectory(), "Cards", "CardOwnerWindow.xaml")));
        var pane = WithoutComments(File.ReadAllText(Path.Combine(SourceDirectory(), "Cards", "CardSettingsView.xaml")));

        AssertOneStatusLine("Cards/CardOwnerWindow.xaml", window);
        Assert.Contains("b:CardScanInput.Target=\"{Binding Mode=OneWay}\"", window, StringComparison.Ordinal);
        Assert.Contains("<local:CardSettingsView />", window, StringComparison.Ordinal);

        var scanBox = Regex.Match(window, @"<TextBox x:Name=""ScanBox""[^>]*/>", RegexOptions.Singleline).Value;
        Assert.Contains("InputMethod.IsInputMethodEnabled=\"False\"", scanBox, StringComparison.Ordinal);
        Assert.Contains("IsUndoEnabled=\"False\"", scanBox, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"<KeyBinding Key=""Z""", window);

        Assert.Matches(@"x:Name=""ReadyNoteText""\s+AutomationProperties.LiveSetting=""Polite""", window);
        Assert.Matches(@"x:Name=""ReadyNoteHost""[^>]*ToolTip=""\{Binding GuardNote, Mode=OneWay\}""", window);
        Assert.Matches(@"x:Name=""AnnouncementText""\s+AutomationProperties.LiveSetting=""Assertive""", window);
        Assert.Matches(@"<c:ActionButton x:Name=""FindButton""", window);
        // Find follows the scan box in the tab order, as it does on the screen.
        Assert.True(window.IndexOf("x:Name=\"ScanBox\"", StringComparison.Ordinal) < window.IndexOf("x:Name=\"FindButton\"", StringComparison.Ordinal),
            "the scan box is declared after Find, so Tab from the box skips it");

        // The result cards are no list of one Tab stop (a list box's default): Tab reaches the buttons of every card (L9).
        var results = Regex.Match(window, @"<ListBox x:Name=""ResultsList""[^>]*>", RegexOptions.Singleline).Value;
        Assert.Contains("KeyboardNavigation.TabNavigation=\"Continue\"", results, StringComparison.Ordinal);
        Assert.Matches(@"<c:EmptyState x:Name=""OwnerEmptyState""[^>]*Icon=""\{x:Static icons:ObjectIcon.Card\}""", window);

        Assert.DoesNotContain("IsDefault", window, StringComparison.Ordinal);
        var letters = Regex.Matches(window, @"<KeyBinding Key=""[A-Z]""[^>]*>").Select(m => m.Value).ToList();
        Assert.All(letters, binding => Assert.Matches(@"Modifiers=""(Control|Alt)""", binding));

        var english = Resources.GetResourceSet(CultureInfo.InvariantCulture, createIfNotExists: true, tryParents: false)!;
        var polish = Resources.GetResourceSet(CultureInfo.GetCultureInfo("pl"), createIfNotExists: true, tryParents: false)!;
        var keys = TrKey().Matches(window + pane).Select(m => m.Groups["key"].Value).Distinct(StringComparer.Ordinal).ToList();
        Assert.True(keys.Count > 30, $"only {keys.Count} texts");
        Assert.Equal([], keys.Where(k => (english.GetString(k) ?? string.Empty).Contains('_') || (polish.GetString(k) ?? string.Empty).Contains('_')));
    }

    /// <summary>
    /// The settings window (docs/dev/v5-settings.md D2, D3, D5, D8; unit 2): the category list and the page host choose by id -
    /// <c>SelectedValuePath</c>, never an index - and the host has a page for every category of the catalog in its order plus the
    /// search results; every card names a card of the catalog of its page's category; Ctrl+Tab and Ctrl+Shift+Tab are the
    /// window's; only Save is a default button; the numbers, the switches and the combo boxes of the cards take the window's
    /// styles.
    /// </summary>
    [Fact]
    public void TheSettingsWindow_ChoosesItsPagesById_AndEveryCardIsACardOfTheCatalog()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Runs with the Windows test suite.");
        var xaml = WithoutComments(File.ReadAllText(Path.Combine(SourceDirectory(), "Views", "SettingsWindow.xaml")));

        Assert.DoesNotContain("SelectedIndex", xaml, StringComparison.Ordinal);
        Assert.Matches(@"<ListBox x:Name=""CategoryList""[^>]*SelectedValue=""\{Binding SelectedCategoryId\}""[^>]*SelectedValuePath=""Id""", xaml);
        Assert.Matches(@"<c:SettingsPages x:Name=""SettingsTabs""[^>]*SelectedValue=""\{Binding ShownPageId, Mode=OneWay\}""[^>]*SelectedValuePath=""Tag""", xaml);

        // The pages: one per category of the catalog, in its order, then the search results.
        var tags = Regex.Matches(xaml, @"<TabItem x:Name=""(?<name>\w+)""[^>]*Tag=""(?<tag>\w+)""").Select(m => m.Groups["tag"].Value).ToList();
        Assert.Equal([.. AdMng.Presentation.Settings.Catalog.SettingsCatalog.Categories.Select(c => c.Id), "search"], tags);

        // Every card is a card of the catalog, on the page of its category.
        var pages = Regex.Split(xaml, @"<TabItem ").Skip(1).ToList();
        var cards = 0;
        foreach (var page in pages)
        {
            var tag = Regex.Match(page, @"Tag=""(?<tag>\w+)""").Groups["tag"].Value;
            foreach (var id in Regex.Matches(page, @"CardId=""(?<id>[\w.]+)""").Select(m => m.Groups["id"].Value))
            {
                cards++;
                Assert.Equal(tag, AdMng.Presentation.Settings.Catalog.SettingsCatalog.Card(id).CategoryId);
            }
        }

        Assert.True(cards > 70, $"only {cards} cards");

        // D4: the header of a category page stays put - it comes before the ScrollViewer of the cards, not inside it.
        foreach (var page in pages.Take(AdMng.Presentation.Settings.Catalog.SettingsCatalog.Categories.Count))
        {
            var header = page.IndexOf("Style=\"{StaticResource PageHeader}\"", StringComparison.Ordinal);
            var viewer = page.IndexOf("<ScrollViewer", StringComparison.Ordinal);
            Assert.True(header >= 0 && header < viewer, $"the header of {page[..page.IndexOf('>', StringComparison.Ordinal)]} scrolls with the cards");
        }

        Assert.Matches(@"<KeyBinding Key=""Tab""\s+Command=""\{Binding NextCategoryCommand\}""\s+Modifiers=""Control"" />", xaml);
        Assert.Matches(@"<KeyBinding Key=""Tab""\s+Command=""\{Binding PreviousCategoryCommand\}""\s+Modifiers=""Control\+Shift"" />", xaml);
        Assert.Single(Regex.Matches(xaml, @"IsDefault=""True"""));
        Assert.Matches(@"x:Name=""SaveButton""[^>]*IsDefault=""True""", xaml);
        Assert.Matches(@"x:Name=""UnsavedChangesText""\s+AutomationProperties.LiveSetting=""Polite""", xaml);
        Assert.Matches(@"x:Name=""SearchResultsText""[^>]*AutomationProperties.LiveSetting=""Polite""", xaml);
        Assert.Matches(@"x:Name=""ErrorMessage""\s+AutomationProperties.LiveSetting=""Assertive""", xaml);
    }

    /// <summary>Exactly one status line, with the fixed name of design note 6.1, over the status holder of the page.</summary>
    private static void AssertOneStatusLine(string page, string xaml)
    {
        var lines = StatusLineElement().Matches(xaml);
        Assert.True(lines.Count == 1, $"{page} has {lines.Count} status lines");
        var line = lines[0].Value;
        Assert.True(line.Contains("x:Name=\"PageStatus\"", StringComparison.Ordinal), $"{page}: the status line is not named PageStatus");
        Assert.True(line.Contains("Status=\"{Binding Status.Current, Mode=OneWay}\"", StringComparison.Ordinal), $"{page}: the status line does not show Status.Current");
        Assert.True(line.Contains("CloseCommand=\"{Binding Status.CloseCommand, Mode=OneWay}\"", StringComparison.Ordinal), $"{page}: the status line has no close command");
    }

    /// <summary>Whether a XAML file is merged into the application resources: App.xaml and the dictionaries of Themes/.</summary>
    private static bool IsApplicationDictionary(string file)
    {
        var relative = Path.GetRelativePath(SourceDirectory(), file).Replace('\\', '/');
        return relative.Equals("App.xaml", StringComparison.OrdinalIgnoreCase)
            || relative.StartsWith("Themes/", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Whether a XAML file is one of the dictionaries of Themes/.</summary>
    private static bool IsThemeDictionary(string file) =>
        Path.GetRelativePath(SourceDirectory(), file).Replace('\\', '/').StartsWith("Themes/", StringComparison.OrdinalIgnoreCase);

    /// <summary>The markup without its XML comments (a comment may name what the markup must not contain).</summary>
    private static string WithoutComments(string xaml) => XmlComment().Replace(xaml, string.Empty);

    private static IEnumerable<string> DefinedKeys(string xaml) => ResourceKeyDefinition().Matches(xaml).Select(m => m.Groups["key"].Value);

    private static string SourceDirectory() =>
        typeof(XamlSourceTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(a => a.Key == "AdMng.AppSourceDirectory").Value!;

    private static IEnumerable<string> XamlFiles() =>
        System.IO.Directory.EnumerateFiles(SourceDirectory(), "*.xaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));

    private static HashSet<string> Keys(CultureInfo culture)
    {
        var set = Resources.GetResourceSet(culture, createIfNotExists: true, tryParents: false)
            ?? throw new InvalidOperationException($"No resources for {culture.Name}.");
        return [.. set.Cast<System.Collections.DictionaryEntry>().Select(e => (string)e.Key)];
    }

    [GeneratedRegex(@"\{l:Tr (?<key>[^}\s]+)\}|<l:TrBinding Key=""(?<key>[^""]+)""")]
    private static partial Regex TrKey();

    [GeneratedRegex(@"b:CommandMenu\.Id=""(?<id>[^""]+)""")]
    private static partial Regex CommandId();

    [GeneratedRegex(@"new\(""(?<id>[a-zA-Z.]+)""")]
    private static partial Regex DescriptorId();

    [GeneratedRegex(@"new\(PkiPageIds\.(?<name>[A-Za-z]+)\b")]
    private static partial Regex PageIdDescriptor();

    /// <summary>{StaticResource Key} / {DynamicResource Key} with a plain key (not {x:Type ...} or {x:Static ...}).</summary>
    [GeneratedRegex(@"\{(?<kind>StaticResource|DynamicResource)\s+(?:ResourceKey=)?(?<key>[^\s{}=,]+)\s*\}")]
    private static partial Regex ResourceReference();

    /// <summary>x:Key="Key" with a plain string key.</summary>
    [GeneratedRegex(@"x:Key=""(?<key>[^""{]+)""")]
    private static partial Regex ResourceKeyDefinition();

    /// <summary>A resource extension written as an element.</summary>
    [GeneratedRegex(@"<(?:StaticResource|DynamicResource)(?:Extension)?[\s/>]")]
    private static partial Regex ResourceElement();

    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex XmlComment();

    /// <summary>A progress bar as an element, with or without a namespace prefix.</summary>
    [GeneratedRegex(@"<(?:\w+:)?ProgressBar\b")]
    private static partial Regex ProgressBarElement();

    /// <summary>The start tag of a status line (c:StatusLine) with its attributes.</summary>
    [GeneratedRegex(@"<(?:\w+:)?StatusLine\b[^>]*>")]
    private static partial Regex StatusLineElement();

    /// <summary>The whole style with the key <paramref name="key"/> (a style of ours has no nested style element).</summary>
    private static Regex StyleOf(string key) => new($"<Style x:Key=\"{Regex.Escape(key)}\".*?</Style>", RegexOptions.Singleline | RegexOptions.CultureInvariant);

    /// <summary>A colour written in markup: #RGB, #ARGB, #RRGGBB or #AARRGGBB.</summary>
    [GeneratedRegex(@"#[0-9A-Fa-f]{3,8}\b")]
    private static partial Regex HexColour();

    /// <summary>A brush of the theme read with StaticResource (a key ending in "Brush" that is not one of ours).</summary>
    [GeneratedRegex(@"\{StaticResource\s+(?!Ad\.|Wd\.)[^\s{}]*Brush\s*\}")]
    private static partial Regex StaticBrush();

    /// <summary>The start tag of a status pill (c:StatusPill) with its attributes.</summary>
    [GeneratedRegex(@"<(?:\w+:)?StatusPill\b[^>]*>")]
    private static partial Regex StatusPillElement();

    /// <summary>The start tag of an empty state (c:EmptyState) with its attributes.</summary>
    [GeneratedRegex(@"<(?:\w+:)?EmptyState\b[^>]*>")]
    private static partial Regex EmptyStateElement();

    /// <summary>The start tag of a skeleton (c:Skeleton) with its attributes.</summary>
    [GeneratedRegex(@"<(?:\w+:)?Skeleton\b[^>]*>")]
    private static partial Regex SkeletonElement();

    /// <summary>An element named PageStatus: its tag without the prefix.</summary>
    [GeneratedRegex(@"<(?:\w+:)?(?<tag>[\w.]+)\b[^>]*\bx:Name=""PageStatus""")]
    private static partial Regex PageStatusName();

    /// <summary>
    /// A motion written in markup: a storyboard (also BeginStoryboard and the attached Storyboard.* properties), an
    /// element whose name ends with "Animation" or "AnimationUsingKeyFrames" / "AnimationUsingPath", a visual state.
    /// </summary>
    [GeneratedRegex(@"Storyboard|<(?:\w+:)?\w*Animation(?:UsingKeyFrames|UsingPath)?[\s/>]|VisualState")]
    private static partial Regex TimelineMarkup();

    /// <summary>
    /// A time or a curve of a motion: a Duration attribute or element (not ToolTipService.ShowDuration, which is how
    /// long a tool tip stays), a key time or key spline, a begin time, an easing function or an easing element.
    /// </summary>
    [GeneratedRegex(@"(?<![A-Za-z])Duration\s*=|<Duration[\s>]|KeySpline\s*=|KeyTime\s*=|BeginTime\s*=|EasingFunction|<(?:\w+:)?\w+Ease[\s/>]")]
    private static partial Regex TimingMarkup();
}
