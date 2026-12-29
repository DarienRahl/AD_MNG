using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.Security;
using AdMng.Presentation.Localization;
using AdMng.Presentation.PropertySheets;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Permissions;

/// <summary>
/// One of ADUC's permission-based options (docs/dev/p5-acl.md) as a check box of a property sheet. The state is read from
/// the DACL by itself in <see cref="PropertyFieldViewModel.LoadDetailsAsync"/> (never with the sheet's own read) and a
/// changed box becomes a <see cref="SetPermissionOptionOperation"/> - planned, previewed, audited and undone like every
/// other change. Until the read is done the box is read-only and shows the mixed (indeterminate) mark.
/// </summary>
/// <remarks>
/// <para><see cref="IsChecked"/> is null for a partly set option (and while the state is not known). A box that was not
/// touched yields nothing.</para>
/// <para><b>Manager can update membership list</b> follows the <c>managedBy</c> box of the same page: with the box ticked,
/// another manager gets the entry and the old one loses it; without a manager the box is unticked and read-only, and the
/// old manager loses the entry. As in ADUC, the change of the manager moves the permission.</para>
/// </remarks>
public sealed partial class PermissionOptionFieldViewModel : PropertyFieldViewModel
{
    private readonly DnFieldViewModel? _manager;
    private DirectoryObject? _loaded;
    private PermissionOptionReading? _reading;
    private string? _readFailure;

    // The managedBy value the box was last adapted to, and what the box showed before the manager was cleared.
    private string? _adaptedTo;
    private bool _cleared;
    private bool? _beforeClear;

    internal PermissionOptionFieldViewModel(FieldContext context, PermissionOption option, DnFieldViewModel? manager = null)
        : base(context, Attr.NtSecurityDescriptor, PermissionText.Option(context.Localizer, option))
    {
        if (manager is not null && option != PermissionOption.ManagerCanUpdateMembership)
        {
            throw new ArgumentException("Only the manager option follows a manager.", nameof(manager));
        }

        Option = option;
        _manager = manager;
        if (manager is not null)
        {
            manager.StateChanged += (_, _) => AdaptToManager();
        }
    }

    public PermissionOption Option { get; }

    /// <summary>The box: true, false, or null for a partly set option and while the state is not known.</summary>
    [ObservableProperty]
    public partial bool? IsChecked { get; set; }

    /// <summary>The box as read from the domain controller.</summary>
    public bool? OriginalChecked { get; private set; }

    /// <summary>
    /// The box has three states: an option that is only partly set starts with the mixed (indeterminate) mark, and
    /// clicking it goes through off and on back to "as read". Every other option is a plain check box.
    /// </summary>
    public bool IsThreeState => _reading is not null && OriginalChecked is null;

    /// <summary>What the DACL says (null until it was read).</summary>
    public PermissionOptionValue? State => _reading?[Option];

    /// <summary>
    /// Why the option is not simply on or off (partly set, does not apply, unreadable), or null; with another manager in
    /// the box of the manager, what that manager decides.
    /// </summary>
    [ObservableProperty]
    public partial string? Note { get; private set; }

    /// <summary>The DACL is read by itself; nothing of it belongs to the sheet's read.</summary>
    internal override IReadOnlyList<string> WrittenAttributes => [];

    private bool IsManagerChanged => _manager is { IsDirty: true };

    private bool IsManagerCleared => IsManagerChanged && _manager!.Value is null;

    /// <summary>
    /// Another manager in the box, but the permissions of the group may not be written: the previous one keeps the entry.
    /// </summary>
    private bool OldManagerKeeps => IsManagerChanged && OriginalChecked == true && _reading is { CanWriteDacl: false };

    internal override async Task LoadDetailsAsync(CancellationToken cancellationToken)
    {
        if (_loaded is not { } loaded)
        {
            return;
        }

        try
        {
            var reading = await Context.ReadPermissionOptionsAsync(loaded, cancellationToken).ConfigureAwait(true);
            if (ReferenceEquals(loaded, _loaded))
            {
                Show(reading);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Read again or stopped: the box stays mixed and read-only.
        }
        catch (DirectoryException ex)
        {
            if (ReferenceEquals(loaded, _loaded))
            {
                _readFailure = Localizer.Format(L.PermissionOptions.ReadFailed, Context.Services.Errors.Translate(ex));
                UpdateAccess();
                OnEdited();
            }
        }
    }

    internal override IEnumerable<BatchOperation> GetOperations() =>
        // Without a manager the box is read-only, yet the old manager must still lose the entry (ComputeIsDirty).
        IsDirty ? CreateOperations() : [];

    internal override bool Shows(ValidationIssue issue) => issue.Attribute is null && Option switch
    {
        PermissionOption.ProtectFromDeletion => issue.Code is IssueCodes.ProtectNotApplicable or IssueCodes.ParentSecurityNotReadable
            or IssueCodes.ParentSecurityNotWritable or IssueCodes.ParentHasErrors or IssueCodes.PermissionOptionHeld
            or IssueCodes.SecurityNotReadable or IssueCodes.SecurityNotWritable,
        // Not CannotChangePasswordMustChange: the operator may solve it on the other box, and a finding on this one stays
        // until this one is touched.
        PermissionOption.CannotChangePassword => issue.Code is IssueCodes.CannotChangePasswordNotApplicable
            or IssueCodes.PermissionOptionHeld or IssueCodes.SecurityNotReadable or IssueCodes.SecurityNotWritable,
        _ => issue.Code is IssueCodes.ManagerUpdateNotApplicable or IssueCodes.GroupWithoutManager
            or IssueCodes.GroupManagerNotReadable or IssueCodes.GroupManagerWithoutSid or IssueCodes.PermissionOptionHeld
            or IssueCodes.SecurityNotReadable or IssueCodes.SecurityNotWritable,
    };

    /// <summary>
    /// ADUC refuses "User must change password at next logon" for an account that cannot change its password. The planner
    /// sees it only when the request holds this option, so a box that was not touched says it here (also when only one of
    /// the two entries is there: that already stops the password change).
    /// </summary>
    internal override ValidationIssue? CheckRequest(IReadOnlyList<BatchOperation> operations)
    {
        if (Option != PermissionOption.CannotChangePassword || IsDirty
            || State?.State is not (PermissionOptionState.On or PermissionOptionState.Partial)
            || !operations.Any(TurnsOnMustChange))
        {
            return null;
        }

        return new ValidationIssue(IssueSeverity.Error, IssueCodes.CannotChangePasswordMustChange,
            "'User cannot change password' cannot be combined with 'User must change password at next logon'.");

        static bool TurnsOnMustChange(BatchOperation operation) => operation switch
        {
            RequirePasswordChangeOperation { Required: true } => true,
            ResetPasswordOperation { MustChangeAtNextLogon: true } => true,
            SetValuesOperation { Values: ["0"] } set => string.Equals(set.Attribute, Attr.PwdLastSet, StringComparison.OrdinalIgnoreCase),
            _ => false,
        };
    }

    protected override void LoadCore(DirectoryObject obj)
    {
        _loaded = obj;
        _reading = null;
        _readFailure = null;
        _cleared = false;
        OriginalChecked = null;
        IsChecked = null;
        Note = null;
        OnPropertyChanged(nameof(IsThreeState));
        OnPropertyChanged(nameof(State));
    }

    protected override void RevertCore()
    {
        _cleared = false;
        IsChecked = OriginalChecked;
    }

    protected override bool ComputeIsDirty()
    {
        if (_reading is not { } reading || _readFailure is not null)
        {
            return false;
        }

        if (IsManagerCleared)
        {
            // The entry of the old manager goes with the manager.
            return OriginalChecked == true && reading.CanWriteDacl;
        }

        return !IsReadOnly && IsChecked is { } value && (value != OriginalChecked || (value && IsManagerChanged));
    }

    protected override IEnumerable<BatchOperation> CreateOperations() =>
        [new SetPermissionOptionOperation(Option, IsChecked == true && !IsManagerCleared)];

    private protected override (bool IsReadOnly, string? Reason) ComputeAccess()
    {
        if (_readFailure is { } failure)
        {
            return (true, failure);
        }

        if (_reading is not { } reading)
        {
            return (true, null);
        }

        var value = reading[Option];
        if (OldManagerKeeps)
        {
            return (true, IssueText(IssueCodes.SecurityNotWritable));
        }

        if (IsManagerCleared)
        {
            return (true, PermissionText.Reason(Localizer, PermissionOptionReason.NoManager));
        }

        // With the parent's DACL unreadable the object's own entry is known, and turning the protection off needs no more.
        var unknown = value.State == PermissionOptionState.Unreadable && value.Reason != PermissionOptionReason.ParentNotReadable;
        if (unknown || (value.State == PermissionOptionState.NotApplicable && !IsDecidedByAnotherManager(value)))
        {
            return (true, PermissionText.Reason(Localizer, value.Reason));
        }

        if (!reading.CanWriteDacl)
        {
            return (true, IssueText(IssueCodes.SecurityNotWritable));
        }

        if (Option == PermissionOption.ProtectFromDeletion && value.State == PermissionOptionState.Off && !reading.CanWriteParentDacl)
        {
            return (true, IssueText(IssueCodes.ParentSecurityNotWritable, ParentName(reading.DistinguishedName)));
        }

        return (false, null);
    }

    partial void OnIsCheckedChanged(bool? value) => OnEdited();

    private static string NameOf(string? distinguishedName) =>
        DistinguishedName.TryParse(distinguishedName, out var dn) && !dn.IsRoot ? dn.Name : distinguishedName ?? string.Empty;

    private static string ParentName(string distinguishedName) =>
        DistinguishedName.TryParse(distinguishedName, out var dn) && dn.Parent is { IsRoot: false } parent ? parent.Name : distinguishedName;

    private string IssueText(string code, params object[] arguments) =>
        Localizer.Format(DisplayNames.IssueKey(code), arguments);

    /// <summary>Another manager (also the first one) decides whether the option applies; the planner reads it.</summary>
    private bool IsDecidedByAnotherManager(PermissionOptionValue value) => IsManagerChanged && value.Reason
        is PermissionOptionReason.NoManager or PermissionOptionReason.ManagerNotFound or PermissionOptionReason.ManagerWithoutSid;

    private void UpdateNote()
    {
        if (_reading?[Option] is not { } value)
        {
            Note = null;
            return;
        }

        if (OldManagerKeeps)
        {
            Note = Localizer.Format(L.PermissionOptions.OldManagerKeeps, _reading.ManagerName ?? NameOf(_reading.ManagerDn));
            return;
        }

        // A manager who cannot be read may hold an entry that nothing here can show.
        if (IsManagerChanged && value.Reason == PermissionOptionReason.ManagerNotFound)
        {
            Note = Localizer[L.PermissionOptions.PreviousManagerUnreadable];
            return;
        }

        var reason = IsManagerCleared ? PermissionOptionReason.NoManager
            : value.State is PermissionOptionState.On or PermissionOptionState.Off || IsDecidedByAnotherManager(value) ? PermissionOptionReason.None
            : value.Reason;
        Note = PermissionText.Reason(Localizer, reason);
    }

    private void Show(PermissionOptionReading reading)
    {
        _reading = reading;
        var value = reading[Option];
        OriginalChecked = value.State switch
        {
            PermissionOptionState.On => true,
            PermissionOptionState.Off or PermissionOptionState.NotApplicable => false,
            _ => null,
        };
        OnPropertyChanged(nameof(IsThreeState));
        IsChecked = OriginalChecked;
        _adaptedTo = _manager?.OriginalValue;
        UpdateNote();
        UpdateAccess();
        AdaptToManager(); // the manager box may have been changed while the DACL was read
        OnPropertyChanged(nameof(State));
        OnEdited();
    }

    private void AdaptToManager()
    {
        if (_manager is null || _reading is null || string.Equals(_manager.Value, _adaptedTo, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _adaptedTo = _manager.Value;
        UpdateNote();
        UpdateAccess();
        if (OldManagerKeeps)
        {
            // The box keeps showing what the permissions will hold after Apply.
            _cleared = false;
            IsChecked = OriginalChecked;
        }
        else if (IsManagerCleared)
        {
            if (!_cleared)
            {
                _cleared = true;
                _beforeClear = IsChecked;
            }

            IsChecked = false;
        }
        else if (_cleared)
        {
            _cleared = false;
            IsChecked = _beforeClear;
        }
        else if (!IsManagerChanged && _reading[Option].State == PermissionOptionState.NotApplicable)
        {
            // Back at the manager (or none) for whom the option does not apply: nothing the box says could be written.
            IsChecked = OriginalChecked;
        }

        OnEdited();
    }
}
