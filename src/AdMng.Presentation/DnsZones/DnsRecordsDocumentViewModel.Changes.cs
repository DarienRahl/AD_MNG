using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.DnsZones;
using AdMng.Core.DnsZones.Changes;
using AdMng.Core.Ldap;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.DnsZones;

/// <summary>
/// The record changes of the records tabs (docs/dev/n2-dns-writes.md 6): <i>Add record</i>, <i>Change</i> and <i>Delete</i>.
/// Each of them ends in the change plan preview (rule 5): the editor (add and change) builds a request, the planner reads
/// everything again from the window's DC off the UI thread (the status line says so, with Stop), and the preview executes,
/// shows the results and offers the undo. A deletion and a protected name are typed to be confirmed, also on the undo plan.
/// Afterwards the tab is read again. Why a command is off is its <c>…DisabledReason</c>.
/// </summary>
public sealed partial class DnsRecordsDocumentViewModel
{
    /// <summary>A change is being edited, planned or previewed: the three commands wait for it.</summary>
    [ObservableProperty]
    public partial bool IsChanging { get; private set; }

    /// <summary>Why <i>Add record</i> is off; null when it is on.</summary>
    public string? AddRecordDisabledReason
    {
        get
        {
            if (CommonBlocker() is { } blocker)
            {
                return blocker;
            }

            if (Request.IsSearch)
            {
                return Localizer[L.DnsZones.ChangeOpenZone];
            }

            if (_zone is not { } zone)
            {
                return Localizer[L.DnsZones.ChangeZoneNotRead];
            }

            return DnsRecordRules.CanEdit(zone) ? null : Localizer[L.DnsZones.ChangeZoneNotEditable];
        }
    }

    /// <summary>Why <i>Change</i> is off; null when it is on.</summary>
    public string? ChangeRecordDisabledReason
    {
        get
        {
            if (RowBlocker() is { } blocker)
            {
                return blocker;
            }

            // A record that cannot be written back exactly can only be deleted.
            return SelectedRow?.Record is { } record && DnsRecordSpec.TryDecode(record) is not null ? null : Localizer[L.DnsZones.ChangeNotDecoded];
        }
    }

    /// <summary>Why <i>Delete</i> is off; null when it is on.</summary>
    public string? DeleteRecordDisabledReason => RowBlocker();

    [RelayCommand(CanExecute = nameof(CanAddRecord))]
    private async Task AddRecordAsync()
    {
        if (!CanAddRecord() || _zone is not { } zone || Services.Sessions.Current is not { } session)
        {
            return;
        }

        using var editor = new DnsRecordEditorViewModel(Services.Ui, zone, ProposedTtl());
        await EditAsync(session, editor).ConfigureAwait(true);
    }

    private bool CanAddRecord() => AddRecordDisabledReason is null;

    [RelayCommand(CanExecute = nameof(CanChangeRecord))]
    private async Task ChangeRecordAsync()
    {
        if (!CanChangeRecord() || SelectedRow is not { Record: { } record } row || DnsRecordSpec.TryDecode(record) is not { } spec
            || Services.Sessions.Current is not { } session)
        {
            return;
        }

        using var editor = new DnsRecordEditorViewModel(Services.Ui, row.Zone, row.Node, record, spec);
        await EditAsync(session, editor).ConfigureAwait(true);
    }

    private bool CanChangeRecord() => ChangeRecordDisabledReason is null;

    [RelayCommand(CanExecute = nameof(CanDeleteRecord))]
    private async Task DeleteRecordAsync()
    {
        if (!CanDeleteRecord() || SelectedRow is not { Record: { } record } row || Services.Sessions.Current is not { } session)
        {
            return;
        }

        var request = DnsRecordRequest.Delete(row.Zone.Dn, row.NodeDn, record.Raw) with
        {
            Title = Localizer.Format(L.DnsZones.DeleteTitle, row.FullName, row.TypeText),
        };
        IsChanging = true;
        try
        {
            await PlanAndPreviewAsync(session, request).ConfigureAwait(true);
        }
        finally
        {
            IsChanging = false;
        }
    }

    private bool CanDeleteRecord() => DeleteRecordDisabledReason is null;

    /// <summary>The editor, then the plan and its preview.</summary>
    private async Task EditAsync(IDirectorySession session, DnsRecordEditorViewModel editor)
    {
        IsChanging = true;
        try
        {
            if (await Services.Dialogs.ShowRecordEditorAsync(editor).ConfigureAwait(true) && editor.Result is { } request)
            {
                await PlanAndPreviewAsync(session, request).ConfigureAwait(true);
            }
        }
        finally
        {
            IsChanging = false;
        }
    }

    private async Task PlanAndPreviewAsync(IDirectorySession session, DnsRecordRequest request)
    {
        // The editor can stay open for a long time: nothing is planned for a session that ended meanwhile.
        if (IsDisposed || !IsCurrent(session))
        {
            return;
        }

        DnsRecordPlan planned;
        using (var operation = Status.Begin(Localizer.Format(L.DnsZones.Preparing, request.Title), new PageStatusLog(L.DnsZones.Preparing)))
        using (var linked = CancellationTokenSource.CreateLinkedTokenSource(operation.Token, Services.Lifetime))
        {
            try
            {
                var token = linked.Token;
                planned = await Task.Run(() => Services.Planner.PlanAsync(session, request, token), token).ConfigureAwait(true);
                token.ThrowIfCancellationRequested();
            }
            catch (OperationCanceledException)
            {
                // Stopped by the operator: the line says so. Replaced by a read or the window closed: nothing to say.
                if (operation.IsCancelling)
                {
                    operation.CompleteAttention(Localizer[L.DnsZones.PreparingStopped], new PageStatusLog(L.DnsZones.PreparingStopped));
                }

                return;
            }
            catch (Exception ex) when (IsExpected(ex))
            {
                var code = ResultCode.Of(ex);
                operation.CompleteError(
                    PageStatusText.Failure(
                        Localizer.Format(L.DnsZones.PrepareFailed, request.Title), Services.Errors.Translate(ex), code: code),
                    new PageStatusLog(L.DnsZones.PrepareFailed).WithCode(code));
                return;
            }
        }

        // A plan of a session that ended meanwhile is never previewed (rule 4: it would run on another DC).
        if (IsDisposed || !IsCurrent(session))
        {
            return;
        }

        await PreviewAsync(session, request, planned).ConfigureAwait(true);
    }

    /// <summary>The change plan preview, then the tab read again when something ran.</summary>
    private async Task PreviewAsync(IDirectorySession session, DnsRecordRequest request, DnsRecordPlan planned)
    {
        var confirmation = planned.TypedConfirmation;
        var preview = new ChangePlanPreviewViewModel(Services.Ui, Services.Engines, new ChangePlanPreviewRequest(planned.Plan, request.Title)
        {
            Notes =
            [
                Localizer.Format(L.DnsZones.NoteWrittenTo, session.Info.Server),
                Localizer[L.DnsZones.NotePolling],
                Localizer[L.DnsZones.NoteSerial],
            ],
            ConfirmationText = confirmation,
            ConfirmationMessage = confirmation is null ? null : ConfirmationMessage(session, confirmation),

            // The preview opens right after the editor, whose OK Enter presses: a second Enter must not write the record.
            ExecuteByEnter = false,

            // Undoing an added record deletes it: that asks for the name too.
            UndoConfirmation = undo => undo.Objects.SelectMany(o => o.Changes).Select(c => c.Dns?.ConfirmationText)
                .FirstOrDefault(text => text is not null) is { } text
                    ? new PlanConfirmation(text, ConfirmationMessage(session, text))
                    : null,
        });
        bool ran;
        try
        {
            var changed = await Services.Dialogs.ShowPlanPreviewAsync(preview).ConfigureAwait(true);
            ran = changed || preview.ChangedDirectory || preview.Result is not null;
        }
        finally
        {
            // The window disposes it when it closes; disposing twice is safe (and needed when no window was shown).
            preview.Dispose();
        }

        if (!ran || IsDisposed)
        {
            return;
        }

        await LoadAsync().ConfigureAwait(true);
        SelectWritten(planned.Plan.Objects[0]);
    }

    /// <summary>
    /// After the read, selects the record of the step again, found by its bytes: the added or changed value where the node
    /// holds it, else the old one (undone, or nothing was written). Never another record of the name, because <i>Change</i>
    /// and <i>Delete</i> act on the selection.
    /// </summary>
    private void SelectWritten(ObjectPlan node)
    {
        if (node.Changes.Select(change => change.Dns).FirstOrDefault(dns => dns is not null) is { } dns)
        {
            SelectedRow = RowOf(node.DistinguishedName, dns.Added) ?? RowOf(node.DistinguishedName, dns.Removed);
        }
    }

    /// <summary>The shown row of the node that holds one of <paramref name="values"/>; never the row of a deleted name.</summary>
    private DnsRecordRowViewModel? RowOf(string nodeDn, IReadOnlyList<ReadOnlyMemory<byte>> values) =>
        Rows.FirstOrDefault(row => row.Record is { Type: not DnsRecordType.Tombstone } record
            && DistinguishedName.AreEqual(row.NodeDn, nodeDn)
            && values.Any(value => value.Span.SequenceEqual(record.Raw.Span)));

    private string ConfirmationMessage(IDirectorySession session, string name) =>
        Localizer.Format(L.DnsZones.ConfirmRecord, name, Connections.ConfirmationText.Domain(session))
        + Environment.NewLine + Environment.NewLine + Localizer.Format(L.Delete.TypeToConfirm, name);

    /// <summary>
    /// The TTL proposed for a new record: the minimum TTL of the zone's SOA record as the tab read it; null while the apex
    /// is not read (the planner then takes it).
    /// </summary>
    private uint? ProposedTtl()
    {
        var apex = _all.Where(row => row.Name == "@" && row.Record is not null).Select(row => row.Record!).ToList();
        return IsComplete || apex.Exists(record => record.Data is DnsSoaData) ? DnsRecordRules.ProposedTtl(apex) : null;
    }

    private bool IsCurrent(IDirectorySession session) => ReferenceEquals(Services.Sessions.Current, session);

    /// <summary>What stops all three: no connection, a read or another change.</summary>
    private string? CommonBlocker()
    {
        if (Services.Sessions.Current is null)
        {
            return Localizer[L.Errors.NotConnected];
        }

        if (IsLoading)
        {
            return Localizer[L.DnsZones.ChangeWhileReading];
        }

        return IsChanging ? Localizer[L.DnsZones.ChangeBusy] : null;
    }

    /// <summary>What stops <i>Change</i> and <i>Delete</i> of the selected row.</summary>
    private string? RowBlocker()
    {
        if (CommonBlocker() is { } blocker)
        {
            return blocker;
        }

        if (SelectedRow is not { } row)
        {
            return Localizer[L.DnsZones.ChangeSelectRecord];
        }

        if (!DnsRecordRules.CanEdit(row.Zone))
        {
            return Localizer[L.DnsZones.ChangeZoneNotEditable];
        }

        if (row.IsDeleted || row.Record is null)
        {
            return Localizer[L.DnsZones.ChangeRecordDeleted];
        }

        if (row.IsTruncated)
        {
            return Localizer[L.DnsZones.ChangeTruncated];
        }

        return DnsRecordRules.IsEditableType(row.Type) ? null : Localizer.Format(L.DnsZones.ChangeTypeNotEditable, row.TypeText);
    }

    /// <summary>The state the commands depend on changed: they and their reasons are evaluated again.</summary>
    private void RefreshChangeCommands()
    {
        OnPropertyChanged(nameof(AddRecordDisabledReason));
        OnPropertyChanged(nameof(ChangeRecordDisabledReason));
        OnPropertyChanged(nameof(DeleteRecordDisabledReason));
        AddRecordCommand.NotifyCanExecuteChanged();
        ChangeRecordCommand.NotifyCanExecuteChanged();
        DeleteRecordCommand.NotifyCanExecuteChanged();
    }

    partial void OnSelectedRowChanged(DnsRecordRowViewModel? value) => RefreshChangeCommands();

    partial void OnIsChangingChanged(bool value) => RefreshChangeCommands();
}
