using AdMng.Core.Computers.Remote;
using AdMng.Core.Dhcp;
using AdMng.Core.Ldap;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Dhcp;

/// <summary>What a check of one server said.</summary>
public enum DhcpServerCheck
{
    /// <summary>The operator has not asked, or stopped the check before it ended.</summary>
    NotChecked,

    Checking,

    /// <summary>The server answered with its scopes.</summary>
    Answers,

    /// <summary>The read failed (<see cref="DhcpServerRowViewModel.FailureKind"/>).</summary>
    Failed,
}

/// <summary>
/// One authorised server of the list. The texts are built when asked, so a language switch only has to say that they
/// changed. It holds directory data; <see cref="ToString"/> shows no value.
/// </summary>
public sealed partial class DhcpServerRowViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;
    private IReadOnlyList<DhcpFinding> _scopeFindings = [];

    internal DhcpServerRowViewModel(AuthorizedDhcpServer server, ILocalizer localizer)
    {
        Server = server;
        _localizer = localizer;
    }

    /// <summary>The entry as read from AD.</summary>
    public AuthorizedDhcpServer Server { get; }

    /// <summary>The server name, or "no name" for an entry with only an address.</summary>
    public string Name => Server.Name ?? _localizer[L.Dhcp.NoName];

    public string AddressesText => string.Join(", ", Server.Addresses);

    public DhcpComputerState ComputerState => Server.ComputerState;

    public string ComputerText => _localizer[L.Dhcp.ComputerKey(Server.ComputerState)];

    /// <summary>The computer object, or empty.</summary>
    public string ComputerDn => Server.ComputerDn ?? string.Empty;

    /// <summary>The names of the objects of <c>CN=NetServices</c> the server is listed in.</summary>
    public string ListedInText => string.Join(", ", Server.ListedIn.Select(dn => DistinguishedName.Parse(dn).Name));

    /// <summary>The name to connect to, null for an entry that cannot be opened.</summary>
    public string? HostName => Server.HostName;

    public bool CanOpen => Server.HostName is not null;

    /// <summary>Why the entry cannot be opened; empty when it can.</summary>
    public string CannotOpenText => CanOpen
        ? string.Empty
        : _localizer[Server.Name is null ? L.Dhcp.CannotOpenNoName : L.Dhcp.CannotOpenBadName];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(StatusHintText), nameof(StatusToolTip), nameof(HasFailed))]
    public partial DhcpServerCheck Check { get; private set; }

    /// <summary>Why the check failed, null otherwise.</summary>
    public RemoteErrorKind? FailureKind { get; private set; }

    public bool HasFailed => Check == DhcpServerCheck.Failed;

    public string StatusText => Check switch
    {
        DhcpServerCheck.Checking => _localizer[L.Dhcp.StatusChecking],
        DhcpServerCheck.Answers => _localizer[L.Dhcp.StatusAnswers],
        DhcpServerCheck.Failed => DhcpDisplay.Error(_localizer, FailureKind!.Value),
        _ => _localizer[L.Dhcp.StatusNotChecked],
    };

    /// <summary>What to do about a failure; empty when there is nothing to say.</summary>
    public string StatusHintText => Check == DhcpServerCheck.Failed ? DhcpDisplay.Hint(_localizer, FailureKind!.Value) : string.Empty;

    /// <summary>The status with what to do about it, for a tool tip; never empty.</summary>
    public string StatusToolTip => StatusHintText.Length > 0 ? $"{StatusText} {StatusHintText}" : StatusText;

    /// <summary>The name, or why the entry cannot be opened; never empty.</summary>
    public string NameToolTip => CanOpen ? Name : CannotOpenText;

    /// <summary>The number of scopes, null until the server answered.</summary>
    public int? ScopeCount { get; private set; }

    public string ScopeCountText => Check == DhcpServerCheck.Answers ? DhcpDisplay.Number(_localizer, ScopeCount) : DhcpDisplay.NoValue(_localizer);

    /// <summary>Active scopes that are full or nearly full, null until the server answered.</summary>
    public int? NearlyFullCount => Check == DhcpServerCheck.Answers
        ? _scopeFindings.Count(finding => finding.Kind is DhcpFindingKind.ScopeFull or DhcpFindingKind.ScopeNearlyFull)
        : null;

    public string NearlyFullText => DhcpDisplay.Number(_localizer, NearlyFullCount);

    /// <summary>The findings of the scopes of a server that answered, with the server's name.</summary>
    internal IReadOnlyList<DhcpFinding> ScopeFindings => _scopeFindings;

    public override string ToString() => $"DhcpServerRow({Check})";

    internal void BeginCheck() => Set(DhcpServerCheck.Checking, null, null, []);

    internal void Answered(int scopes, IReadOnlyList<DhcpFinding> findings) =>
        Set(DhcpServerCheck.Answers, null, scopes, [.. findings.Select(finding => finding with { ServerName = Server.Name })]);

    internal void Failed(RemoteErrorKind kind) => Set(DhcpServerCheck.Failed, kind, null, []);

    internal void ResetCheck() => Set(DhcpServerCheck.NotChecked, null, null, []);

    /// <summary>The filter of the list: name, addresses, computer state and status.</summary>
    internal bool Matches(string text) =>
        Has(Name, text) || Has(AddressesText, text) || Has(ComputerText, text) || Has(StatusText, text);

    /// <summary>Every text changed (the language).</summary>
    internal void RefreshTexts() => OnPropertyChanged(string.Empty);

    private static bool Has(string value, string text) => value.Contains(text, StringComparison.OrdinalIgnoreCase);

    private void Set(DhcpServerCheck check, RemoteErrorKind? failure, int? scopes, IReadOnlyList<DhcpFinding> findings)
    {
        FailureKind = failure;
        ScopeCount = scopes;
        _scopeFindings = findings;
        Check = check;
        OnPropertyChanged(string.Empty);
    }
}
