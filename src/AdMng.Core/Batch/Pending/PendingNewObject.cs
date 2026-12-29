using AdMng.Core.Model;

namespace AdMng.Core.Batch.Pending;

/// <summary>One attribute of a new object of the pending plan: its values as they are written (no templates, not split, not cut).</summary>
public sealed record NewObjectValue(string Attribute, IReadOnlyList<string> Values)
{
    /// <summary>The attribute and the number of values, never a value.</summary>
    public override string ToString() => $"{Attribute}: {Values.Count} values";
}

/// <summary>The account settings of a new user.</summary>
/// <param name="Password">The password the account gets, or null for none (the account is then disabled).</param>
/// <param name="Enabled">The account is enabled after its password was set.</param>
/// <param name="ChangeAtLogon">"User must change password at next logon" (with a password only).</param>
public sealed record NewAccountSettings(PendingPassword? Password, bool Enabled, bool ChangeAtLogon)
{
    /// <summary>Flags only; the password says whether it is typed or generated.</summary>
    public override string ToString() =>
        $"{nameof(NewAccountSettings)} {{ Password = {Password?.ToString() ?? "none"}, Enabled = {Enabled}, ChangeAtLogon = {ChangeAtLogon} }}";
}

/// <summary>
/// A new user, group, contact or organizational unit of the pending plan (docs/dev/r2b-powershell-create.md 4), the only
/// operation of its entry. The entry's <see cref="PendingTarget"/> holds the DN to create, the name (the RDN value) and a
/// random id of the plan as <see cref="PendingTarget.ObjectGuid"/>. It is planned by the <see cref="PendingPlanComposer"/>,
/// never by the planner of the batch editor.
/// </summary>
/// <param name="Kind">User, group, contact or organizational unit.</param>
/// <param name="Attributes">
/// What the object gets, without the RDN, <c>objectClass</c> and <c>userAccountControl</c>: the values as they are written.
/// <c>manager</c> and <c>managedBy</c> hold the DN the command found; a group has its <c>groupType</c> here.
/// </param>
/// <param name="Account">The account settings of a user; null for every other kind.</param>
public sealed record NewObjectOperation(ObjectKind Kind, IReadOnlyList<NewObjectValue> Attributes, NewAccountSettings? Account = null)
    : BatchOperation
{
    /// <summary>
    /// <em>Protect container from accidental deletion</em>: an organizational unit only (docs/dev/p5-protection.md 5). The
    /// plan of the object then has the permission step, and its parent container the matching entry.
    /// </summary>
    public bool ProtectFromDeletion { get; init; }

    /// <summary>The kind and the number of attributes only.</summary>
    public override string ToString() => $"{nameof(NewObjectOperation)} {{ Kind = {Kind}, Attributes = {Attributes.Count} }}";
}

/// <summary>
/// A password reset of the pending plan. It holds no plain text (the planner's <see cref="ResetPasswordOperation"/> does, so
/// the pending set refuses that one); the composer turns it into a <see cref="ResetPasswordOperation"/> only while it plans.
/// </summary>
/// <param name="Password">The new password.</param>
/// <param name="ChangeAtLogon">The user must change it at the next logon.</param>
/// <param name="Unlock">A locked-out account is unlocked.</param>
public sealed record PendingPasswordResetOperation(PendingPassword Password, bool ChangeAtLogon = true, bool Unlock = true) : BatchOperation
{
    /// <summary>Flags only; the password says whether it is typed or generated.</summary>
    public override string ToString() =>
        $"{nameof(PendingPasswordResetOperation)} {{ Password = {Password}, ChangeAtLogon = {ChangeAtLogon}, Unlock = {Unlock} }}";
}
