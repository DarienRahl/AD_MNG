using System.Collections.ObjectModel;
using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Model;
using AdMng.Core.RareTabs;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.PropertySheets;

// The fields of the Dial-in tab (docs/dev/p6-aduc-tabs.md 3.1). Each keeps the settings as read and turns its own part of an
// edit into operations through DialInSettings.OperationsTo, so a part the operator did not change writes nothing.

/// <summary>ADUC's "Network Access Permission": allow, deny or leave it to the NPS network policy (<c>msNPAllowDialin</c>).</summary>
public sealed partial class DialInAccessFieldViewModel : PropertyFieldViewModel
{
    private DialInSettings _original = new();

    internal DialInAccessFieldViewModel(FieldContext context)
        : base(context, Attr.AllowDialin, context.Localizer[L.RareTabs.AccessTitle])
    {
    }

    /// <summary>The pending choice (two-way through <see cref="IsAllow"/>, <see cref="IsDeny"/> and <see cref="IsPolicy"/>).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAllow), nameof(IsDeny), nameof(IsPolicy))]
    public partial DialInAccess SelectedAccess { get; set; }

    public bool IsAllow
    {
        get => SelectedAccess == DialInAccess.Allow;
        set => Choose(value, DialInAccess.Allow);
    }

    public bool IsDeny
    {
        get => SelectedAccess == DialInAccess.Deny;
        set => Choose(value, DialInAccess.Deny);
    }

    public bool IsPolicy
    {
        get => SelectedAccess == DialInAccess.ControlThroughPolicy;
        set => Choose(value, DialInAccess.ControlThroughPolicy);
    }

    partial void OnSelectedAccessChanged(DialInAccess value) => OnEdited();

    protected override void LoadCore(DirectoryObject obj)
    {
        _original = DialInSettings.Read(obj);
        SelectedAccess = _original.Access;
    }

    protected override void RevertCore() => SelectedAccess = _original.Access;

    protected override bool ComputeIsDirty() => SelectedAccess != _original.Access;

    protected override IEnumerable<BatchOperation> CreateOperations() => _original.OperationsTo(_original with { Access = SelectedAccess });

    // A radio button that is switched off says nothing; only the one that is switched on chooses.
    private void Choose(bool isChecked, DialInAccess access)
    {
        if (isChecked)
        {
            SelectedAccess = access;
        }
    }
}

/// <summary>
/// "Callback Options": none, set by the caller, or always to a number (<c>msRADIUSServiceType</c> and
/// <c>msRADIUSCallbackNumber</c>). "Always" needs the number.
/// </summary>
public sealed partial class CallbackFieldViewModel : PropertyFieldViewModel
{
    private DialInSettings _original = new();

    internal CallbackFieldViewModel(FieldContext context)
        : base(context, Attr.RadiusCallbackNumber, context.Localizer[L.RareTabs.CallbackTitle])
    {
        MaxLength = context.MaxLength(Attr.RadiusCallbackNumber);
    }

    /// <summary>The pending choice (two-way through the <c>Is…</c> properties).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNone), nameof(IsSetByCaller), nameof(IsAlways), nameof(IsNumberEnabled))]
    public partial CallbackMode SelectedMode { get; set; }

    /// <summary>The number of "Always callback to".</summary>
    [ObservableProperty]
    public partial string Number { get; set; } = string.Empty;

    /// <summary>Maximum length of the number from the schema, 0 = unlimited.</summary>
    public int MaxLength { get; }

    public bool IsNone
    {
        get => SelectedMode == CallbackMode.None;
        set => Choose(value, CallbackMode.None);
    }

    public bool IsSetByCaller
    {
        get => SelectedMode == CallbackMode.SetByCaller;
        set => Choose(value, CallbackMode.SetByCaller);
    }

    public bool IsAlways
    {
        get => SelectedMode == CallbackMode.Always;
        set => Choose(value, CallbackMode.Always);
    }

    /// <summary>The number box is used only by "Always callback to".</summary>
    public bool IsNumberEnabled => IsEditable && SelectedMode == CallbackMode.Always;

    internal override IReadOnlyList<string> WrittenAttributes => [Attr.RadiusServiceType, Attr.RadiusCallbackNumber];

    partial void OnSelectedModeChanged(CallbackMode value) => OnEdited();

    partial void OnNumberChanged(string value) => OnEdited();

    protected override void OnAccessChanged() => OnPropertyChanged(nameof(IsNumberEnabled));

    protected override void LoadCore(DirectoryObject obj)
    {
        _original = DialInSettings.Read(obj);
        RevertCore();
    }

    protected override void RevertCore()
    {
        SelectedMode = _original.Callback;
        Number = _original.CallbackNumber;
    }

    protected override bool ComputeIsDirty() =>
        SelectedMode != _original.Callback
        // Trimmed on both sides: white space around a stored number is no edit, so it is not rewritten.
        || (SelectedMode == CallbackMode.Always && !string.Equals(Number.Trim(), _original.CallbackNumber.Trim(), StringComparison.Ordinal));

    protected override string? Validate()
    {
        if (SelectedMode != CallbackMode.Always)
        {
            return null;
        }

        var number = Number.Trim();
        if (number.Length == 0)
        {
            return Localizer[L.Fields.Required];
        }

        return Context.TryParse(Attr.RadiusCallbackNumber, number, out _, out var error) ? null : error;
    }

    protected override IEnumerable<BatchOperation> CreateOperations()
    {
        var edited = _original with { Callback = SelectedMode, CallbackNumber = Number.Trim() };
        return edited.IsCallbackNumberMissing ? [] : _original.OperationsTo(edited);
    }

    private void Choose(bool isChecked, CallbackMode mode)
    {
        if (isChecked)
        {
            SelectedMode = mode;
        }
    }
}

/// <summary>"Assign a static IP address" (<c>msRADIUSFramedIPAddress</c>).</summary>
public sealed partial class StaticAddressFieldViewModel : PropertyFieldViewModel
{
    private DialInSettings _original = new();

    internal StaticAddressFieldViewModel(FieldContext context)
        : base(context, Attr.RadiusFramedIpAddress, context.Localizer[L.RareTabs.AddressTitle])
    {
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAddressEnabled))]
    public partial bool IsAssigned { get; set; }

    /// <summary>Dotted IPv4 address (used while <see cref="IsAssigned"/>).</summary>
    [ObservableProperty]
    public partial string Address { get; set; } = string.Empty;

    public bool IsAddressEnabled => IsEditable && IsAssigned;

    partial void OnIsAssignedChanged(bool value) => OnEdited();

    partial void OnAddressChanged(string value) => OnEdited();

    protected override void OnAccessChanged() => OnPropertyChanged(nameof(IsAddressEnabled));

    protected override void LoadCore(DirectoryObject obj)
    {
        _original = DialInSettings.Read(obj);
        RevertCore();
    }

    protected override void RevertCore()
    {
        Address = _original.StaticAddress?.ToString() ?? string.Empty;
        IsAssigned = _original.StaticAddress is not null;
    }

    protected override bool ComputeIsDirty()
    {
        if (IsAssigned != _original.StaticAddress.HasValue)
        {
            return true;
        }

        return IsAssigned && !(FramedIpv4Address.TryParse(Address, out var address) && address == _original.StaticAddress);
    }

    protected override string? Validate() =>
        IsAssigned && !FramedIpv4Address.TryParse(Address, out _) ? Localizer[L.RareTabs.AddressInvalid] : null;

    protected override IEnumerable<BatchOperation> CreateOperations()
    {
        FramedIpv4Address? address = null;
        if (IsAssigned)
        {
            if (!FramedIpv4Address.TryParse(Address, out var parsed))
            {
                return [];
            }

            address = parsed;
        }

        return _original.OperationsTo(_original with { StaticAddress = address });
    }
}

/// <summary>One static route of the Dial-in tab.</summary>
public sealed class FramedRouteRowViewModel
{
    internal FramedRouteRowViewModel(FramedRoute route, ILocalizer localizer)
    {
        Route = route;
        Note = route.IsParsed ? string.Empty : localizer[L.RareTabs.RouteNotRead];
    }

    internal FramedRoute Route { get; }

    /// <summary>That the value has an unknown form, or empty.</summary>
    public string Note { get; }

    /// <summary>False for a stored value of an unknown form: it is shown as <see cref="Text"/> and can only be removed.</summary>
    public bool IsParsed => Route.IsParsed;

    /// <summary>The stored value.</summary>
    public string Text => Route.Text;

    /// <summary>"10.20.0.0/16", or the stored value when it does not parse.</summary>
    public string Destination => Route.IsParsed
        ? string.Create(CultureInfo.InvariantCulture, $"{Route.Destination}/{Route.PrefixLength}")
        : Route.Text;

    public string Gateway => Route.Gateway?.ToString() ?? string.Empty;

    public string Metric => Route.IsParsed ? Route.Metric.ToString(CultureInfo.InvariantCulture) : string.Empty;

    /// <summary>No address in the text.</summary>
    public override string ToString() => $"{nameof(FramedRouteRowViewModel)} {{ IsParsed = {IsParsed} }}";
}

/// <summary>
/// "Static Routes" (<c>msRADIUSFramedRoute</c>, several values): routes are added from their four parts and removed; a stored
/// value of an unknown form stays as it is until it is removed.
/// </summary>
public sealed partial class StaticRoutesFieldViewModel : PropertyFieldViewModel
{
    private DialInSettings _original = new();

    internal StaticRoutesFieldViewModel(FieldContext context)
        : base(context, Attr.RadiusFramedRoute, context.Localizer[L.RareTabs.RoutesTitle])
    {
        Routes.CollectionChanged += (_, _) => OnEdited();
    }

    public ObservableCollection<FramedRouteRowViewModel> Routes { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RemoveCommand))]
    public partial FramedRouteRowViewModel? SelectedRoute { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    public partial string NewDestination { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string NewPrefixLength { get; set; } = string.Empty;

    /// <summary>Empty = 0.0.0.0 (the default gateway of the connection).</summary>
    [ObservableProperty]
    public partial string NewGateway { get; set; } = string.Empty;

    /// <summary>Empty = <see cref="FramedRoute.DefaultMetric"/>.</summary>
    [ObservableProperty]
    public partial string NewMetric { get; set; } = string.Empty;

    /// <summary>Why the route of the input boxes was not added, or null.</summary>
    [ObservableProperty]
    public partial string? NewRouteError { get; private set; }

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private void Add()
    {
        if (!FramedIpv4Address.TryParse(NewDestination, out var destination))
        {
            NewRouteError = Localizer[L.RareTabs.RouteInvalidDestination];
            return;
        }

        if (!int.TryParse(NewPrefixLength.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var prefix) || prefix > 32)
        {
            NewRouteError = Localizer[L.RareTabs.RouteInvalidPrefixLength];
            return;
        }

        var gatewayText = string.IsNullOrWhiteSpace(NewGateway) ? "0.0.0.0" : NewGateway;
        if (!FramedIpv4Address.TryParse(gatewayText, out var gateway))
        {
            NewRouteError = Localizer[L.RareTabs.RouteInvalidGateway];
            return;
        }

        var metric = FramedRoute.DefaultMetric;
        if (!string.IsNullOrWhiteSpace(NewMetric)
            && !int.TryParse(NewMetric.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out metric))
        {
            NewRouteError = Localizer[L.RareTabs.RouteInvalidMetric];
            return;
        }

        var route = FramedRoute.Create(destination, prefix, gateway, metric);
        if (Routes.Any(r => string.Equals(r.Text, route.Text, StringComparison.Ordinal)))
        {
            NewRouteError = Localizer[L.Fields.DuplicateValue];
            return;
        }

        NewRouteError = null;
        Routes.Add(new FramedRouteRowViewModel(route, Localizer));
        NewDestination = NewPrefixLength = NewGateway = NewMetric = string.Empty;
    }

    private bool CanAdd() => IsEditable && !string.IsNullOrWhiteSpace(NewDestination);

    [RelayCommand(CanExecute = nameof(CanRemove))]
    private void Remove()
    {
        if (SelectedRoute is { } selected)
        {
            Routes.Remove(selected);
            SelectedRoute = null;
        }
    }

    private bool CanRemove() => IsEditable && SelectedRoute is not null;

    protected override void OnAccessChanged()
    {
        AddCommand.NotifyCanExecuteChanged();
        RemoveCommand.NotifyCanExecuteChanged();
    }

    protected override void LoadCore(DirectoryObject obj)
    {
        _original = DialInSettings.Read(obj);
        NewDestination = NewPrefixLength = NewGateway = NewMetric = string.Empty;
        NewRouteError = null;
        RevertCore();
    }

    protected override void RevertCore()
    {
        SelectedRoute = null;
        Routes.Clear();
        foreach (var route in _original.Routes)
        {
            Routes.Add(new FramedRouteRowViewModel(route, Localizer));
        }
    }

    protected override bool ComputeIsDirty() =>
        !Routes.Select(r => r.Text).Order(StringComparer.Ordinal)
            .SequenceEqual(_original.Routes.Select(r => r.Text).Order(StringComparer.Ordinal), StringComparer.Ordinal);

    protected override IEnumerable<BatchOperation> CreateOperations() =>
        _original.OperationsTo(_original with { Routes = [.. Routes.Select(r => r.Route)] });
}
