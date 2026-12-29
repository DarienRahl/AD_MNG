using AdMng.Core.Pki.KeyFiles;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>
/// One person of the step <i>Osoby</i> (docs/dev/p-certificate-services.md 3.3): the account, the e-mail the certificate carries,
/// what will need attention later (<see cref="Notes"/>: disabled, no address, …) and the tick <see cref="IsIncluded"/> – only ticked
/// people go into the plan; a disabled account starts unticked. In memory only (rule 1).
/// </summary>
public sealed partial class IssuePersonViewModel : ObservableObject
{
    private readonly Action? _includedChanged;

    internal IssuePersonViewModel(KeyFilePerson person, string notes, Action? includedChanged = null)
    {
        Person = person;
        Notes = notes;
        IsIncluded = !person.IsDisabled;
        _includedChanged = includedChanged;
    }

    /// <summary>The account's DN.</summary>
    public string DistinguishedName => Person.DistinguishedName;

    /// <summary>The display name, else the logon name.</summary>
    public string Name => string.IsNullOrWhiteSpace(Person.DisplayName) ? Person.SamAccountName : Person.DisplayName;

    /// <summary><c>DOMAIN\sAMAccountName</c> (the requester name), the logon name when the domain could not be resolved.</summary>
    public string Account => Person.RequesterName ?? Person.SamAccountName;

    /// <summary>The <c>mail</c>, else the user principal name, else empty.</summary>
    public string Email => !string.IsNullOrWhiteSpace(Person.Mail) ? Person.Mail : Person.UserPrincipalName ?? string.Empty;

    /// <summary>"konto wyłączone · brak adresu e-mail"; empty when there is nothing to say.</summary>
    [ObservableProperty]
    public partial string Notes { get; internal set; }

    /// <summary>A certificate is issued for this person (the tick of the row).</summary>
    [ObservableProperty]
    public partial bool IsIncluded { get; set; }

    partial void OnIsIncludedChanged(bool value) => _includedChanged?.Invoke();

    internal KeyFilePerson Person { get; }

    /// <summary>The type only.</summary>
    public override string ToString() => nameof(IssuePersonViewModel);
}

/// <summary>One account of an address that several accounts have (<see cref="IssueAddressProblemViewModel.Matches"/>).</summary>
public sealed class IssueAddressMatchViewModel
{
    internal IssueAddressMatchViewModel(IssueAddressProblemViewModel problem, KeyFilePerson person, string text)
    {
        Problem = problem;
        Person = person;
        Text = text;
    }

    /// <summary>The address the choice answers.</summary>
    public IssueAddressProblemViewModel Problem { get; }

    /// <summary>"Jan Kowalski (CONTOSO\jkowalski)".</summary>
    public string Text { get; }

    internal KeyFilePerson Person { get; }

    /// <summary>The type only.</summary>
    public override string ToString() => nameof(IssueAddressMatchViewModel);
}

/// <summary>A typed address that did not give one account: not found, not an address, or several accounts to choose from.</summary>
public sealed partial class IssueAddressProblemViewModel : ObservableObject
{
    internal IssueAddressProblemViewModel(string address, string messageKey)
    {
        Address = address;
        MessageKey = messageKey;
    }

    /// <summary>The address as typed.</summary>
    public string Address { get; }

    internal string MessageKey { get; }

    /// <summary>Why it gave no account (localized).</summary>
    [ObservableProperty]
    public partial string Message { get; set; } = string.Empty;

    /// <summary>The accounts of an ambiguous address (empty otherwise).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMatches))]
    public partial IReadOnlyList<IssueAddressMatchViewModel> Matches { get; set; } = [];

    /// <summary>The address has accounts to choose from.</summary>
    public bool HasMatches => Matches.Count > 0;

    /// <summary>The type only (never the address).</summary>
    public override string ToString() => nameof(IssueAddressProblemViewModel);
}
