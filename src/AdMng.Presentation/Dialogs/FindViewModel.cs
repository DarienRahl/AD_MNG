using System.Collections.ObjectModel;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Extraction;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.PasteList;
using AdMng.Presentation.Comparison;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.PasteList;
using AdMng.Presentation.Services;
using AdMng.Presentation.Session;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Dialogs;

/// <summary>What the Find dialog searches for (ADUC "Find:" list).</summary>
public enum FindKind
{
    UsersContactsGroups,
    Users,
    Groups,
    Contacts,
    Computers,
    OrganizationalUnits,

    /// <summary>Raw LDAP filter typed by the operator.</summary>
    Custom,
}

/// <summary>Comparison of an advanced Find condition.</summary>
public enum FindOperator
{
    StartsWith,
    EndsWith,
    Contains,
    Is,
    IsNot,
    Present,
    NotPresent,
}

/// <summary>One "Field / Condition / Value" row of the Find dialog's advanced tab.</summary>
public sealed partial class FindConditionViewModel : ObservableObject
{
    internal FindConditionViewModel(IReadOnlyList<Option<string>> fields, IReadOnlyList<Option<FindOperator>> operators)
    {
        Fields = fields;
        Operators = operators;
        Field = fields.FirstOrDefault();
        Operator = operators[0];
    }

    /// <summary>Raised when the condition changed (the dialog regenerates the filter).</summary>
    public event EventHandler? Changed;

    public IReadOnlyList<Option<string>> Fields { get; }

    public IReadOnlyList<Option<FindOperator>> Operators { get; }

    [ObservableProperty]
    public partial Option<string>? Field { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NeedsValue))]
    public partial Option<FindOperator> Operator { get; set; }

    [ObservableProperty]
    public partial string Value { get; set; } = string.Empty;

    /// <summary>False for "present" / "not present".</summary>
    public bool NeedsValue => Operator.Value is not (FindOperator.Present or FindOperator.NotPresent);

    /// <summary>The LDAP filter of the condition (escaped), or null when incomplete.</summary>
    public string? ToFilter()
    {
        if (Field?.Value is not { Length: > 0 } attribute)
        {
            return null;
        }

        var value = Value.Trim();
        if (NeedsValue && value.Length == 0)
        {
            return null;
        }

        return Operator.Value switch
        {
            FindOperator.StartsWith => LdapFilter.StartsWith(attribute, value),
            FindOperator.EndsWith => LdapFilter.EndsWith(attribute, value),
            FindOperator.Contains => LdapFilter.Contains(attribute, value),
            FindOperator.Is => LdapFilter.Equal(attribute, value),
            FindOperator.IsNot => LdapFilter.Not(LdapFilter.Equal(attribute, value)),
            FindOperator.Present => LdapFilter.Present(attribute),
            _ => LdapFilter.NotPresent(attribute),
        };
    }

    partial void OnFieldChanged(Option<string>? value) => Changed?.Invoke(this, EventArgs.Empty);

    partial void OnOperatorChanged(Option<FindOperator> value) => Changed?.Invoke(this, EventArgs.Empty);

    partial void OnValueChanged(string value) => Changed?.Invoke(this, EventArgs.Empty);
}

/// <summary>
/// ADUC "Find Users, Contacts, and Groups" (modeless): object kind, scope (a container or the entire domain), name
/// (ambiguous name resolution) and advanced field/condition/value rows. The generated LDAP filter is shown and can
/// be edited as raw LDAP (validated). Results are an <see cref="ObjectListViewModel"/> (sorting, columns, streaming).
/// </summary>
/// <remarks>
/// The window has one status line (<see cref="Status"/>; track V, stage V2): the search is the load of the results
/// list, so the status of the window is the status of that list - what to do before the first search, the running
/// search (stopped from the button that started it), the summary of the results, a stopped or failed search - and, once
/// the session of the window ended, that it must be reopened.
/// </remarks>
public sealed partial class FindViewModel : WindowViewModelBase, IHasPageStatus
{
    private static readonly string[] CommonFields =
    [
        Attr.Name, Attr.DisplayName, Attr.GivenName, Attr.Sn, Attr.SamAccountName, Attr.UserPrincipalName, Attr.Mail,
        Attr.Description, Attr.Title, Attr.Department, Attr.Company, Attr.Office, Attr.City, Attr.TelephoneNumber,
        Attr.EmployeeId, Attr.Manager, Attr.DnsHostName, Attr.OperatingSystem, Attr.Location,
    ];

    private bool _settingFilter;

    // What the bindings were last told of ShowFilterChips (settings renewal N6).
    private bool _showFilterChipsTold;

    private readonly BasketService? _basket;
    private readonly IObjectComparisonLauncher? _comparison;

    public FindViewModel(
        DialogServices services, string? startDn, BasketService? basket = null, IObjectComparisonLauncher? comparison = null)
        : base(services)
    {
        _basket = basket;
        _comparison = comparison;
        Kinds = [.. Enum.GetValues<FindKind>().Select(k => new Option<FindKind>(k, Localizer[DisplayNames.FindKindKey(k)]))];
        Kind = Kinds[0];
        Operators = [.. Enum.GetValues<FindOperator>().Select(o => new Option<FindOperator>(o, Localizer[DisplayNames.FindOperatorKey(o)]))];
        var schema = Session?.Schema;
        Fields = [.. CommonFields.Select(a => new Option<string>(a, Localizer.AttributeName(a, schema)))];
        SearchBaseDn = startDn;
        Results = services.Lists.CreateList(() => Session);
        Results.NothingLoadedText = Localizer[L.FindStatus.Hint];
        Results.SelectionChanged += (_, _) =>
        {
            AddToBasketCommand.NotifyCanExecuteChanged();
            NotifyCompare();
        };
        Conditions.CollectionChanged += (_, _) => RegenerateFilter();
        RegenerateFilter();
        _showFilterChipsTold = ShowFilterChips;
        services.Settings.Changed += OnSettingsChanged;
    }

    public override string WindowTitle => Localizer.Format(L.Find.WindowTitle, Kind.Text);

    public IReadOnlyList<Option<FindKind>> Kinds { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WindowTitle), nameof(IsCustom))]
    public partial Option<FindKind> Kind { get; set; }

    public bool IsCustom => Kind.Value == FindKind.Custom;

    /// <summary>Where to search: a container DN, or null for the entire domain.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SearchBaseText))]
    public partial string? SearchBaseDn { get; set; }

    public string SearchBaseText => SearchBaseDn is null ? Localizer[L.Csv.EntireDomain] : AddressResolver.ToDisplayPath(SearchBaseDn);

    /// <summary>Include sub-containers (always true for the entire domain).</summary>
    [ObservableProperty]
    public partial bool IncludeSubcontainers { get; set; } = true;

    /// <summary>Name (ambiguous name resolution: name, display name, first/last name, logon name, e-mail).</summary>
    [ObservableProperty]
    public partial string NameText { get; set; } = string.Empty;

    public ObservableCollection<FindConditionViewModel> Conditions { get; } = [];

    public IReadOnlyList<Option<string>> Fields { get; }

    public IReadOnlyList<Option<FindOperator>> Operators { get; }

    /// <summary>The LDAP filter that will be used (generated, or typed when <see cref="IsRawFilter"/>).</summary>
    [ObservableProperty]
    public partial string FilterText { get; set; } = string.Empty;

    /// <summary>The operator edited the filter by hand; kind, name and conditions are ignored until reset.</summary>
    [ObservableProperty]
    public partial bool IsRawFilter { get; private set; }

    /// <summary>Localized syntax error of <see cref="FilterText"/>.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(FindNowCommand))]
    public partial string? FilterError { get; private set; }

    /// <summary>Results (an object list: sort, columns, export through the shell's list features).</summary>
    public ObjectListViewModel Results { get; }

    /// <summary>The status line of the window: the status of the results list (see the remarks of the class).</summary>
    public PageStatusHolder Status => Results.Status;

    /// <summary>
    /// The row of quick filters above the results (settings renewal N6): the setting every connection window follows, read
    /// from the settings (the window binds its <c>ViewState</c> to it, as the main window does to the shell's).
    /// </summary>
    public bool ShowFilterChips => Services.Settings.Current.ShowFilterChips;

    /// <summary>A search ran (the results pane is shown).</summary>
    [ObservableProperty]
    public partial bool HasSearched { get; private set; }

    [RelayCommand]
    private async Task BrowseAsync()
    {
        var session = Session;
        if (session is null)
        {
            return;
        }

        var picked = await Services.Dialogs.PickContainerAsync(session, SearchBaseDn).ConfigureAwait(true);
        if (picked is not null)
        {
            SearchBaseDn = picked;
        }
    }

    [RelayCommand]
    private void SearchEntireDomain() => SearchBaseDn = null;

    [RelayCommand]
    private void AddCondition()
    {
        var condition = new FindConditionViewModel(Fields, Operators);
        condition.Changed += OnConditionChanged;
        Conditions.Add(condition);
    }

    [RelayCommand]
    private void RemoveCondition(FindConditionViewModel? condition)
    {
        if (condition is not null && Conditions.Remove(condition))
        {
            condition.Changed -= OnConditionChanged;
        }
    }

    /// <summary>Throws away the hand-edited filter and regenerates it from kind, name and conditions.</summary>
    [RelayCommand]
    private void ResetFilter()
    {
        IsRawFilter = false;
        RegenerateFilter();
    }

    [RelayCommand(CanExecute = nameof(CanFindNow))]
    private async Task FindNowAsync()
    {
        // Searches only in the session the window was opened in (the results open properties in it).
        var session = Session;
        if (session is null || FilterError is not null)
        {
            return;
        }

        var baseDn = SearchBaseDn ?? session.Info.DefaultNamingContext;
        var scope = SearchBaseDn is null || IncludeSubcontainers ? SearchScope.Subtree : SearchScope.OneLevel;
        var location = ListLocation.ForQuery(Localizer[L.Find.ResultsTitle], baseDn, scope, LdapFilter.Wrap(FilterText))
            with { TitleKey = L.Find.ResultsTitle };
        HasSearched = true;
        await Results.NavigateAsync(location).ConfigureAwait(true);
    }

    private bool CanFindNow() => FilterError is null && FilterText.Trim().Length > 0 && !IsSessionEnded;

    [RelayCommand]
    private void Stop() => Results.CancelLoad();

    /// <summary>ADUC "Clear All".</summary>
    [RelayCommand]
    private void ClearAll()
    {
        Results.CancelLoad();
        NameText = string.Empty;
        foreach (var condition in Conditions)
        {
            condition.Changed -= OnConditionChanged;
        }

        Conditions.Clear();
        IsRawFilter = false;
        Kind = Kinds[0];
        RegenerateFilter();
    }

    /// <summary>Opens the properties of the selected result (double click / Enter).</summary>
    [RelayCommand(CanExecute = nameof(IsSessionActive))]
    private Task OpenAsync(ObjectRowViewModel? row)
    {
        row ??= Results.SelectedItem;
        return row is null || IsSessionEnded ? Task.CompletedTask : Services.Dialogs.ShowPropertiesAsync(row.Dn);
    }

    private bool IsSessionActive(ObjectRowViewModel? row) => !IsSessionEnded;

    /// <summary>"Compare…" is offered only when the host has the comparison window.</summary>
    public bool IsCompareAvailable => _comparison is not null;

    /// <summary>Why "Compare…" cannot run (the selection), or null when it can - the tool tip of the disabled entry.</summary>
    public string? CompareDisabledReason => ComparablePair() is null ? Localizer[L.Comparison.DisabledSelectTwo] : null;

    private bool CanCompare() => _comparison is not null && !IsSessionEnded && ComparablePair() is not null;

    /// <summary>
    /// "Compare…" of exactly two selected users, groups, computers or contacts; A is the first in the order of the list
    /// (docs/dev/p4-compare.md 4).
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanCompare))]
    private Task CompareAsync() => _comparison is { } comparison && !IsSessionEnded && ComparablePair() is var (a, b)
        ? comparison.ComparePairAsync(a, b)
        : Task.CompletedTask;

    private (string A, string B)? ComparablePair()
    {
        var selected = Results.Selection;
        if (selected.Count != 2 || !selected.All(r => ObjectMatcher.CanCompare(r.Kind)))
        {
            return null;
        }

        var chosen = selected.ToHashSet();
        return Results.Items.Where(chosen.Contains).ToList() is [var first, var second] ? (first.Dn, second.Dn) : null;
    }

    private void NotifyCompare()
    {
        CompareCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CompareDisabledReason));
    }

    /// <summary>"Add to basket" is offered only when the host has a basket.</summary>
    public bool IsBasketAvailable => _basket is not null;

    private bool CanAddToBasket() => _basket is not null && !IsSessionEnded && Session is not null
        && Results.Selection.Any(r => BasketItem.TypeOf(r.Kind) != ExtractionObjectTypes.None);

    /// <summary>
    /// <em>Add to basket</em> of the selected results (docs/dev/p3-paste-list.md 6), in the order of the list; the status line
    /// says how many were added and what was not.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanAddToBasket))]
    private async Task AddToBasketAsync(CancellationToken cancellationToken)
    {
        if (_basket is not { } basket || !CanAddToBasket())
        {
            return;
        }

        // The order of the list. The results of a search are never a virtual list, so no row is still "Loading…".
        var selected = Results.Selection.ToHashSet();
        var dns = Results.Items.Where(selected.Contains).Select(r => r.Dn).ToList();
        try
        {
            var outcome = await basket.AddAsync(dns, cancellationToken).ConfigureAwait(true);
            if (IsDisposed || IsSessionEnded)
            {
                return;
            }

            var (message, attention) = BasketFeedback.Added(Localizer, outcome, loading: 0);
            var log = new PageStatusLog(L.PasteList.Added, outcome.Result.Added);
            Status.Show(attention ? PageStatus.Attention(message, log) : PageStatus.Done(message, log));
        }
        catch (Exception ex) when (ex is OperationCanceledException or SessionEndedException)
        {
            // The window closed or its session ended meanwhile.
        }
        catch (Exception ex) when (ex is DirectoryException or ObjectDisposedException)
        {
            if (!cancellationToken.IsCancellationRequested && !IsDisposed && !IsSessionEnded)
            {
                Status.Show(PageStatus.Error(
                    PageStatusText.Failure(Localizer[L.PasteList.AddFailed], Errors.Translate(ex)), new PageStatusLog(L.PasteList.AddFailed)));
            }
        }
    }

    /// <remarks>The results of the ended session stay visible, but are neither refreshed nor opened.</remarks>
    protected override void OnSessionEnded()
    {
        AddToBasketCommand.Cancel();
        AddToBasketCommand.NotifyCanExecuteChanged();
        NotifyCompare();
        Results.CancelLoad();
        Results.Dispose();
        ShowSessionEnded();
        FindNowCommand.NotifyCanExecuteChanged();
        OpenCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// The status line says that the session of the window ended, for as long as the window is open (the disposed
    /// results list says nothing any more).
    /// </summary>
    private void ShowSessionEnded()
    {
        if (SessionEndedMessage is { } message)
        {
            Status.Show(PageStatus.Error(message, new PageStatusLog(L.WindowSession.Ended), canClose: false));
        }
    }

    partial void OnKindChanged(Option<FindKind> oldValue, Option<FindKind> newValue)
    {
        if (newValue.Value == FindKind.Custom)
        {
            IsRawFilter = true;
        }
        else if (oldValue is { Value: FindKind.Custom })
        {
            // Leaving "Custom search" for a predefined kind: the filter follows kind, name and conditions again.
            IsRawFilter = false;
        }

        RegenerateFilter();
    }

    partial void OnNameTextChanged(string value) => RegenerateFilter();

    partial void OnFilterTextChanged(string value)
    {
        if (!_settingFilter)
        {
            IsRawFilter = true;
        }

        FilterError = value.Trim().Length == 0 || LdapFilter.Validate(LdapFilter.Wrap(value.Trim())) is null ? null : Localizer[L.Views.InvalidFilter];
        FindNowCommand.NotifyCanExecuteChanged();
    }

    protected override void OnCultureChanged()
    {
        base.OnCultureChanged();
        OnPropertyChanged(nameof(SearchBaseText));
        OnPropertyChanged(nameof(CompareDisabledReason));
        Results.NothingLoadedText = Localizer[L.FindStatus.Hint];
        ShowSessionEnded();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            AddToBasketCommand.Cancel();
            Services.Settings.Changed -= OnSettingsChanged;
            foreach (var condition in Conditions)
            {
                condition.Changed -= OnConditionChanged;
            }

            Results.Dispose();
        }
    }

    private void OnConditionChanged(object? sender, EventArgs e) => RegenerateFilter();

    private void OnSettingsChanged(object? sender, EventArgs e) => _ = Services.Dispatcher.RunAsync(() =>
    {
        var show = ShowFilterChips;
        if (!IsDisposed && show != _showFilterChipsTold)
        {
            _showFilterChipsTold = show;
            OnPropertyChanged(nameof(ShowFilterChips));
        }
    });

    /// <summary>Builds the filter from kind, name and conditions (all escaped through <see cref="LdapFilter"/>).</summary>
    private void RegenerateFilter()
    {
        if (IsRawFilter)
        {
            return;
        }

        var parts = new List<string?> { KindFilter(Kind.Value) };
        var name = NameText.Trim();
        if (name.Length > 0)
        {
            parts.Add(LdapFilter.Anr(name));
        }

        parts.AddRange(Conditions.Select(c => c.ToFilter()));
        var present = parts.Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
        var filter = present.Count == 0 ? ListLocation.AllObjectsFilter : LdapFilter.And(present);
        _settingFilter = true;
        try
        {
            FilterText = filter;
        }
        finally
        {
            _settingFilter = false;
        }
    }

    private static string? KindFilter(FindKind kind) => kind switch
    {
        FindKind.UsersContactsGroups => LdapFilter.Or(ObjectKind.User.ToLdapFilter(), ObjectKind.Contact.ToLdapFilter(), ObjectKind.Group.ToLdapFilter()),
        FindKind.Users => ObjectKind.User.ToLdapFilter(),
        FindKind.Groups => ObjectKind.Group.ToLdapFilter(),
        FindKind.Contacts => ObjectKind.Contact.ToLdapFilter(),
        FindKind.Computers => ObjectKind.Computer.ToLdapFilter(),
        FindKind.OrganizationalUnits => ObjectKind.OrganizationalUnit.ToLdapFilter(),
        _ => null,
    };
}
