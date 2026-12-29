using System.Collections.Specialized;
using System.Text.Json;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Audit;
using AdMng.Core.Csv;
using AdMng.Core.Directory;
using AdMng.Core.Extraction;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Filters;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.Services;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Views;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Extraction;

/// <summary>
/// Extract values from many objects (README phase 4, design note docs/dev/p4-extract-values.md): the choices (source,
/// object types, conditions, columns, key and format), the read, the live preview and the copy or file of the result, and
/// the saved recipes.
/// </summary>
/// <remarks>
/// <para>The result lives only here, in memory: it is dropped when a new read starts, when the session of the window ends
/// and when the window closes. Changing the format, the key column or a multi-value option rebuilds the table from what was
/// read; changing the source, the types, the conditions or the columns marks the result as outdated, and nothing can be
/// copied or saved until it is read again (a half matching list must not be pasted).</para>
/// <para>Members are UI-thread members. The table and the whole text are built off the UI thread.</para>
/// </remarks>
public sealed partial class ExtractValuesViewModel : WindowViewModelBase, IHasPageStatus
{
    /// <summary>The action of the session log entry written after a copy or a save.</summary>
    public const string SessionLogAction = "ExtractValues";

    private readonly ExtractionRecipeLibrary _library;
    private readonly ViewLibrary _views;
    private readonly FilterLibrary _filters;
    private readonly ICsvCodec _csv;
    private readonly IAuditLog _auditLog;
    private readonly ExtractionRequestFactory _requests;
    private readonly IReadOnlyList<string> _selection;
    private readonly SessionInfo? _info;
    private IReadOnlyList<Option<string>>? _availableAttributes;

    /// <summary>Set while several choices are set at once: the result is looked at once, at the end.</summary>
    private bool _applying;

    /// <summary>
    /// The window turned "Enabled only" off because the chosen saved view lists disabled accounts: it comes back with another
    /// source, unless the operator set it in between.
    /// </summary>
    private bool _enabledOnlyOffForView;

    public ExtractValuesViewModel(
        DialogServices services,
        ExtractionRecipeLibrary library,
        ViewLibrary views,
        FilterLibrary filters,
        ICsvCodec csv,
        IAuditLog auditLog,
        ExtractValuesStart? start = null)
        : base(services)
    {
        _library = library ?? throw new ArgumentNullException(nameof(library));
        _views = views ?? throw new ArgumentNullException(nameof(views));
        _filters = filters ?? throw new ArgumentNullException(nameof(filters));
        _csv = csv ?? throw new ArgumentNullException(nameof(csv));
        _auditLog = auditLog ?? throw new ArgumentNullException(nameof(auditLog));
        _requests = new ExtractionRequestFactory(views, filters);
        _selection = [.. start?.Selection ?? []];
        _info = Session?.Info;
        Status = new PageStatusHolder(Localizer, services.Dispatcher, services.Lists.StatusLog);

        _applying = true;
        var kind = start?.Kind ?? ExtractionSourceKind.Container;
        SourceKind = kind;
        ContainerDn = kind == ExtractionSourceKind.Container ? start?.Dn ?? _info?.DefaultNamingContext : _info?.DefaultNamingContext;
        GroupDn = kind == ExtractionSourceKind.Group ? start?.Dn : null;
        SelectedViewId = start?.ViewId;
        IncludeUsers = true;
        if (kind == ExtractionSourceKind.Selection)
        {
            // The operator picked these objects: none is left out for its type or its account state.
            IncludeComputers = IncludeGroups = IncludeContacts = true;
        }

        EnabledOnly = kind != ExtractionSourceKind.Selection;
        Scope = SearchScope.Subtree;
        Nested = true;
        var delimiter = services.CsvExport.Delimiter;
        CsvDelimiter = delimiter is ';' or ',' or '\t' ? delimiter : ';';
        Headers = true;
        foreach (var chip in Enum.GetValues<QuickFilterKind>())
        {
            var model = new FilterChipViewModel(chip, ChipTitle(chip));
            model.PropertyChanged += OnQuickFilterChanged;
            QuickFilters.Add(model);
        }

        RefreshOptions();
        _applying = false;
        FitEnabledOnlyToSource();

        Columns.CollectionChanged += OnColumnsChanged;
        _library.Changed += OnRecipesChanged;
        _views.Changed += OnViewsChanged;
        _filters.Changed += OnFiltersChanged;
    }

    public override string WindowTitle => Localizer[L.Extraction.WindowTitle];

    /// <inheritdoc/>
    public PageStatusHolder Status { get; }

    // Source -------------------------------------------------------------------------------------------------------

    [ObservableProperty]
    public partial IReadOnlyList<Option<ExtractionSourceKind>> SourceKinds { get; private set; } = [];

    [ObservableProperty]
    public partial ExtractionSourceKind SourceKind { get; set; }

    /// <summary>The container of a container source.</summary>
    [ObservableProperty]
    public partial string? ContainerDn { get; set; }

    public string ContainerText => ContainerDn is { } dn ? AddressResolver.ToDisplayPath(dn) : Localizer[L.Extraction.NotChosen];

    [ObservableProperty]
    public partial IReadOnlyList<Option<SearchScope>> Scopes { get; private set; } = [];

    /// <summary>The container alone or with all sub-OUs.</summary>
    [ObservableProperty]
    public partial SearchScope Scope { get; set; }

    /// <summary>The saved views; one that a recipe names and that is gone stays listed as missing.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<Option<string>> SavedViews { get; private set; } = [];

    [ObservableProperty]
    public partial string? SelectedViewId { get; set; }

    [ObservableProperty]
    public partial string? GroupDn { get; set; }

    public string GroupText => GroupDn is { } dn
        ? DistinguishedName.TryParse(dn, out var name) && !name.IsRoot ? name.Name : dn
        : Localizer[L.Extraction.NotChosen];

    /// <summary>Members of nested groups too.</summary>
    [ObservableProperty]
    public partial bool Nested { get; set; }

    /// <summary>The number of objects selected when the window was opened (a selection source).</summary>
    public int SelectionCount => _selection.Count;

    public string SelectionText => Localizer.Format(L.Extraction.SelectionCount, _selection.Count);

    /// <summary>What the source does not find (members of other domains), or null.</summary>
    public string? SourceNote => SourceKind == ExtractionSourceKind.Group ? Localizer[L.Extraction.OtherDomains] : null;

    // Types and conditions -------------------------------------------------------------------------------------------

    [ObservableProperty]
    public partial bool IncludeUsers { get; set; }

    [ObservableProperty]
    public partial bool IncludeComputers { get; set; }

    [ObservableProperty]
    public partial bool IncludeGroups { get; set; }

    [ObservableProperty]
    public partial bool IncludeContacts { get; set; }

    /// <summary>The chosen object types.</summary>
    public ExtractionObjectTypes Types =>
        (IncludeUsers ? ExtractionObjectTypes.Users : 0)
        | (IncludeComputers ? ExtractionObjectTypes.Computers : 0)
        | (IncludeGroups ? ExtractionObjectTypes.Groups : 0)
        | (IncludeContacts ? ExtractionObjectTypes.Contacts : 0);

    /// <summary>Enabled accounts only (on by default, off for a selection).</summary>
    [ObservableProperty]
    public partial bool EnabledOnly { get; set; }

    /// <summary>The quick filter chips of the lists.</summary>
    public BulkObservableCollection<FilterChipViewModel> QuickFilters { get; } = [];

    /// <summary>The saved filters of the filter builder.</summary>
    public BulkObservableCollection<ExtractionSavedFilterViewModel> SavedFilterChoices { get; } = [];

    // Columns ----------------------------------------------------------------------------------------------------------

    /// <summary>The chosen columns, in the order they are written.</summary>
    public BulkObservableCollection<ExtractionColumnViewModel> Columns { get; } = [];

    /// <summary>The attribute name typed or picked for <see cref="AddColumnCommand"/>.</summary>
    [ObservableProperty]
    public partial string NewColumnName { get; set; } = string.Empty;

    /// <summary>The common values for the chosen types that this domain has.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<Option<ExtractionColumn>> SuggestedColumns { get; private set; } = [];

    /// <summary>
    /// Every attribute of the schema that can be extracted (secret, confidential and binary ones are left out), sorted by
    /// LDAP name and shown with it first, so that typing a whole name in an editable list completes to that attribute and
    /// not to a longer one.
    /// </summary>
    public IReadOnlyList<Option<string>> AvailableAttributes => _availableAttributes ??= CreateAttributeOptions();

    [ObservableProperty]
    public partial IReadOnlyList<Option<ExtractionKeyColumn>> KeyColumns { get; private set; } = [];

    [ObservableProperty]
    public partial ExtractionKeyColumn KeyColumn { get; set; }

    // Format -------------------------------------------------------------------------------------------------------------

    [ObservableProperty]
    public partial IReadOnlyList<Option<ExtractionFormatKind>> FormatKinds { get; private set; } = [];

    [ObservableProperty]
    public partial ExtractionFormatKind FormatKind { get; set; }

    /// <summary>The separator of <see cref="ExtractionFormatKind.CustomList"/>.</summary>
    [ObservableProperty]
    public partial string Separator { get; set; } = string.Empty;

    /// <summary>Rows per batch; 0 = none.</summary>
    [ObservableProperty]
    public partial int BatchSize { get; set; }

    /// <summary>The header line of a tab table.</summary>
    [ObservableProperty]
    public partial bool Headers { get; set; }

    [ObservableProperty]
    public partial IReadOnlyList<Option<char>> CsvDelimiters { get; private set; } = [];

    [ObservableProperty]
    public partial char CsvDelimiter { get; set; }

    /// <summary>The format as chosen now.</summary>
    public ExtractionFormat Format => new()
    {
        Kind = FormatKind,
        Separator = Separator,
        BatchSize = Math.Clamp(BatchSize, 0, ExtractionRecipe.MaxBatchSize),
        Headers = Headers,
        CsvDelimiter = CsvDelimiter,
    };

    /// <summary>The counts only: no DN, name or value.</summary>
    public override string ToString() => $"ExtractValuesViewModel({Columns.Count} columns, {_table?.Rows.Count ?? 0} rows)";

    // Commands -----------------------------------------------------------------------------------------------------------

    /// <summary>Adds the attribute typed or picked in <paramref name="attribute"/> (<see cref="NewColumnName"/> when null).</summary>
    [RelayCommand]
    private void AddColumn(string? attribute)
    {
        var name = (attribute ?? NewColumnName)?.Trim() ?? string.Empty;
        if (name.Length == 0)
        {
            return;
        }

        var column = name.Equals(Attr.DistinguishedName, StringComparison.OrdinalIgnoreCase)
            ? new ExtractionColumn(ExtractionColumnKind.DistinguishedName)
            : name.Equals(Attr.CanonicalName, StringComparison.OrdinalIgnoreCase)
                ? new ExtractionColumn(ExtractionColumnKind.CanonicalPath)
                : ExtractionColumn.Of(OpenedSessionSchema?.FindAttribute(name)?.LdapName ?? name);
        if (column.Kind == ExtractionColumnKind.Attribute
            && (OpenedSessionSchema is not { } schema || !ExtractionAttributes.IsAvailable(column.Attribute, schema)))
        {
            Refuse(L.Extraction.ColumnUnavailable, name);
            return;
        }

        if (Add(column))
        {
            NewColumnName = string.Empty;
        }
    }

    [RelayCommand]
    private void AddSuggestedColumn(Option<ExtractionColumn>? suggestion)
    {
        if (suggestion is not null)
        {
            Add(suggestion.Value);
        }
    }

    [RelayCommand]
    private void RemoveColumn(ExtractionColumnViewModel? column)
    {
        if (column is not null)
        {
            Columns.Remove(column);
        }
    }

    [RelayCommand]
    private void MoveColumnUp(ExtractionColumnViewModel? column) => Move(column, -1);

    [RelayCommand]
    private void MoveColumnDown(ExtractionColumnViewModel? column) => Move(column, 1);

    private bool CanPick() => !IsSessionEnded && Session is not null;

    [RelayCommand(CanExecute = nameof(CanPick))]
    private async Task PickContainerAsync()
    {
        if (Session is not { } session)
        {
            return;
        }

        var dn = await Services.Dialogs.PickContainerAsync(session, ContainerDn).ConfigureAwait(true);
        if (dn is not null && !IsSessionEnded)
        {
            ContainerDn = dn;
        }
    }

    [RelayCommand(CanExecute = nameof(CanPick))]
    private async Task PickGroupAsync()
    {
        if (Session is not { } session)
        {
            return;
        }

        var picked = await Services.Dialogs.PickObjectsAsync(session, [ObjectKind.Group], multiSelect: false).ConfigureAwait(true);
        if (picked.Count > 0 && !IsSessionEnded)
        {
            GroupDn = picked[0];
        }
    }

    [RelayCommand]
    private Task CloseWindowAsync() => CloseByOperatorAsync(false);

    // Choices --------------------------------------------------------------------------------------------------------------

    /// <summary>The choices of the window as a recipe (the request factory and the recipes take it).</summary>
    private ExtractionRecipe CurrentChoices() => new()
    {
        Name = RecipeName,
        Source = new ExtractionRecipeSource
        {
            Kind = SourceKind,
            Dn = SourceKind switch
            {
                ExtractionSourceKind.Container => Portable(ContainerDn),
                ExtractionSourceKind.Group => Portable(GroupDn),
                _ => null,
            },
            ViewId = SourceKind == ExtractionSourceKind.SavedView ? SelectedViewId : null,
            Scope = Scope,
            Nested = Nested,
        },
        Types = Types,
        EnabledOnly = EnabledOnly,
        QuickFilters = [.. QuickFilters.Where(c => c.IsActive).Select(c => c.Kind)],
        SavedFilters = [.. SavedFilterChoices.Where(f => f.IsSelected).Select(f => f.Id)],
        Columns = [.. Columns.Select(c => c.ToColumn())],
        Key = KeyColumn,
        Format = Format,
    };

    private string? Portable(string? dn) => dn is null || _info is null ? dn : SavedView.ToPortableDn(dn, _info.DefaultNamingContext);

    /// <summary>
    /// What decides which objects and values are read - the source, types, conditions and columns, and the definitions of
    /// the saved view and filters they name. The format, key column and multi-value options are not part of it.
    /// </summary>
    private string Signature(ExtractionRecipe choices)
    {
        var view = choices.Source.Kind == ExtractionSourceKind.SavedView ? _views.FindView(choices.Source.ViewId ?? string.Empty) : null;
        var filterIds = choices.SavedFilters.Concat(view?.SavedFilters ?? []).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
        return JsonSerializer.Serialize(
            new
            {
                choices.Source,
                choices.Types,
                choices.EnabledOnly,
                Quick = choices.QuickFilters.Order().ToList(),
                Columns = choices.Columns.Select(c => new { c.Kind, c.Attribute }).ToList(),
                View = view,
                Filters = filterIds.Select(_filters.Find).ToList(),
            },
            JsonSettingsStore.SerializerOptions);
    }

    private bool Add(ExtractionColumn column)
    {
        if (Columns.Any(c => c.IsSameAs(column)))
        {
            Refuse(L.Extraction.DuplicateColumn, HeaderOf(column));
            return false;
        }

        Columns.Add(CreateColumn(column));
        return true;
    }

    private ExtractionColumnViewModel CreateColumn(ExtractionColumn column)
    {
        var multi = column.Kind == ExtractionColumnKind.Attribute
            && column.Attribute is { } attribute
            && OpenedSessionSchema?.FindAttribute(attribute) is { IsSingleValued: false };
        return new ExtractionColumnViewModel(column, HeaderOf(column), multi, OnMultivalueChanged);
    }

    private void Move(ExtractionColumnViewModel? column, int delta)
    {
        if (column is null)
        {
            return;
        }

        var index = Columns.IndexOf(column);
        var target = index + delta;
        if (index >= 0 && target >= 0 && target < Columns.Count)
        {
            Columns.Move(index, target);
        }
    }

    /// <summary>The name of a column as the window and a tab table show it.</summary>
    private string HeaderOf(ExtractionColumn column) => column.Kind switch
    {
        ExtractionColumnKind.DomainLogon => Localizer[L.Copy.DomainLogin],
        ExtractionColumnKind.DistinguishedName => Localizer[L.Copy.DistinguishedName],
        ExtractionColumnKind.CanonicalPath => Localizer[L.Copy.CanonicalPath],
        _ => Localizer.AttributeName(column.Attribute!, OpenedSessionSchema),
    };

    private void Refuse(string key, params object[] args) =>
        Say(PageStatus.Attention(args.Length == 0 ? Localizer[key] : Localizer.Format(key, args), new PageStatusLog(key)));

    /// <summary>
    /// Says something about the choices or the recipes: on the status line - or, while a read or a save has the line, as a
    /// toast. Showing it on the line would end that operation and throw away its result or its file.
    /// </summary>
    private void Say(PageStatus status)
    {
        if (Status.IsWorking)
        {
            var severity = status.Kind == PageStatusKind.Done ? NotificationSeverity.Success : NotificationSeverity.Warning;
            Services.Notifications.Show(severity, status.Message);
            return;
        }

        Status.Show(status);
    }

    private void OnMultivalueChanged(ExtractionColumnViewModel changed)
    {
        if (changed.OneRowPerValue)
        {
            // One column only: two would give every combination of their values.
            foreach (var other in Columns.Where(c => c != changed))
            {
                other.OneRowPerValue = false;
            }
        }

        FormatChanged();
    }

    private void OnColumnsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        UpdateKeyColumns();
        ChoicesChanged();
    }

    private void OnQuickFilterChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(FilterChipViewModel.IsActive) || sender is not FilterChipViewModel chip)
        {
            return;
        }

        if (chip.IsActive && chip.Kind == QuickFilterKind.Disabled)
        {
            // "Enabled only" and "disabled" together match nothing.
            _enabledOnlyOffForView = false;
            EnabledOnly = false;
        }

        ChoicesChanged();
    }

    private void OnSavedFilterChoiceChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => ChoicesChanged();

    partial void OnSourceKindChanged(ExtractionSourceKind value)
    {
        OnPropertyChanged(nameof(SourceNote));
        FitEnabledOnlyToSource();
        ChoicesChanged();
    }

    partial void OnContainerDnChanged(string? value)
    {
        OnPropertyChanged(nameof(ContainerText));
        ChoicesChanged();
    }

    partial void OnScopeChanged(SearchScope value) => ChoicesChanged();

    partial void OnSelectedViewIdChanged(string? value)
    {
        FitEnabledOnlyToSource();
        ChoicesChanged();
    }

    partial void OnGroupDnChanged(string? value)
    {
        OnPropertyChanged(nameof(GroupText));
        ChoicesChanged();
    }

    partial void OnNestedChanged(bool value) => ChoicesChanged();

    partial void OnIncludeUsersChanged(bool value) => TypesChanged();

    partial void OnIncludeComputersChanged(bool value) => TypesChanged();

    partial void OnIncludeGroupsChanged(bool value) => TypesChanged();

    partial void OnIncludeContactsChanged(bool value) => TypesChanged();

    partial void OnEnabledOnlyChanged(bool value)
    {
        _enabledOnlyOffForView = false;
        if (value && DisabledChip is { IsActive: true } disabled)
        {
            disabled.IsActive = false;
        }

        ChoicesChanged();
    }

    private FilterChipViewModel? DisabledChip => QuickFilters.FirstOrDefault(c => c.Kind == QuickFilterKind.Disabled);

    /// <summary>
    /// "Enabled only" and a saved view whose filter chips list disabled accounts together read nothing: the window turns it
    /// off, and on again with another source (not while the window's own Disabled chip is on).
    /// </summary>
    private void FitEnabledOnlyToSource()
    {
        if (_applying)
        {
            return;
        }

        var disabledView = SourceKind == ExtractionSourceKind.SavedView
            && SelectedViewId is { } id
            && _views.FindView(id)?.QuickFilters?.Contains(QuickFilterKind.Disabled) == true;
        if (disabledView && EnabledOnly)
        {
            EnabledOnly = false;
            _enabledOnlyOffForView = true;
        }
        else if (!disabledView && _enabledOnlyOffForView && DisabledChip is not { IsActive: true })
        {
            EnabledOnly = true;
        }
    }

    partial void OnKeyColumnChanged(ExtractionKeyColumn value) => FormatChanged();

    partial void OnFormatKindChanged(ExtractionFormatKind value) => FormatChanged();

    partial void OnSeparatorChanged(string value) => FormatChanged();

    partial void OnBatchSizeChanged(int value) => FormatChanged();

    partial void OnHeadersChanged(bool value) => FormatChanged();

    partial void OnCsvDelimiterChanged(char value) => FormatChanged();

    private void TypesChanged()
    {
        OnPropertyChanged(nameof(Types));
        if (_applying)
        {
            return;
        }

        UpdateSuggestions();
        ChoicesChanged();
    }

    // Options --------------------------------------------------------------------------------------------------------------

    /// <summary>Every list of choices in the current language; the chosen values stay.</summary>
    private void RefreshOptions()
    {
        SourceKinds =
        [
            new(ExtractionSourceKind.Container, Localizer[L.Extraction.SourceContainer]),
            new(ExtractionSourceKind.SavedView, Localizer[L.Extraction.SourceSavedView]),
            new(ExtractionSourceKind.Group, Localizer[L.Extraction.SourceGroup]),
            new(ExtractionSourceKind.Selection, Localizer[L.Extraction.SourceSelection]),
        ];
        Scopes =
        [
            new(SearchScope.OneLevel, Localizer[DisplayNames.ScopeKey(SearchScope.OneLevel)]),
            new(SearchScope.Subtree, Localizer[DisplayNames.ScopeKey(SearchScope.Subtree)]),
        ];
        FormatKinds =
        [
            new(ExtractionFormatKind.SemicolonList, Localizer[L.Extraction.FormatSemicolon]),
            new(ExtractionFormatKind.Lines, Localizer[L.Extraction.FormatLines]),
            new(ExtractionFormatKind.CommaList, Localizer[L.Extraction.FormatComma]),
            new(ExtractionFormatKind.CustomList, Localizer[L.Extraction.FormatCustom]),
            new(ExtractionFormatKind.Table, Localizer[L.Extraction.FormatTable]),
            new(ExtractionFormatKind.Csv, Localizer[L.Extraction.FormatCsv]),
        ];
        CsvDelimiters =
        [
            new(';', Localizer[DisplayNames.CsvSeparatorKey(CsvSeparatorChoice.Semicolon)]),
            new(',', Localizer[DisplayNames.CsvSeparatorKey(CsvSeparatorChoice.Comma)]),
            new('\t', Localizer[DisplayNames.CsvSeparatorKey(CsvSeparatorChoice.Tab)]),
        ];
        foreach (var chip in QuickFilters)
        {
            chip.Title = ChipTitle(chip.Kind);
        }

        foreach (var column in Columns)
        {
            column.Header = HeaderOf(column.ToColumn());
        }

        _availableAttributes = null;
        OnPropertyChanged(nameof(AvailableAttributes));
        UpdateViewOptions();
        UpdateSavedFilterOptions();
        UpdateKeyColumns();
        UpdateSuggestions();
        UpdateRecipeOptions();

        // A combo box loses its selection when its items are replaced: it reads the value again.
        OnPropertyChanged(nameof(SourceKind));
        OnPropertyChanged(nameof(Scope));
        OnPropertyChanged(nameof(FormatKind));
        OnPropertyChanged(nameof(CsvDelimiter));
    }

    private string ChipTitle(QuickFilterKind kind) => kind switch
    {
        QuickFilterKind.Inactive => Localizer.Format(DisplayNames.ChipKey(kind), Services.Settings.Current.InactiveDays),
        QuickFilterKind.Expiring => Localizer.Format(DisplayNames.ChipKey(kind), Services.Settings.Current.ExpiringDays),
        _ => Localizer[DisplayNames.ChipKey(kind)],
    };

    private void UpdateViewOptions()
    {
        var selected = SelectedViewId;
        var options = _views.SavedViews
            .OrderBy(v => v.Name, StringComparer.Create(Localizer.Culture, ignoreCase: true))
            .Select(v => new Option<string>(v.Id, v.Name))
            .ToList();
        if (selected is not null && _views.FindView(selected) is null)
        {
            options.Insert(0, new Option<string>(selected, Localizer[L.Extraction.MissingView]));
        }

        SavedViews = options;

        // A combo box clears its selection when its items are replaced.
        SelectedViewId = selected;
    }

    private void UpdateSavedFilterOptions()
    {
        var selected = SavedFilterChoices.Where(f => f.IsSelected).Select(f => f.Id).ToHashSet(StringComparer.Ordinal);
        SetSavedFilterChoices(selected);
    }

    private void SetSavedFilterChoices(IReadOnlySet<string> selected)
    {
        foreach (var choice in SavedFilterChoices)
        {
            choice.PropertyChanged -= OnSavedFilterChoiceChanged;
        }

        var choices = _filters.Filters
            .OrderBy(f => f.Name, StringComparer.Create(Localizer.Culture, ignoreCase: true))
            .Select(f => new ExtractionSavedFilterViewModel(f.Id, f.Name, isMissing: false, selected.Contains(f.Id)))
            .Concat(selected.Where(id => _filters.Find(id) is null)
                .Order(StringComparer.Ordinal)
                .Select(id => new ExtractionSavedFilterViewModel(id, Localizer[L.Extraction.MissingFilter], isMissing: true, isSelected: true)))
            .ToList();
        foreach (var choice in choices)
        {
            choice.PropertyChanged += OnSavedFilterChoiceChanged;
        }

        SavedFilterChoices.ReplaceAll(choices);
    }

    private void UpdateKeyColumns()
    {
        bool Chosen(string attribute) => Columns.Any(c => c.Kind == ExtractionColumnKind.Attribute
            && string.Equals(c.Attribute, attribute, StringComparison.OrdinalIgnoreCase));
        var options = new List<Option<ExtractionKeyColumn>> { new(ExtractionKeyColumn.None, Localizer[L.Extraction.KeyNone]) };

        // The same attribute as key and value column would give a CSV with two equal headers.
        if (!Columns.Any(c => c.Kind == ExtractionColumnKind.DistinguishedName))
        {
            options.Add(new(ExtractionKeyColumn.DistinguishedName, Localizer[L.Copy.DistinguishedName]));
        }

        if (!Chosen(Attr.SamAccountName))
        {
            options.Add(new(ExtractionKeyColumn.SamAccountName, Localizer[L.Copy.Login]));
        }

        var key = KeyColumn;
        KeyColumns = options;
        KeyColumn = options.Any(o => o.Value == key) ? key : ExtractionKeyColumn.None;

        // As for the other combo boxes: the items were replaced, also when the key column stays.
        OnPropertyChanged(nameof(KeyColumn));
    }

    private void UpdateSuggestions()
    {
        var netbios = !string.IsNullOrWhiteSpace(_info?.DomainNetBiosName);
        SuggestedColumns = OpenedSessionSchema is not { } schema
            ? []
            : [.. ExtractionAttributes.Suggested(Types, schema)
                .Where(c => c.Kind != ExtractionColumnKind.DomainLogon || netbios)
                .Select(c => new Option<ExtractionColumn>(c, HeaderOf(c)))];
    }

    private IReadOnlyList<Option<string>> CreateAttributeOptions()
    {
        if (OpenedSessionSchema is not { } schema)
        {
            return [];
        }

        return [.. schema.Attributes
            .Where(a => ExtractionAttributes.IsAvailable(a.LdapName, schema))
            .Select(a =>
            {
                var name = Localizer.AttributeName(a.LdapName, schema);
                return new Option<string>(a.LdapName, string.Equals(name, a.LdapName, StringComparison.OrdinalIgnoreCase) ? a.LdapName : $"{a.LdapName} – {name}");
            })
            .OrderBy(o => o.Value, StringComparer.OrdinalIgnoreCase)];
    }

    // Events ---------------------------------------------------------------------------------------------------------------

    private void OnViewsChanged(object? sender, EventArgs e) => _ = Services.Dispatcher.RunAsync(() =>
    {
        if (!IsDisposed)
        {
            UpdateViewOptions();
            FitEnabledOnlyToSource();
            ChoicesChanged();
        }
    });

    private void OnFiltersChanged(object? sender, EventArgs e) => _ = Services.Dispatcher.RunAsync(() =>
    {
        if (!IsDisposed)
        {
            UpdateSavedFilterOptions();
            ChoicesChanged();
        }
    });

    private void OnRecipesChanged(object? sender, EventArgs e) => _ = Services.Dispatcher.RunAsync(() =>
    {
        if (!IsDisposed)
        {
            UpdateRecipeOptions();
        }
    });

    protected override void OnCultureChanged()
    {
        base.OnCultureChanged();
        _applying = true;
        RefreshOptions();
        _applying = false;
        OnPropertyChanged(nameof(ContainerText));
        OnPropertyChanged(nameof(GroupText));
        OnPropertyChanged(nameof(SelectionText));
        OnPropertyChanged(nameof(SourceNote));
        _ = RefreshAsync();
        UpdateLasting();
    }

    protected override void OnSessionEnded()
    {
        _read?.Cancel();
        DropResult();
        UpdateLasting();
        NotifyCommands();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _library.Changed -= OnRecipesChanged;
            _views.Changed -= OnViewsChanged;
            _filters.Changed -= OnFiltersChanged;
            _read?.Cancel();
            DropResult();
        }
    }
}
