using AdMng.Core.Pki.Requests;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// One name of a server certificate (docs/dev/p2b-certificate-issuance.md 5): a DNS name or an IP address, told apart by what is
/// typed (<see cref="ServerNames.KindOf"/>), checked as it is typed (<see cref="ProblemText"/>; a duplicate is the page's to
/// say) and, when it is sent in another form (punycode, a shortened IPv6 address), that form (<see cref="SentAsText"/>).
/// <see cref="ToString"/> prints the kind only.
/// </summary>
public sealed partial class ServerNameRowViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;
    private readonly Action? _changed;
    private bool _duplicate;

    internal ServerNameRowViewModel(ILocalizer localizer, string text, Action changed)
    {
        _localizer = localizer;
        Text = text;
        // Set after the text: the page looks at its rows once they are all added, not once per row as it is made.
        _changed = changed;
    }

    /// <summary>The name as typed.</summary>
    [ObservableProperty]
    public partial string Text { get; set; } = string.Empty;

    /// <summary>A DNS name, or an IP address when the text reads as one.</summary>
    public ServerNameKind Kind => ServerNames.KindOf(Text);

    /// <summary>"Nazwa DNS" / "Adres IP".</summary>
    public string KindText => _localizer[L.CertificatesRequest.ServerNameKindKey(Kind)];

    /// <summary>"Wysyłana jako: xn--…" when what is sent differs from what is typed, else empty.</summary>
    public string SentAsText => Check.Name is { } name && !string.Equals(name.Value, Text.Trim(), StringComparison.Ordinal)
        ? _localizer.Format(L.CertificatesRequest.SentAs, name.Value)
        : string.Empty;

    /// <summary>Why the name is refused (also a second occurrence), else empty.</summary>
    public string ProblemText => Problem == ServerNameProblem.None ? string.Empty : _localizer[L.CertificatesRequest.NameProblemKey(Problem)];

    public bool HasProblem => Problem != ServerNameProblem.None;

    /// <summary>The normalized name, null when it is refused (a duplicate is refused too).</summary>
    internal ServerName? Name => _duplicate ? null : Check.Name;

    private ServerNameCheck Check => ServerNames.Check(Kind, Text);

    private ServerNameProblem Problem => Check.Problem != ServerNameProblem.None ? Check.Problem
        : _duplicate ? ServerNameProblem.Duplicate : ServerNameProblem.None;

    /// <summary>The kind only (the name is the operator's).</summary>
    public override string ToString() => $"{nameof(ServerNameRowViewModel)}({Kind})";

    /// <summary>The page says whether the name came before.</summary>
    internal void SetDuplicate(bool duplicate)
    {
        _duplicate = duplicate;
        Refresh();
    }

    /// <summary>The computed texts again (a change, another language).</summary>
    internal void Refresh()
    {
        OnPropertyChanged(nameof(Kind));
        OnPropertyChanged(nameof(KindText));
        OnPropertyChanged(nameof(SentAsText));
        OnPropertyChanged(nameof(ProblemText));
        OnPropertyChanged(nameof(HasProblem));
    }

    partial void OnTextChanged(string value)
    {
        Refresh();
        _changed?.Invoke();
    }
}
