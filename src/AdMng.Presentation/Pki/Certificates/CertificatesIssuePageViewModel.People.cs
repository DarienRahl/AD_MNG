using System.Collections.ObjectModel;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Presentation.Connections;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>The step <i>Osoby</i> (docs/dev/p-certificate-services.md 3.3).</summary>
public sealed partial class CertificatesIssuePageViewModel
{
    private static readonly char[] AddressSeparators = ['\r', '\n', ';', ','];

    private readonly HashSet<string> _peopleKeys = new(StringComparer.OrdinalIgnoreCase);
    private int _skippedObjects;

    /// <summary>The people of the run, once each.</summary>
    public BulkObservableCollection<IssuePersonViewModel> People { get; } = [];

    /// <summary>Typed addresses that did not give one account.</summary>
    public ObservableCollection<IssueAddressProblemViewModel> AddressProblems { get; } = [];

    /// <summary>E-mail addresses or UPNs, typed or pasted (also <c>Name &lt;address&gt;</c>).</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddAddressesCommand))]
    public partial string AddressText { get; set; } = string.Empty;

    /// <summary>People are being read.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextCommand), nameof(AddObjectsCommand), nameof(AddAddressesCommand), nameof(ClearPeopleCommand))]
    public partial bool IsAdding { get; private set; }

    /// <summary>What the last addition left out ("pominięto obiekty bez kont użytkowników: 2"); empty otherwise.</summary>
    [ObservableProperty]
    public partial string PeopleNote { get; private set; } = string.Empty;

    /// <summary>"Osoby: 12" ("Osoby: 12; zaznaczone: 11" when some are not ticked).</summary>
    public string PeopleText
    {
        get
        {
            var ticked = TickedCount;
            return ticked == People.Count
                ? Localizer.Format(L.CertificatesIssue.PeopleSummary, PkiDisplay.Count(Localizer, People.Count))
                : Localizer.Format(L.CertificatesIssue.PeopleSummaryTicked, PkiDisplay.Count(Localizer, People.Count), PkiDisplay.Count(Localizer, ticked));
        }
    }

    private int TickedCount => People.Count(p => p.IsIncluded);

    /// <summary>The ticked people, in the list's order – those of the plan.</summary>
    private IEnumerable<IssuePersonViewModel> Ticked => People.Where(p => p.IsIncluded);

    /// <summary>Where addresses are looked up: the whole forest (global catalog) or the window's domain only.</summary>
    public string ScopeText => Services.Issuance.IsForestWideLookup
        ? Localizer[L.CertificatesIssue.ScopeForest]
        : Localizer.Format(L.CertificatesIssue.ScopeDomain, Services.Sessions.Current is { } session ? ConfirmationText.Domain(session) : string.Empty);

    private bool CanEditPeople() => HasSession && !IsLoading && !IsAdding && !IsRunning && !IsPlanning;

    /// <summary><i>Dodaj z katalogu…</i>: users, groups (their members, nested) and organizational units (their users).</summary>
    [RelayCommand(CanExecute = nameof(CanEditPeople))]
    private async Task AddObjectsAsync()
    {
        if (Services.Sessions.Current is not { } session)
        {
            return;
        }

        var picked = await Services.Ui.Dialogs
            .PickObjectsAsync(session, [ObjectKind.User, ObjectKind.InetOrgPerson, ObjectKind.Group, ObjectKind.OrganizationalUnit, ObjectKind.Container], multiSelect: true)
            .ConfigureAwait(true);
        if (picked.Count == 0 || IsDisposed)
        {
            return;
        }

        await AddingAsync(token => AddDnsAsync(picked, null, token)).ConfigureAwait(true);
    }

    /// <summary><i>Dodaj adresy</i>: each address looked up by <c>mail</c>, UPN and proxy addresses.</summary>
    [RelayCommand(CanExecute = nameof(CanAddAddresses))]
    private async Task AddAddressesAsync()
    {
        var addresses = SplitAddresses(AddressText);
        if (addresses.Count == 0)
        {
            return;
        }

        var done = await AddingAsync(async token =>
        {
            foreach (var problem in AddressProblems.Where(p => addresses.Contains(p.Address, StringComparer.OrdinalIgnoreCase)).ToList())
            {
                AddressProblems.Remove(problem);
            }

            var found = new List<KeyFilePerson>();
            foreach (var address in addresses)
            {
                var lookup = await Services.Issuance.FindByAddressAsync(address, token).ConfigureAwait(true);
                token.ThrowIfCancellationRequested();
                switch (lookup.Status)
                {
                    case PersonLookupStatus.Found:
                        found.Add(lookup.Matches[0]);
                        break;
                    case PersonLookupStatus.Ambiguous:
                        AddProblem(address, L.CertificatesIssue.AddressAmbiguous, lookup.Matches);
                        break;
                    case PersonLookupStatus.Invalid:
                        AddProblem(address, L.CertificatesIssue.AddressInvalid, []);
                        break;
                    default:
                        AddProblem(address, L.CertificatesIssue.AddressNotFound, []);
                        break;
                }
            }

            AddPeople(found);
        }).ConfigureAwait(true);
        if (done)
        {
            AddressText = string.Empty;
        }
    }

    private bool CanAddAddresses() => CanEditPeople() && !string.IsNullOrWhiteSpace(AddressText);

    /// <summary>One account of an ambiguous address is taken; the address leaves the problem list.</summary>
    [RelayCommand]
    private void ChooseMatch(IssueAddressMatchViewModel? match)
    {
        if (match is null || IsRunning || IsPlanning)
        {
            return;
        }

        AddPeople([match.Person]);
        AddressProblems.Remove(match.Problem);
        PeopleChanged();
    }

    /// <summary>An address is given up.</summary>
    [RelayCommand]
    private void DismissProblem(IssueAddressProblemViewModel? problem)
    {
        if (problem is not null)
        {
            AddressProblems.Remove(problem);
        }
    }

    /// <summary><i>Usuń z listy</i>.</summary>
    [RelayCommand]
    private void RemovePerson(IssuePersonViewModel? person)
    {
        if (person is null || IsRunning || IsPlanning || !People.Remove(person))
        {
            return;
        }

        _peopleKeys.Remove(DistinguishedName.KeyOf(person.DistinguishedName));
        PeopleChanged();
    }

    /// <summary>
    /// <i>Historia w bazie urzędu</i> (decision 13: before issuing): the person's requests on the CA database page – of a row of
    /// <i>Osoby</i>, of the preview or of the results; on the chosen CA when there is one, else the page picks the CA of signing
    /// certificates.
    /// </summary>
    [RelayCommand]
    private void ShowHistory(object? row)
    {
        var (person, ca) = row switch
        {
            IssuePersonViewModel item => (item.Person, SelectedAuthority?.Target),
            IssuePlanPersonViewModel planned => (
                People.FirstOrDefault(p => DistinguishedName.AreEqual(p.DistinguishedName, planned.DistinguishedName))?.Person,
                SelectedAuthority?.Target),
            IssueResultRowViewModel { Outcome.Issuance: { } issuance } => (issuance.Person, issuance.Ca),
            _ => (null, null),
        };
        if (person is null)
        {
            return;
        }

        if (person.RequesterName is not { } requester)
        {
            Status.Show(PageStatus.Attention(
                Localizer[L.CertificatesInventory.HistoryNotAvailable], new PageStatusLog(L.CertificatesInventory.HistoryNotAvailable)));
            return;
        }

        NavigateTo(new PkiPageRequest(PkiPageKind.CaDatabase) { RequesterName = requester, CaDn = ca?.EnrollmentServiceDn });
    }

    /// <summary><i>Wyczyść listę</i>.</summary>
    [RelayCommand(CanExecute = nameof(CanClearPeople))]
    private void ClearPeople()
    {
        ClearPeopleCore();
        PeopleChanged();
    }

    private bool CanClearPeople() => CanEditPeople() && (People.Count > 0 || AddressProblems.Count > 0);

    private void ClearPeopleCore()
    {
        People.ReplaceAll([]);
        _peopleKeys.Clear();
        AddressProblems.Clear();
        _skippedObjects = 0;
        PeopleNote = string.Empty;
    }

    private async Task<bool> AddingAsync(Func<CancellationToken, Task> work)
    {
        IsAdding = true;
        try
        {
            return await OperateAsync(L.CertificatesIssue.Adding, work).ConfigureAwait(true);
        }
        finally
        {
            IsAdding = false;
            PeopleChanged();
        }
    }

    /// <summary>
    /// Adds the accounts of <paramref name="distinguishedNames"/>: users as they are, a group or a container as its users
    /// (nested); what has no users (a computer, an empty group) is counted in <see cref="PeopleNote"/>.
    /// </summary>
    private async Task AddDnsAsync(IReadOnlyList<string> distinguishedNames, Action<int>? progress, CancellationToken cancellationToken)
    {
        var users = await Services.Issuance.ReadPeopleAsync(distinguishedNames, cancellationToken).ConfigureAwait(true);
        cancellationToken.ThrowIfCancellationRequested();
        var found = new HashSet<string>(users.Select(u => DistinguishedName.KeyOf(u.DistinguishedName)), StringComparer.OrdinalIgnoreCase);
        AddPeople(users);
        progress?.Invoke(People.Count);

        var empty = 0;
        var members = new List<string>();
        foreach (var dn in distinguishedNames.Where(dn => !found.Contains(DistinguishedName.KeyOf(dn))))
        {
            var expanded = await Services.Issuance.ExpandAsync(dn, cancellationToken).ConfigureAwait(true);
            cancellationToken.ThrowIfCancellationRequested();
            if (expanded.Count == 0)
            {
                empty++;
            }

            members.AddRange(expanded);
        }

        var missing = members.Distinct(StringComparer.OrdinalIgnoreCase).Where(dn => !_peopleKeys.Contains(DistinguishedName.KeyOf(dn))).ToList();
        if (missing.Count > 0)
        {
            var read = await Services.Issuance.ReadPeopleAsync(missing, cancellationToken).ConfigureAwait(true);
            cancellationToken.ThrowIfCancellationRequested();
            AddPeople(read);
            progress?.Invoke(People.Count);
        }

        _skippedObjects = empty;
        PeopleNote = empty == 0 ? string.Empty : Localizer.Format(L.CertificatesIssue.SkippedNotUsers, empty);
    }

    private void AddPeople(IEnumerable<KeyFilePerson> people)
    {
        var added = people.Where(p => _peopleKeys.Add(DistinguishedName.KeyOf(p.DistinguishedName)))
            .Select(p => new IssuePersonViewModel(p, NotesOf(p), PeopleChanged))
            .ToList();
        if (added.Count > 0)
        {
            People.AddRange(added);
        }
    }

    private string NotesOf(KeyFilePerson person)
    {
        var notes = new List<string>();
        if (person.IsDisabled)
        {
            notes.Add(Localizer[L.CertificatesIssue.NoteDisabled]);
        }

        if (string.IsNullOrWhiteSpace(person.Mail) && string.IsNullOrWhiteSpace(person.UserPrincipalName))
        {
            notes.Add(Localizer[L.CertificatesIssue.NoteNoAddress]);
        }

        if (person.IsTier0)
        {
            notes.Add(Localizer[L.CertificatesIssue.NoteTier0]);
        }

        if (person.NetBiosDomain is null)
        {
            notes.Add(Localizer[L.CertificatesIssue.NoteNoDomain]);
        }

        return string.Join(" · ", notes);
    }

    private void AddProblem(string address, string messageKey, IReadOnlyList<KeyFilePerson> matches)
    {
        var problem = new IssueAddressProblemViewModel(address, messageKey) { Message = Localizer[messageKey] };
        problem.Matches = [.. matches.Select(m => new IssueAddressMatchViewModel(problem, m, MatchText(m)))];
        AddressProblems.Add(problem);
    }

    private string MatchText(KeyFilePerson person) => Localizer.Format(
        L.CertificatesIssue.AddressMatch,
        string.IsNullOrWhiteSpace(person.DisplayName) ? person.SamAccountName : person.DisplayName,
        person.RequesterName ?? person.SamAccountName);

    private void PeopleChanged()
    {
        OnPropertyChanged(nameof(PeopleText));
        NextCommand.NotifyCanExecuteChanged();
        ClearPeopleCommand.NotifyCanExecuteChanged();
        AddAddressesCommand.NotifyCanExecuteChanged();
        UpdateSummary();
    }

    private void RefreshPeopleTexts()
    {
        foreach (var person in People)
        {
            person.Notes = NotesOf(person.Person);
        }

        foreach (var problem in AddressProblems)
        {
            problem.Message = Localizer[problem.MessageKey];
            problem.Matches = [.. problem.Matches.Select(m => new IssueAddressMatchViewModel(problem, m.Person, MatchText(m.Person)))];
        }

        PeopleNote = _skippedObjects == 0 ? string.Empty : Localizer.Format(L.CertificatesIssue.SkippedNotUsers, _skippedObjects);
        OnPropertyChanged(nameof(PeopleText));
    }

    /// <summary>
    /// The addresses of a pasted text: separated by lines, semicolons or commas; of <c>Name &lt;address&gt;</c> the address;
    /// words without <c>@</c> around one are dropped; each address once.
    /// </summary>
    internal static IReadOnlyList<string> SplitAddresses(string? text)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in (text ?? string.Empty).Split(AddressSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var open = part.IndexOf('<', StringComparison.Ordinal);
            var close = open < 0 ? -1 : part.IndexOf('>', open + 1);
            var candidates = open >= 0 && close > open
                ? [part[(open + 1)..close].Trim()]
                : part.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) is var words && words.Any(w => w.Contains('@', StringComparison.Ordinal))
                    ? words.Where(w => w.Contains('@', StringComparison.Ordinal))
                    : [part];
            foreach (var address in candidates.Select(c => c.Trim('"', '\'', '(', ')', '[', ']')).Where(c => c.Length > 0))
            {
                if (seen.Add(address))
                {
                    result.Add(address);
                }
            }
        }

        return result;
    }
}
