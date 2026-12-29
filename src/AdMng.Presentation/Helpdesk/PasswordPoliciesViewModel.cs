using AdMng.Core.Directory;
using AdMng.Core.Helpdesk;
using AdMng.Core.Ldap;
using AdMng.Presentation.Connections;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Helpdesk;

/// <summary>A user or group a fine-grained policy applies to.</summary>
/// <param name="Name">The name from its DN.</param>
/// <param name="DistinguishedName">The whole DN.</param>
public sealed record PolicySubjectViewModel(string Name, string DistinguishedName)
{
    /// <summary>The type only (the name is directory data).</summary>
    public override string ToString() => nameof(PolicySubjectViewModel);
}

/// <summary>One fine-grained password policy of the window.</summary>
public sealed record FineGrainedPolicyViewModel
{
    public required string Name { get; init; }

    /// <summary>The lower number wins; empty when not readable.</summary>
    public required string PrecedenceText { get; init; }

    /// <summary>Empty when the settings cannot all be read (<see cref="Note"/> says so).</summary>
    public required IReadOnlyList<PolicySettingViewModel> Settings { get; init; }

    public required IReadOnlyList<PolicySubjectViewModel> AppliesTo { get; init; }

    /// <summary>That the settings cannot be read, or null.</summary>
    public required string? Note { get; init; }

    /// <summary>The type only (the name is directory data).</summary>
    public override string ToString() => nameof(FineGrainedPolicyViewModel);
}

/// <summary>
/// The window "password policies" of a domain (design note p5-helpdesk.md): the domain password and lockout policy and the
/// fine-grained policies with the users and groups they apply to. By default only Domain Admins can read the fine-grained
/// ones. Read only; nothing is stored.
/// </summary>
public sealed partial class PasswordPoliciesViewModel : WindowViewModelBase, IHasPageStatus
{
    public PasswordPoliciesViewModel(DialogServices services)
        : base(services)
    {
        Status = new PageStatusHolder(Localizer, services.Dispatcher, services.Lists.StatusLog);
        if (Session is null)
        {
            Status.SetLasting(PageStatus.Error(NoSessionMessage, new PageStatusLog(L.Errors.NotConnected), canClose: false));
        }
    }

    public override string WindowTitle => Session is { } session
        ? Localizer.Format(L.Helpdesk.PoliciesTitle, ConfirmationText.Domain(session))
        : Localizer[L.Helpdesk.PoliciesTitleDisconnected];

    public PageStatusHolder Status { get; }

    /// <summary>The settings of the domain policy.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<PolicySettingViewModel> DomainSettings { get; private set; } = [];

    /// <summary>That the domain policy cannot be read, or null.</summary>
    [ObservableProperty]
    public partial string? DomainNote { get; private set; }

    /// <summary>The fine-grained policies by precedence.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<FineGrainedPolicyViewModel> Policies { get; private set; } = [];

    [ObservableProperty]
    public partial FineGrainedPolicyViewModel? SelectedPolicy { get; set; }

    /// <summary>That there are none, or this account may not read them; null otherwise.</summary>
    [ObservableProperty]
    public partial string? PoliciesNote { get; private set; }

    /// <summary>The Close button and Esc: the same close as the title bar's (a running read is cancelled).</summary>
    [RelayCommand]
    private Task CloseAsync() => CloseByOperatorAsync(null);

    public override Task InitializeAsync() => LoadAsync();

    /// <summary>Reads the policies again.</summary>
    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private Task RefreshAsync() => LoadAsync();

    private bool CanRefresh() => Session is not null && !IsSessionEnded;

    protected override void OnSessionEnded()
    {
        Status.Operation?.Dispose();
        Status.SetLasting(SessionEndedStatus);
        RefreshCommand.NotifyCanExecuteChanged();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Status.Operation?.Dispose();
        }
    }

    private async Task LoadAsync()
    {
        if (Session is not { } session)
        {
            return;
        }

        using var scope = Status.Begin(
            Localizer.Format(L.Helpdesk.PoliciesReading, ConfirmationText.Domain(session)),
            new PageStatusLog(L.Helpdesk.PoliciesReading));
        var token = scope.Token;
        try
        {
            var domain = await Task.Run(() => PasswordPolicyReader.ReadDomainPolicyAsync(session, token), token).ConfigureAwait(true);
            token.ThrowIfCancellationRequested();
            DomainSettings = domain is null ? [] : HelpdeskText.Settings(Localizer, domain);
            DomainNote = domain is null ? Localizer[L.Helpdesk.PolicyDomainUnreadable] : null;

            IReadOnlyList<FineGrainedPasswordPolicy> fine = [];
            try
            {
                fine = await Task.Run(() => PasswordPolicyReader.ReadFineGrainedAsync(session, token), token).ConfigureAwait(true);
            }
            catch (DirectoryException ex) when (ex.Kind is DirectoryErrorKind.AccessDenied or DirectoryErrorKind.NoSuchObject)
            {
                // The container is readable by Domain Admins only: the DC may say that it does not exist. The note below
                // names both reasons for an empty list.
            }

            token.ThrowIfCancellationRequested();
            var selected = SelectedPolicy?.Name;
            Policies = [.. fine.Select(Row)];
            SelectedPolicy = Policies.FirstOrDefault(p => p.Name == selected) ?? Policies.FirstOrDefault();
            PoliciesNote = Policies.Count == 0 ? Localizer[L.Helpdesk.PoliciesNone] : null;
            Status.SetIdle(Localizer.Format(L.Helpdesk.PoliciesCount, Policies.Count));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (scope.IsCancelling)
            {
                scope.CompleteAttention(Localizer[L.Helpdesk.PoliciesStopped], new PageStatusLog(L.Helpdesk.PoliciesStopped));
            }
        }
        catch (Exception ex) when (ex is DirectoryException or InvalidOperationException or ObjectDisposedException)
        {
            var code = ResultCode.Of(ex);
            scope.CompleteError(
                PageStatusText.Failure(Localizer[L.Helpdesk.PoliciesFailed], Errors.Translate(ex), null, code),
                new PageStatusLog(L.Helpdesk.PoliciesFailed).WithCode(code));
        }
    }

    private FineGrainedPolicyViewModel Row(FineGrainedPasswordPolicy policy) => new()
    {
        Name = policy.Name,
        PrecedenceText = policy.Precedence?.ToString(Localizer.Culture) ?? string.Empty,
        Settings = policy.Policy is { } settings ? HelpdeskText.Settings(Localizer, settings) : [],
        AppliesTo =
        [
            .. policy.AppliesTo
                .Select(dn => new PolicySubjectViewModel(
                    DistinguishedName.TryParse(dn, out var parsed) && !parsed.IsRoot ? parsed.Name : dn, dn))
                .OrderBy(s => s.Name, StringComparer.Create(Localizer.Culture, ignoreCase: true)),
        ],
        Note = policy.Policy is null ? Localizer[L.Helpdesk.PoliciesSettingsUnreadable] : null,
    };
}
