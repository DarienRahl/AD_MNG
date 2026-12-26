using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Helpdesk;
using AdMng.Core.Model;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using AdMng.Presentation.PropertySheets;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Helpdesk;

/// <summary>
/// The password policy page of a user (design note p5-helpdesk.md): the policy that applies (the domain's or a
/// fine-grained one), read when the tab is first shown. A fine-grained policy that cannot be read is said to be unknown -
/// the domain policy is never shown as effective then. Read only.
/// </summary>
public sealed partial class PasswordPolicyPageViewModel : HelpdeskPageViewModel
{
    public const string PageKey = L.Helpdesk.PasswordPolicyPage;

    private string _dn = string.Empty;
    private OperationScope? _reading;
    private bool _activated;

    internal PasswordPolicyPageViewModel(FieldContext context)
        : base(context, PageKey, context.Localizer[L.Helpdesk.PasswordPolicyPage])
    {
    }

    /// <summary>Where the policy comes from: the domain policy, a named fine-grained policy, or that it is unknown.</summary>
    [ObservableProperty]
    public partial string SourceText { get; private set; } = string.Empty;

    /// <summary>The settings that apply; empty when the policy is unknown.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<PolicySettingViewModel> Settings { get; private set; } = [];

    internal override IEnumerable<string> ReadAttributes => [];

    public override Task ActivateAsync()
    {
        if (_activated)
        {
            return Task.CompletedTask;
        }

        _activated = true;
        return ReloadAsync();
    }

    public override void Revert()
    {
    }

    internal override void Load(DirectoryObject obj) => _dn = obj.DistinguishedName;

    internal override Task LoadDetailsAsync(DirectoryObject obj, CancellationToken cancellationToken) =>
        _activated ? ReloadAsync(cancellationToken) : Task.CompletedTask;

    internal override IEnumerable<BatchOperation> GetOperations() => [];

    protected override bool ComputeHasChanges() => false;

    protected override bool ComputeHasErrors() => false;

    private protected override async Task ReloadAsync(CancellationToken sheetRead = default)
    {
        if (_dn.Length == 0 || !IsSessionCurrent)
        {
            return;
        }

        using var scope = BeginReading();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(scope.Token, sheetRead);
        _reading = scope;
        var token = cancellation.Token;
        IsLoading = true;
        Error = null;
        Status.SetLasting(null);
        try
        {
            var session = Context.Session;
            var dn = _dn;
            var result = await Task.Run(() => PasswordPolicyReader.ReadResultantAsync(session, dn, token), token).ConfigureAwait(true);
            if (scope.IsEnded)
            {
                return;
            }

            SourceText = Describe(result);
            Settings = result.Policy is { } policy ? HelpdeskText.Settings(Context.Localizer, policy) : [];

            // The page shows the source itself: the status line does not say it a second time.
            Status.SetIdle(null);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            if (scope.IsCancelling)
            {
                scope.Complete(ReadStopped(RefreshCommand));
            }
        }
        catch (Exception ex) when (ex is DirectoryException or InvalidOperationException or ObjectDisposedException)
        {
            if (ReferenceEquals(_reading, scope) && !scope.IsEnded)
            {
                Error = Context.Services.Errors.Translate(ex);
                SetReadFailed(Error, ResultCode.Of(ex), RefreshCommand);
            }
        }
        finally
        {
            if (ReferenceEquals(_reading, scope))
            {
                _reading = null;
                IsLoading = false;
            }
        }
    }

    private string Describe(ResultantPasswordPolicy result)
    {
        var localizer = Context.Localizer;
        return result.Source switch
        {
            PasswordPolicySource.Domain => localizer[L.Helpdesk.PolicyDomain],
            PasswordPolicySource.FineGrained when result.Precedence is { } precedence =>
                localizer.Format(L.Helpdesk.PolicyFineGrained, result.PsoName, precedence),
            PasswordPolicySource.FineGrained => localizer.Format(L.Helpdesk.PolicyFineGrainedNoPrecedence, result.PsoName),
            _ when result.PsoName is { } name => localizer.Format(L.Helpdesk.PolicyUnreadable, name),
            _ => localizer[L.Helpdesk.PolicyDomainUnreadable],
        };
    }
}
