using System.Management.Automation;
using System.Security;
using AdMng.Core.Batch.Pending;
using AdMng.Core.Model;
using AdMng.PowerShell.Reading;

namespace AdMng.PowerShell.Commands;

/// <summary>
/// <c>Set-AdmAccountPassword</c>: adds to the pending plan a new password for users (a reset, like
/// <c>Set-ADAccountPassword -Reset</c>): a <see cref="SecureString"/> or one the plan generates. By default the user must
/// change it at the next logon and a locked account is unlocked. Nothing is written to AD.
/// </summary>
[Cmdlet(VerbsCommon.Set, "AdmAccountPassword", SupportsShouldProcess = true)]
[OutputType(typeof(PSObject))]
public sealed class SetAdmAccountPasswordCommand : AdmPlanCmdlet
{
    private SecureString? _typed;
    private int _length;

    /// <summary>A distinguished name, an <c>objectGUID</c>, a SID or an account name of a user.</summary>
    [Parameter(Mandatory = true, Position = 0, ValueFromPipeline = true, ValueFromPipelineByPropertyName = true)]
    [Alias("DistinguishedName")]
    public string[] Identity { get; set; } = [];

    /// <summary>The new password, a <see cref="SecureString"/> only.</summary>
    [Parameter]
    [Alias("Password")]
    public object? NewPassword { get; set; }

    /// <summary>The plan generates a password, another one for each account.</summary>
    [Parameter]
    public SwitchParameter GeneratePassword { get; set; }

    /// <summary>The length of the generated passwords.</summary>
    [Parameter]
    public int? PasswordLength { get; set; }

    /// <summary>Accepted like in <c>Set-ADAccountPassword</c>; the command always resets (there is no old password).</summary>
    [Parameter]
    public SwitchParameter Reset { get; set; }

    /// <summary>"User must change password at next logon"; true by default.</summary>
    [Parameter]
    public bool? ChangePasswordAtLogon { get; set; }

    /// <summary>A locked-out account is unlocked; true by default.</summary>
    [Parameter]
    public bool? Unlock { get; set; }

    /// <summary>Takes a positional argument no parameter takes, so that the engine's error does not repeat it.</summary>
    [Parameter(ValueFromRemainingArguments = true, DontShow = true)]
    public object[]? UnexpectedArgument { get; set; }

    protected override void BeginProcessing()
    {
        base.BeginProcessing();
        if (UnexpectedArgument is not null)
        {
            Fail(Text(AdmText.Keys.PlanPasswordPositional), "AdmPlanUnexpectedArgument");
        }

        if (!AdmPasswords.TryRead(NewPassword, nameof(NewPassword), UiCulture, out _typed, out var problem))
        {
            Fail(problem!, "AdmPlanPasswordNotSecure");
        }

        if (_typed is not null && GeneratePassword.IsPresent)
        {
            Fail(Text(AdmText.Keys.PlanPasswordBoth, nameof(NewPassword)), "AdmPlanInvalidValue");
        }

        if (_typed is null && !GeneratePassword.IsPresent)
        {
            Fail(Text(AdmText.Keys.PlanPasswordNone), "AdmPlanInvalidValue");
        }

        if (!AdmPasswords.TryReadLength(PasswordLength, GeneratePassword.IsPresent, UiCulture, out _length, out problem))
        {
            Fail(problem!, "AdmPlanInvalidValue");
        }
    }

    protected override void ProcessRecord()
    {
        var context = RequireContext();
        foreach (var text in Identity)
        {
            if (StopToken.IsCancellationRequested)
            {
                throw new PipelineStoppedException();
            }

            CountInput();
            if (ResolveTarget(context, text, ObjectKind.Unknown) is not { } target)
            {
                continue;
            }

            if (target.Kind is not (ObjectKind.User or ObjectKind.InetOrgPerson))
            {
                WriteError(PlanError("AdmPlanNotAUser", ErrorCategory.InvalidOperation, target.DistinguishedName,
                    Text(AdmText.Keys.PlanPasswordNotAUser, target.Name)));
                continue;
            }

            var (typed, generate, length) = (_typed, GeneratePassword.IsPresent, _length);
            var (change, unlock) = (ChangePasswordAtLogon ?? true, Unlock ?? true);
            Choose(target, () => [new PendingPasswordResetOperation(AdmPasswords.Create(typed, generate, length)!, change, unlock)]);
        }
    }

    /// <summary>A refusal of the whole command (nothing is added); no value of a password is part of it.</summary>
    private void Fail(string message, string errorId) => ThrowTerminatingError(AdmErrors.InvalidArgument(message, errorId, null));
}
