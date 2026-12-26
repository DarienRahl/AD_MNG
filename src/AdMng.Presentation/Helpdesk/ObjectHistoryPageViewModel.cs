using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Helpdesk;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using AdMng.Presentation.PropertySheets;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Helpdesk;

/// <summary>When and on which DC one attribute was last written. Directory metadata: memory only.</summary>
public sealed record AttributeHistoryRowViewModel
{
    /// <summary>The LDAP name.</summary>
    public required string Attribute { get; init; }

    /// <summary>The friendly name.</summary>
    public required string Name { get; init; }

    public required DateTimeOffset Changed { get; init; }

    public required string ChangedText { get; init; }

    public required int Version { get; init; }

    /// <summary>The originating DC with its site.</summary>
    public required string DomainController { get; init; }

    /// <summary>The attribute only.</summary>
    public override string ToString() => Attribute;
}

/// <summary>When and on which DC one linked value (a member, the manager) was last written. Memory only.</summary>
public sealed record LinkedValueHistoryRowViewModel
{
    public required string Attribute { get; init; }

    public required string Name { get; init; }

    /// <summary>The linked object's name; for a deleted object the name it had, said to be deleted.</summary>
    public required string ObjectName { get; init; }

    /// <summary>The linked object was deleted.</summary>
    public required bool IsObjectDeleted { get; init; }

    public required string ObjectDn { get; init; }

    public required bool IsRemoved { get; init; }

    /// <summary>"Present" or "Removed".</summary>
    public required string StateText { get; init; }

    public required DateTimeOffset Changed { get; init; }

    public required string ChangedText { get; init; }

    public required string CreatedText { get; init; }

    public required string RemovedText { get; init; }

    public required int Version { get; init; }

    public required string DomainController { get; init; }

    /// <summary>The attribute only (the linked object is directory data).</summary>
    public override string ToString() => IsRemoved ? $"{Attribute} (removed)" : Attribute;
}

/// <summary>
/// The History page of an object (design note p5-helpdesk.md): the replication metadata of its attributes and linked
/// values, read when the tab is first shown. Active Directory keeps no old values and no author, and the page says so.
/// Read only; nothing is stored.
/// </summary>
public sealed partial class ObjectHistoryPageViewModel : HelpdeskPageViewModel
{
    public const string PageKey = L.Helpdesk.HistoryPage;

    private string _dn = string.Empty;
    private OperationScope? _reading;
    private bool _activated;

    internal ObjectHistoryPageViewModel(FieldContext context)
        : base(context, PageKey, context.Localizer[L.Helpdesk.HistoryPage])
    {
    }

    /// <summary>One row per attribute, the newest write first.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<AttributeHistoryRowViewModel> Attributes { get; private set; } = [];

    /// <summary>One row per linked value (also removed ones), the newest write first.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<LinkedValueHistoryRowViewModel> LinkedValues { get; private set; } = [];

    /// <summary>That the DC gives no replication metadata, or null.</summary>
    [ObservableProperty]
    public partial string? NotAvailableNote { get; private set; }

    /// <summary>That not all linked values were read, or null.</summary>
    [ObservableProperty]
    public partial string? TruncatedNote { get; private set; }

    /// <summary>That some metadata values could not be read, or null.</summary>
    [ObservableProperty]
    public partial string? UnreadableNote { get; private set; }

    /// <summary>What Active Directory keeps: no old values, no author.</summary>
    public string Explanation => Context.Localizer[L.Helpdesk.HistoryExplanation];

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
            var localizer = Context.Localizer;
            var zone = Context.Services.Time.LocalTimeZone;

            // Reading and building the rows (up to thousands) happen off the UI thread.
            var (history, attributes, linked) = await Task.Run(
                async () =>
                {
                    var read = await ReplicationHistoryReader.ReadAsync(session, dn, token).ConfigureAwait(false);
                    return (read, AttributeRows(read, localizer, zone), LinkedRows(read, localizer, zone));
                },
                token).ConfigureAwait(true);
            if (scope.IsEnded)
            {
                return;
            }

            Attributes = attributes;
            LinkedValues = linked;
            NotAvailableNote = history.IsAvailable ? null : localizer[L.Helpdesk.HistoryNotAvailable];
            TruncatedNote = history.LinkedValuesTruncated
                ? localizer.Format(L.Helpdesk.HistoryTruncated, ReplicationHistoryReader.MaxLinkedValues)
                : null;
            UnreadableNote = history.UnreadableValues > 0 ? localizer.Format(L.Helpdesk.HistoryUnreadable, history.UnreadableValues) : null;
            Status.SetIdle(history.IsAvailable ? localizer.Format(L.Helpdesk.HistorySummary, attributes.Count, linked.Count) : null);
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

    private List<AttributeHistoryRowViewModel> AttributeRows(ObjectReplicationHistory history, ILocalizer localizer, TimeZoneInfo zone) =>
    [
        .. history.Attributes
            .OrderByDescending(e => e.LastOriginatingChange)
            .ThenBy(e => e.AttributeName, StringComparer.OrdinalIgnoreCase)
            .Select(e => new AttributeHistoryRowViewModel
            {
                Attribute = e.AttributeName,
                Name = Context.Label(e.AttributeName),
                Changed = e.LastOriginatingChange,
                ChangedText = HelpdeskText.Moment(localizer, e.LastOriginatingChange, zone),
                Version = e.Version,
                DomainController = DcText(localizer, history.DcOf(e)),
            }),
    ];

    private List<LinkedValueHistoryRowViewModel> LinkedRows(ObjectReplicationHistory history, ILocalizer localizer, TimeZoneInfo zone) =>
    [
        .. history.LinkedValues
            .OrderByDescending(e => e.LastOriginatingChange)
            .ThenBy(e => e.ObjectDn, StringComparer.OrdinalIgnoreCase)
            .Select(e => LinkedRow(history, e, localizer, zone)),
    ];

    private LinkedValueHistoryRowViewModel LinkedRow(
        ObjectReplicationHistory history, LinkValueReplicationEntry entry, ILocalizer localizer, TimeZoneInfo zone)
    {
        var deleted = RecycleBin.IsDeletedObjectDn(entry.ObjectDn);
        return new LinkedValueHistoryRowViewModel
        {
            Attribute = entry.AttributeName,
            Name = Context.Label(entry.AttributeName),
            ObjectName = NameOf(localizer, entry.ObjectDn, deleted),
            IsObjectDeleted = deleted,
            ObjectDn = entry.ObjectDn,
            IsRemoved = entry.IsRemoved,
            StateText = localizer[entry.IsRemoved ? L.Helpdesk.HistoryRemoved : L.Helpdesk.HistoryPresent],
            Changed = entry.LastOriginatingChange,
            ChangedText = HelpdeskText.Moment(localizer, entry.LastOriginatingChange, zone),
            CreatedText = HelpdeskText.Moment(localizer, entry.Created, zone),
            RemovedText = HelpdeskText.Moment(localizer, entry.Deleted, zone),
            Version = entry.Version,
            DomainController = DcText(localizer, history.DcOf(entry)),
        };
    }

    private static string DcText(ILocalizer localizer, OriginatingDc? dc) => dc switch
    {
        null => localizer[L.Helpdesk.HistoryUnknownDc],
        { Site: null } => dc.Name,
        _ => localizer.Format(L.Helpdesk.HistoryDcWithSite, dc.Name, dc.Site),
    };

    private static string NameOf(ILocalizer localizer, string dn, bool deleted)
    {
        // A deleted object's RDN is mangled ("name", newline, "DEL:" and its GUID): only the name it had is shown.
        var name = DistinguishedName.TryParse(dn, out var parsed) && !parsed.IsRoot ? RecycleBin.RemoveDeletedMarker(parsed.Name) : dn;
        return deleted ? localizer.Format(L.Helpdesk.HistoryDeletedObject, name) : name;
    }
}
