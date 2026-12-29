using AdMng.Core.Batch;
using AdMng.Core.Batch.UpnSuffixes;
using AdMng.Core.Directory;
using AdMng.Core.Extraction;
using AdMng.Presentation.BatchEditing;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Wizards;

/// <summary>
/// "UPN suffix change" of many accounts (docs/dev/p3-wizards.md 4, 9): the users and inetOrgPerson of a selection, an OU or a
/// group with their logon names, the new suffix (of the forest's UPN suffixes and domain names), a filter by the current
/// suffix and, per account, what the change does (<see cref="UpnSuffixRules"/>: checked, skipped, protected or a conflict).
/// <em>Next</em> builds the change plan of the checked accounts, which the preview executes and undoes.
/// </summary>
/// <remarks>
/// The new logon names are checked in the whole forest (the global catalog of the window's DC when the forest has several
/// domains). The accounts stay in memory; nothing is saved in the settings, not even the chosen suffix.
/// </remarks>
public sealed partial class UpnSuffixViewModel : PlanWizardViewModel
{
    /// <summary>Accounts handed to the window at a time while it reads.</summary>
    internal const int RowsPerStep = 200;

    private readonly ForestCatalog _catalog;
    private readonly UpnSuffixStart _start;

    private IReadOnlyList<string> _forestSuffixes = [];
    private bool _replacingChoices;
    private int _includedCount;
    private int _notIncluded;

    public UpnSuffixViewModel(DialogServices services, BatchEngines engines, IDirectoryConnector? connector, UpnSuffixStart start)
        : base(services, engines)
    {
        _start = start ?? throw new ArgumentNullException(nameof(start));
        _catalog = new ForestCatalog(connector, services.Time);
        UpdateChoices();
        UpdateLasting();
    }

    public override string WindowTitle => Localizer[L.Wizards.UpnTitle];

    public override bool IsReady => Session is not null;

    public BulkObservableCollection<UpnAccountRow> Rows { get; } = [];

    /// <summary>Where the accounts come from: the selection, a container or a group.</summary>
    public string SourceText => _start.Source switch
    {
        ExtractionSource.Objects list => Localizer.Format(L.Wizards.UpnSourceSelection, list.DistinguishedNames.Count),
        ExtractionSource.Query query => Localizer.Format(
            query.Scope == SearchScope.OneLevel ? L.Wizards.UpnSourceLevel : L.Wizards.UpnSourceSubtree,
            AddressResolver.ToDisplayPath(query.BaseDn)),
        ExtractionSource.GroupMembers members => Localizer.Format(
            members.Nested ? L.Wizards.UpnSourceGroup : L.Wizards.UpnSourceGroupDirect, GroupName(members.GroupDn)),
        _ => string.Empty,
    };

    /// <summary>What the list says when the source was read whole and holds no account; empty otherwise.</summary>
    [ObservableProperty]
    public partial string EmptyText { get; private set; } = string.Empty;

    /// <summary>The whole source was read: only then can a plan be made.</summary>
    [ObservableProperty]
    public partial bool IsComplete { get; private set; }

    /// <summary>The forest's UPN suffixes and domain names with the number of accounts that have them.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<UpnSuffixChoice> SuffixChoices { get; private set; } = [];

    /// <summary>"Any suffix" and the current suffixes of the accounts, most used first.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<UpnSuffixChoice> FromChoices { get; private set; } = [];

    /// <summary>The new suffix, typed or picked.</summary>
    [ObservableProperty]
    public partial string NewSuffix { get; set; } = string.Empty;

    /// <summary>The current suffix to change from; empty for any.</summary>
    [ObservableProperty]
    public partial string FromSuffix { get; set; } = string.Empty;

    /// <summary>The counts of the list once it was read whole (also the status line at rest).</summary>
    [ObservableProperty]
    public partial string Totals { get; private set; } = string.Empty;

    /// <summary>Why the choices may be incomplete, or null.</summary>
    [ObservableProperty]
    public partial string? SuffixNote { get; private set; }

    /// <summary>How far the new logon names are checked for uniqueness.</summary>
    [ObservableProperty]
    public partial string? ScopeNote { get; private set; }

    /// <summary>What may depend on the old logon name (Microsoft 365, certificates, keytabs).</summary>
    public string DependencyNote => Localizer[L.Wizards.UpnDependencyNote];

    /// <summary>The accounts the next plan takes.</summary>
    public int IncludedCount => _includedCount;

    private protected override string ReadingKey => L.Wizards.UpnReading;

    private protected override bool HasSomethingToPlan => IsComplete && IncludedCount > 0;

    /// <summary>The global catalog was needed and opened (tests).</summary>
    internal ForestCatalog Catalog => _catalog;

    /// <summary>Counts only: no name, DN, logon name or suffix.</summary>
    public override string ToString() => $"UPN suffix change ({Step}, {Rows.Count} accounts, {IncludedCount} included)";

    // ---- Reading ---------------------------------------------------------------------------------------------

    private protected override async Task LoadAsync(IDirectorySession session, OperationScope reading, CancellationToken cancellationToken)
    {
        var total = _start.Source is ExtractionSource.Objects named ? named.DistinguishedNames.Count : 0;
        await Task.Run(() => StreamAsync(session, total, reading, cancellationToken), cancellationToken).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        if (IsStale(session, reading))
        {
            return;
        }

        _notIncluded = total > 0 ? Math.Max(total - Rows.Count, 0) : 0;
        IsComplete = true;
        Evaluate();
        UpdateChoices();
        NotifyCommands();
    }

    /// <summary>The accounts on a worker thread, handed to the window <see cref="RowsPerStep"/> at a time.</summary>
    private async Task StreamAsync(IDirectorySession session, int total, OperationScope reading, CancellationToken token)
    {
        var found = new List<UpnAccount>(RowsPerStep);
        var count = 0;
        await foreach (var account in UpnAccountReader.ReadAsync(session, _start.Source, token).ConfigureAwait(false))
        {
            found.Add(account);
            if (found.Count == RowsPerStep)
            {
                await AddRowsAsync(found, count += found.Count, total, reading, token).ConfigureAwait(false);
                found = new List<UpnAccount>(RowsPerStep);
            }
        }

        if (found.Count > 0)
        {
            await AddRowsAsync(found, count + found.Count, total, reading, token).ConfigureAwait(false);
        }
    }

    private Task AddRowsAsync(IReadOnlyList<UpnAccount> found, int count, int total, OperationScope reading, CancellationToken token) =>
        Services.Dispatcher.InvokeAsync(
            () =>
            {
                if (IsDisposed || reading.IsEnded || token.IsCancellationRequested)
                {
                    return;
                }

                Rows.AddRange([.. found.Select(a => new UpnAccountRow(a, Localizer, OnIncludedChanged))]);
                if (total > 0)
                {
                    reading.Report(
                        Localizer.Format(L.Wizards.UpnReadingProgress, PageStatusText.Progress(Localizer, count, total)),
                        PageProgress.Of(count, total),
                        new PageStatusLog(L.Wizards.UpnReadingProgress, count, total));
                }
                else
                {
                    reading.Report(
                        Localizer.Format(L.Wizards.UpnReadingCount, count),
                        log: new PageStatusLog(L.Wizards.UpnReadingCount, count));
                }
            },
            UiDispatchPriority.Background);

    private protected override void ResetData()
    {
        Rows.ReplaceAll([]);
        IsComplete = false;
        _includedCount = 0;
        _notIncluded = 0;
        OnPropertyChanged(nameof(IncludedCount));
        UpdateChoices();
        UpdateTotals();
        NotifyCommands();
    }

    private protected override async Task ReadContextAsync(IDirectorySession session)
    {
        _catalog.Changed += OnCatalogChanged;
        _catalog.Open(session);
        await ReadSuffixesAsync(session).ConfigureAwait(true);
        await _catalog.Opened.ConfigureAwait(true);
        UpdateScopeNote();
    }

    private async Task ReadSuffixesAsync(IDirectorySession session)
    {
        var token = Lifetime;
        try
        {
            var suffixes = await Task.Run(() => UpnSuffixList.ReadAsync(session, token), token).ConfigureAwait(true);
            if (IsDisposed || IsSessionEnded)
            {
                return;
            }

            _forestSuffixes = suffixes;
        }
        catch (DirectoryException) when (!IsDisposed && !IsSessionEnded)
        {
            // The additional suffixes are optional: the domain's own name can still be chosen.
            _forestSuffixes = [session.Info.DomainDnsName];
            SuffixNote = Localizer[L.Wizards.UpnSuffixesNotRead];
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Stopped with the window or the session.
            return;
        }

        UpdateChoices();
    }

    private protected override void Release()
    {
        _catalog.Changed -= OnCatalogChanged;
        _catalog.Dispose();
        ScopeNote = null;
    }

    private void OnCatalogChanged(object? sender, EventArgs e) => UpdateScopeNote();

    // ---- What the change does --------------------------------------------------------------------------------

    partial void OnNewSuffixChanged(string value)
    {
        if (_replacingChoices)
        {
            return;
        }

        var suffix = UpnSuffixRules.Normalize(value);
        Error = suffix.Length > 0 && !UpnSuffixRules.IsValidSuffix(suffix)
            ? Localizer.Format(L.Wizards.UpnSuffixInvalid, suffix)
            : null;
        Evaluate();
    }

    partial void OnFromSuffixChanged(string value)
    {
        if (_replacingChoices)
        {
            return;
        }

        // A combo box whose items were replaced may give null back.
        if (value is null)
        {
            FromSuffix = string.Empty;
            return;
        }

        Evaluate();
    }

    partial void OnIsCompleteChanged(bool value) => NextCommand.NotifyCanExecuteChanged();

    // Every account's new logon name, state and default box (a box the operator set stays while the state stays). The
    // duplicates need the whole list, so it is evaluated once the list is complete (before that no row has a state).
    private void Evaluate()
    {
        _includedCount = 0;
        if (IsComplete)
        {
            var suffix = UpnSuffixRules.Normalize(NewSuffix);
            var changes = suffix.Length == 0 || !UpnSuffixRules.IsValidSuffix(suffix)
                ? null
                : UpnSuffixRules.EvaluateList([.. Rows.Select(r => r.Account)], suffix, FromSuffixes());
            for (var i = 0; i < Rows.Count; i++)
            {
                Rows[i].SetChange(changes?[i], Localizer);
                _includedCount += Rows[i].IsIncluded ? 1 : 0;
            }
        }

        OnPropertyChanged(nameof(IncludedCount));
        UpdateTotals();
        NextCommand.NotifyCanExecuteChanged();
    }

    private IReadOnlyList<string> FromSuffixes() => FromSuffix.Length == 0 ? [] : [FromSuffix];

    private void OnIncludedChanged(UpnAccountRow row)
    {
        _includedCount += row.IsIncluded ? 1 : -1;
        Error = null;
        OnPropertyChanged(nameof(IncludedCount));
        UpdateTotals();
        NextCommand.NotifyCanExecuteChanged();
    }

    // ---- Texts -----------------------------------------------------------------------------------------------

    private protected override void RefreshTexts()
    {
        foreach (var row in Rows)
        {
            row.RefreshTexts(Localizer);
        }

        SuffixNote = SuffixNote is null ? null : Localizer[L.Wizards.UpnSuffixesNotRead];
        OnPropertyChanged(nameof(DependencyNote));
        OnPropertyChanged(nameof(SourceText));
        UpdateChoices();
        UpdateTotals();
        UpdateScopeNote();
    }

    // The counts are those of the complete list: while it is read, the rows still arrive.
    private void UpdateChoices()
    {
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in IsComplete ? Rows : Enumerable.Empty<UpnAccountRow>())
        {
            if (UpnSuffixRules.SuffixOf(row.CurrentUpn) is { } current)
            {
                counts[current] = counts.GetValueOrDefault(current) + 1;
            }
        }

        // A combo box whose items are replaced loses its selection, and an editable one then reports an empty text: that
        // is not a choice of the operator, so what was chosen is put back and nothing is evaluated from the empty one.
        var newSuffix = NewSuffix;
        var fromSuffix = FromSuffix;
        _replacingChoices = true;
        try
        {
            SuffixChoices = [.. _forestSuffixes.Select(s => Choice(s, counts.GetValueOrDefault(s)))];
            FromChoices =
            [
                new UpnSuffixChoice(string.Empty, IsComplete ? Rows.Count : 0, Localizer[L.Wizards.UpnAnySuffix]),
                .. counts.OrderByDescending(c => c.Value).ThenBy(c => c.Key, StringComparer.OrdinalIgnoreCase).Select(c => Choice(c.Key, c.Value)),
            ];
            NewSuffix = newSuffix;
            FromSuffix = fromSuffix;
        }
        finally
        {
            _replacingChoices = false;
        }

        if (FromSuffix.Length > 0 && IsComplete && !counts.ContainsKey(FromSuffix))
        {
            FromSuffix = string.Empty;
        }

        // The combo boxes read the values again: a selection lost with the replaced items is made again.
        OnPropertyChanged(nameof(NewSuffix));
        OnPropertyChanged(nameof(FromSuffix));
    }

    private static string GroupName(string distinguishedName) =>
        Core.Ldap.DistinguishedName.TryParse(distinguishedName, out var dn) && !dn.IsRoot ? dn.Name : distinguishedName;

    private UpnSuffixChoice Choice(string suffix, int accounts) =>
        new(suffix, accounts, Localizer.Format(L.Wizards.UpnSuffixChoice, suffix, accounts));

    private void UpdateTotals()
    {
        EmptyText = IsComplete && Rows.Count == 0 ? Localizer[L.Wizards.UpnNoAccounts] : string.Empty;
        if (!IsComplete)
        {
            Totals = string.Empty;
            Status.SetIdle(null);
            return;
        }

        var parts = new List<string> { Localizer.Format(L.Wizards.UpnAccounts, Rows.Count) };
        var suffixChosen = Rows.Any(r => r.State is not null);
        if (suffixChosen)
        {
            parts.Add(Localizer.Format(L.Wizards.UpnWillChange, _includedCount));
            AddCount(L.Wizards.UpnLeftOut, Rows.Count(r => r is { CanInclude: true, IsIncluded: false, State: not UpnAccountState.Duplicate }));
            AddCount(L.Wizards.UpnSkipped, Rows.Count(r => r is { State: not null, CanInclude: false }));
            AddCount(L.Wizards.UpnConflicts, Rows.Count(r => r.State == UpnAccountState.Duplicate));
        }

        AddCount(L.Wizards.UpnDisabledCount, Rows.Count(r => r.IsDisabled));
        AddCount(L.Wizards.UpnNotIncluded, _notIncluded);
        if (!suffixChosen && Rows.Count > 0)
        {
            parts.Add(Localizer[L.Wizards.UpnChooseSuffix]);
        }

        Totals = string.Join(" ", parts);
        Status.SetIdle(Totals);

        void AddCount(string key, int count)
        {
            if (count > 0)
            {
                parts.Add(Localizer.Format(key, count));
            }
        }
    }

    private void UpdateScopeNote()
    {
        if ((!_catalog.IsRead && !_catalog.IsConnecting) || IsDisposed || IsSessionEnded || Session is not { } session)
        {
            ScopeNote = null;
            return;
        }

        ScopeNote = _catalog.IsConnecting
            ? Localizer[L.Wizards.ScopeConnecting]
            : _catalog.ScopeText(Localizer, session, _catalog.Reader is not null);
    }

    // ---- Next ------------------------------------------------------------------------------------------------

    private protected override async Task<WizardPlan?> BuildPlanAsync(
        IDirectorySession session, OperationScope checking, CancellationToken cancellationToken)
    {
        var forest = await _catalog.GetReaderAsync(cancellationToken).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        var suffix = UpnSuffixRules.Normalize(NewSuffix);
        var targets = Rows.Where(r => r.IsIncluded).Select(r => r.DistinguishedName).ToList();
        var title = Localizer.Format(L.Wizards.UpnChangeTitle, suffix);
        var request = new BatchRequest(targets, [new ChangeUpnSuffixOperation(suffix, FromSuffixes())]) { Title = title };
        var options = new PlanningOptions
        {
            CheckUpnForest = true,
            ForestReader = forest,
            MaxDegreeOfParallelism = Services.Settings.Current.BatchMaxParallelism,
        };
        var total = targets.Count;
        var progress = Services.Dispatcher.CreateProgress<int>(done => checking.Report(
            Localizer.Format(L.Wizards.CheckingProgress, PageStatusText.Progress(Localizer, done, total)),
            PageProgress.Of(done, total),
            new PageStatusLog(L.Wizards.CheckingProgress, done, total)));
        var plan = await Task.Run(
            () => Engines.Planner.PlanAsync(session, request, options, progress, cancellationToken), cancellationToken).ConfigureAwait(true);
        return new WizardPlan(plan, title, [_catalog.SearchedScopeText(Localizer, session, plan, forest is not null), DependencyNote]);
    }
}
