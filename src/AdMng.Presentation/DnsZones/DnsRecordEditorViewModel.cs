using System.Globalization;
using AdMng.Core.DnsZones;
using AdMng.Core.DnsZones.Changes;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.DnsZones;

/// <summary>
/// "Add record" and "Change record" (docs/dev/n2-dns-writes.md 6): the name, the type, the data and the TTL of one record,
/// checked while typed with the rules of the planner (<see cref="DnsRecordRules"/>). A change keeps the name and the type.
/// OK builds a <see cref="Result"/>; nothing is read or written here – the planner reads the zone again and checks what
/// only the directory knows (conflicts, rights, protected names). It holds directory data: <see cref="ToString"/> shows the
/// type only. Properties without a field for the chosen type have no error.
/// </summary>
public sealed partial class DnsRecordEditorViewModel : WindowViewModelBase
{
    private readonly DnsZone _zone;
    private readonly DnsNode? _node;
    private readonly DnsRecord? _record;

    /// <summary>A new record of <paramref name="zone"/>.</summary>
    /// <param name="services">The window's dialog services.</param>
    /// <param name="zone">The zone the record is added to.</param>
    /// <param name="proposedTtl">
    /// The minimum TTL of the zone's SOA record (3600 without one), put into the TTL field; null when it is not known – the
    /// field stays empty and the planner takes it.
    /// </param>
    public DnsRecordEditorViewModel(DialogServices services, DnsZone zone, uint? proposedTtl)
        : base(services)
    {
        _zone = zone ?? throw new ArgumentNullException(nameof(zone));
        SelectedType = zone.Kind == DnsZoneKind.Reverse ? DnsRecordType.PTR : DnsRecordType.A;
        TtlText = Number(proposedTtl);
        PreferenceText = "10";
        PriorityText = "0";
        WeightText = "0";
    }

    /// <summary>A change of <paramref name="record"/> of the name <paramref name="node"/>.</summary>
    /// <param name="services">The window's dialog services.</param>
    /// <param name="zone">The zone of the record.</param>
    /// <param name="node">The name of the record.</param>
    /// <param name="record">The record as read.</param>
    /// <param name="spec">Its data (<see cref="DnsRecordSpec.TryDecode"/>): a record without one cannot be changed.</param>
    public DnsRecordEditorViewModel(DialogServices services, DnsZone zone, DnsNode node, DnsRecord record, DnsRecordSpec spec)
        : this(services, zone, record?.TtlSeconds)
    {
        _node = node ?? throw new ArgumentNullException(nameof(node));
        _record = record ?? throw new ArgumentNullException(nameof(record));
        ArgumentNullException.ThrowIfNull(spec);
        Name = node.Name;
        SelectedType = spec.Type;
        switch (spec)
        {
            case DnsAddressSpec address:
                AddressText = address.Address.ToString();
                break;
            case DnsHostSpec host:
                TargetText = host.Target;
                break;
            case DnsMxSpec mx:
                PreferenceText = Number(mx.Preference);
                TargetText = mx.Exchange;
                break;
            case DnsSrvSpec srv:
                PriorityText = Number(srv.Priority);
                WeightText = Number(srv.Weight);
                PortText = Number(srv.Port);
                TargetText = srv.Target;
                break;
            case DnsTextSpec text:
                StringsText = Join(text.Strings);
                break;
        }
    }

    public override string WindowTitle => Localizer.Format(IsChange ? L.DnsZones.EditorChangeTitle : L.DnsZones.EditorAddTitle, _zone.Name);

    /// <summary>The window changes a record that exists: the name and the type are fixed.</summary>
    public bool IsChange => _record is not null;

    /// <summary>The window adds a record: the name and the type can be chosen.</summary>
    public bool IsAdd => !IsChange;

    public string ZoneName => _zone.Name;

    /// <summary>The types that can be chosen.</summary>
    public IReadOnlyList<DnsRecordType> Types => DnsRecordRules.EditableTypes;

    [ObservableProperty]
    public partial DnsRecordType SelectedType { get; set; }

    /// <summary>Relative to the zone; empty or <c>@</c> is the zone itself. In a reverse zone also an IP address.</summary>
    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AddressText { get; set; } = string.Empty;

    /// <summary>The full host name of a CNAME, PTR, MX or SRV record.</summary>
    [ObservableProperty]
    public partial string TargetText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PreferenceText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PriorityText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string WeightText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PortText { get; set; } = string.Empty;

    /// <summary>The strings of a TXT record, one per line; a final line break ends the last line.</summary>
    [ObservableProperty]
    public partial string StringsText { get; set; } = string.Empty;

    /// <summary>Seconds; empty takes the zone's minimum TTL (a change: the old TTL).</summary>
    [ObservableProperty]
    public partial string TtlText { get; set; } = string.Empty;

    // ---- What the chosen type has ------------------------------------------------------------------------------------

    /// <summary>A or AAAA: the address field.</summary>
    public bool IsAddress => SelectedType is DnsRecordType.A or DnsRecordType.AAAA;

    /// <summary>CNAME, PTR, MX or SRV: the host name field.</summary>
    public bool HasTarget => SelectedType is DnsRecordType.CNAME or DnsRecordType.PTR or DnsRecordType.MX or DnsRecordType.SRV;

    /// <summary>MX: the preference field.</summary>
    public bool IsMx => SelectedType == DnsRecordType.MX;

    /// <summary>SRV: the priority, weight and port fields.</summary>
    public bool IsSrv => SelectedType == DnsRecordType.SRV;

    /// <summary>TXT: the strings field.</summary>
    public bool IsText => SelectedType == DnsRecordType.TXT;

    public string AddressLabel => Localizer[SelectedType == DnsRecordType.AAAA ? L.DnsZones.EditorIPv6 : L.DnsZones.EditorIPv4];

    public string TargetLabel => Localizer[SelectedType switch
    {
        DnsRecordType.PTR => L.DnsZones.EditorTargetPtr,
        DnsRecordType.MX => L.DnsZones.EditorTargetMx,
        DnsRecordType.SRV => L.DnsZones.EditorTargetSrv,
        _ => L.DnsZones.EditorTargetCname,
    }];

    public string NameHint => Localizer[_zone.Kind == DnsZoneKind.Reverse ? L.DnsZones.EditorNameHintReverse : L.DnsZones.EditorNameHint];

    /// <summary>The full name the record will have; empty while the name is not valid.</summary>
    public string FullName => _node?.FullName
        ?? (DnsRecordRules.TryNormalizeName(_zone, Name, out var name) ? DnsRecordRules.FullName(name, _zone.Name) : string.Empty);

    // ---- Why a field is not accepted (null when it is, or when the type has no such field) ----------------------------

    public string? NameError => IsChange || DnsRecordRules.TryNormalizeName(_zone, Name, out _) ? null : Localizer[L.DnsZones.EditorNameInvalid];

    public string? AddressError => SelectedType switch
    {
        DnsRecordType.A => DnsRecordRules.TryParseIPv4(AddressText, out _) ? null : Localizer[L.DnsZones.EditorIPv4Invalid],
        DnsRecordType.AAAA => DnsRecordRules.TryParseIPv6(AddressText, out _) ? null : Localizer[L.DnsZones.EditorIPv6Invalid],
        _ => null,
    };

    public string? TargetError => !HasTarget || DnsRecordRules.TryNormalizeTarget(TargetText, IsSrv, out _)
        ? null
        : Localizer[IsSrv ? L.DnsZones.EditorTargetInvalidSrv : L.DnsZones.EditorTargetInvalid];

    public string? PreferenceError => NumberError(IsMx, PreferenceText);

    public string? PriorityError => NumberError(IsSrv, PriorityText);

    public string? WeightError => NumberError(IsSrv, WeightText);

    public string? PortError => NumberError(IsSrv, PortText);

    public string? StringsError
    {
        get
        {
            if (!IsText)
            {
                return null;
            }

            if (StringsText.Length == 0)
            {
                return Localizer[L.DnsZones.EditorStringsRequired];
            }

            return DnsRecordRules.AreValidStrings(Split(StringsText)) ? null : Localizer[L.DnsZones.EditorStringsInvalid];
        }
    }

    public string? TtlError => TryParseTtl(out _) ? null : Localizer[L.DnsZones.EditorTtlInvalid];

    /// <summary>The request (set by OK).</summary>
    public DnsRecordRequest? Result { get; private set; }

    [RelayCommand(CanExecute = nameof(CanOk))]
    private void Ok()
    {
        if (!CanOk() || Spec() is not { } spec || !TryParseTtl(out var ttl))
        {
            return;
        }

        var title = Localizer.Format(IsChange ? L.DnsZones.ChangeTitle : L.DnsZones.AddTitle, FullName, DnsRecordTypes.Name(spec.Type));
        if (_record is { } record && _node is { } node)
        {
            Result = DnsRecordRequest.Change(_zone.Dn, node.Dn, record.Raw, spec, ttl) with { Title = title };
        }
        else if (DnsRecordRules.TryNormalizeName(_zone, Name, out var name))
        {
            Result = DnsRecordRequest.Add(_zone.Dn, name, spec, ttl) with { Title = title };
        }

        if (Result is not null)
        {
            RequestClose(true);
        }
    }

    private bool CanOk() => !IsSessionEnded
        && NameError is null && AddressError is null && TargetError is null && PreferenceError is null && PriorityError is null
        && WeightError is null && PortError is null && StringsError is null && TtlError is null;

    [RelayCommand]
    private void Cancel() => RequestClose(false);

    protected override void OnSessionEnded() => OkCommand.NotifyCanExecuteChanged();

    protected override void OnCultureChanged()
    {
        base.OnCultureChanged();

        // Every label and message is built when asked.
        OnPropertyChanged(string.Empty);
    }

    partial void OnSelectedTypeChanged(DnsRecordType value)
    {
        foreach (var property in new[]
        {
            nameof(IsAddress), nameof(HasTarget), nameof(IsMx), nameof(IsSrv), nameof(IsText), nameof(AddressLabel), nameof(TargetLabel),
        })
        {
            OnPropertyChanged(property);
        }

        Validate();
    }

    partial void OnNameChanged(string value)
    {
        OnPropertyChanged(nameof(FullName));
        Validate();
    }

    partial void OnAddressTextChanged(string value) => Validate();

    partial void OnTargetTextChanged(string value) => Validate();

    partial void OnPreferenceTextChanged(string value) => Validate();

    partial void OnPriorityTextChanged(string value) => Validate();

    partial void OnWeightTextChanged(string value) => Validate();

    partial void OnPortTextChanged(string value) => Validate();

    partial void OnStringsTextChanged(string value) => Validate();

    partial void OnTtlTextChanged(string value) => Validate();

    /// <summary>The type only (no directory data).</summary>
    public override string ToString() => $"DnsRecordEditor({(IsChange ? "change" : "add")}, {DnsRecordTypes.Name(SelectedType)})";

    /// <summary>The lines of the text: a final line break ends the last line and is no string of its own.</summary>
    private static string[] Split(string text)
    {
        var lines = text.ReplaceLineEndings("\n");
        return (lines.EndsWith('\n') ? lines[..^1] : lines).Split('\n');
    }

    /// <summary>The inverse of <see cref="Split"/>: an empty last string keeps its line.</summary>
    private static string Join(IReadOnlyList<string> strings) => string.Join('\n', strings) + (strings[^1].Length == 0 ? "\n" : string.Empty);

    private static string Number(uint? value) => value?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

    private static bool TryParseNumber(string text, out ushort value) =>
        ushort.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value);

    private string? NumberError(bool used, string text) =>
        !used || TryParseNumber(text, out _) ? null : Localizer[L.DnsZones.EditorNumberInvalid];

    private bool TryParseTtl(out uint? seconds)
    {
        seconds = null;
        var text = TtlText.Trim();
        if (text.Length == 0)
        {
            return true;
        }

        if (!uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) || !DnsRecordRules.IsValidTtl(value))
        {
            return false;
        }

        seconds = value;
        return true;
    }

    /// <summary>The data as typed, or null while it is not valid.</summary>
    private DnsRecordSpec? Spec()
    {
        switch (SelectedType)
        {
            case DnsRecordType.A:
                return DnsRecordRules.TryParseIPv4(AddressText, out var v4) ? new DnsAddressSpec(v4) : null;
            case DnsRecordType.AAAA:
                return DnsRecordRules.TryParseIPv6(AddressText, out var v6) ? new DnsAddressSpec(v6) : null;
            case DnsRecordType.CNAME or DnsRecordType.PTR:
                return DnsRecordRules.TryNormalizeTarget(TargetText, allowRoot: false, out var host)
                    ? new DnsHostSpec(SelectedType, host)
                    : null;
            case DnsRecordType.MX:
                return TryParseNumber(PreferenceText, out var preference)
                    && DnsRecordRules.TryNormalizeTarget(TargetText, allowRoot: false, out var exchange)
                        ? new DnsMxSpec(preference, exchange)
                        : null;
            case DnsRecordType.SRV:
                return TryParseNumber(PriorityText, out var priority) && TryParseNumber(WeightText, out var weight)
                    && TryParseNumber(PortText, out var port) && DnsRecordRules.TryNormalizeTarget(TargetText, allowRoot: true, out var target)
                        ? new DnsSrvSpec(priority, weight, port, target)
                        : null;
            case DnsRecordType.TXT:
                var strings = StringsText.Length == 0 ? [] : Split(StringsText);
                return DnsRecordRules.AreValidStrings(strings) ? new DnsTextSpec(strings) : null;
            default:
                return null;
        }
    }

    /// <summary>Something that decides whether OK works changed: the messages and the button are evaluated again.</summary>
    private void Validate()
    {
        foreach (var property in new[]
        {
            nameof(NameError), nameof(AddressError), nameof(TargetError), nameof(PreferenceError), nameof(PriorityError),
            nameof(WeightError), nameof(PortError), nameof(StringsError), nameof(TtlError),
        })
        {
            OnPropertyChanged(property);
        }

        OkCommand.NotifyCanExecuteChanged();
    }
}
