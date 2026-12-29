using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.RareTabs;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.PropertySheets;

// The fields of the UNIX Attributes tab (docs/dev/p6-aduc-tabs.md 3.2). The reads of the groups run only while the tab is
// in use: they start when it is first shown and follow every later read of the object.

/// <summary>A number of the RFC 2307 attributes (<c>uidNumber</c>, <c>gidNumber</c>): 0 to 2147483647, empty clears it.</summary>
public partial class UnixIdFieldViewModel : PropertyFieldViewModel
{
    internal UnixIdFieldViewModel(FieldContext context, string attribute, string label)
        : base(context, attribute, label)
    {
    }

    /// <summary>Pending value (two-way).</summary>
    [ObservableProperty]
    public partial string Value { get; set; } = string.Empty;

    /// <summary>Value as read from the domain controller.</summary>
    public string OriginalValue { get; private set; } = string.Empty;

    partial void OnValueChanged(string value)
    {
        OnEdited();
        OnValueEdited();
    }

    /// <summary>After <see cref="Value"/> changed - also while the field is loaded or reverted.</summary>
    private protected virtual void OnValueEdited()
    {
    }

    protected override void LoadCore(DirectoryObject obj)
    {
        OriginalValue = obj.GetString(Attribute) ?? string.Empty;
        Value = OriginalValue;
    }

    protected override void RevertCore() => Value = OriginalValue;

    protected override bool ComputeIsDirty()
    {
        var text = Value.Trim();
        return UnixIdRules.TryParse(text, out var edited) && UnixIdRules.TryParse(OriginalValue, out var original)
            ? edited != original
            : !string.Equals(text, OriginalValue, StringComparison.Ordinal);
    }

    protected override string? Validate()
    {
        var text = Value.Trim();
        if (text.Length == 0)
        {
            return Context.Mandatory.Contains(Attribute) ? Localizer[L.Fields.Required] : null;
        }

        return UnixIdRules.TryParse(text, out _) ? null : Localizer[L.RareTabs.NumberInvalid];
    }

    protected override IEnumerable<BatchOperation> CreateOperations()
    {
        var text = Value.Trim();
        if (text.Length == 0)
        {
            return [new SetValuesOperation(Attribute, [])];
        }

        return UnixIdRules.TryParse(text, out var number)
            ? [new SetValuesOperation(Attribute, [number.ToString(CultureInfo.InvariantCulture)])]
            : [];
    }
}

/// <summary>
/// The GID of a user's primary group (<c>gidNumber</c>) with the name of the group that has it, and "Choose group…", which
/// takes the GID of a picked group (a group without a GID is refused).
/// </summary>
public sealed partial class UnixGroupFieldViewModel : UnixIdFieldViewModel
{
    /// <summary>How long typing has to pause before the group of the typed number is looked up.</summary>
    internal static readonly TimeSpan TypingDelay = TimeSpan.FromMilliseconds(300);

    private readonly SerialCancellation _lookups = new();
    private bool _activated;
    private bool _loadingValue;

    // Changes with every read of the object: what was picked before is not applied to what is shown now.
    private int _generation;

    internal UnixGroupFieldViewModel(FieldContext context)
        : base(context, Attr.GidNumber, context.Localizer[L.RareTabs.PrimaryGid])
    {
    }

    /// <summary>The name of the group (or groups) with the GID, that none has it, that it is being read; empty before.</summary>
    [ObservableProperty]
    public partial string GroupText { get; private set; } = string.Empty;

    /// <summary>Why the picked group was not used, or null.</summary>
    [ObservableProperty]
    public partial string? ChooseError { get; private set; }

    [ObservableProperty]
    public partial bool IsResolving { get; private set; }

    private bool IsSessionCurrent => ReferenceEquals(Context.Services.Sessions.Current, Context.Session);

    internal override Task ActivateAsync()
    {
        if (_activated)
        {
            return Task.CompletedTask;
        }

        _activated = true;
        return LookUpAsync(TimeSpan.Zero, CancellationToken.None);
    }

    internal override Task LoadDetailsAsync(CancellationToken cancellationToken) =>
        _activated ? LookUpAsync(TimeSpan.Zero, cancellationToken) : Task.CompletedTask;

    internal override void EndOperations()
    {
        _lookups.Cancel();
        IsResolving = false;
    }

    private protected override void OnValueEdited()
    {
        ChooseError = null;
        if (_loadingValue)
        {
            return;
        }

        GroupText = string.Empty;
        if (_activated)
        {
            LookUpAsync(TypingDelay, CancellationToken.None).Forget();
        }
    }

    protected override void OnAccessChanged() => ChooseGroupCommand.NotifyCanExecuteChanged();

    protected override void LoadCore(DirectoryObject obj)
    {
        _generation++;
        _lookups.Cancel();
        IsResolving = false;
        _loadingValue = true;
        try
        {
            base.LoadCore(obj);
        }
        finally
        {
            _loadingValue = false;
        }

        GroupText = string.Empty;
    }

    /// <summary>Takes the GID of a picked group.</summary>
    [RelayCommand(CanExecute = nameof(IsEditable))]
    private async Task ChooseGroupAsync()
    {
        ChooseError = null;
        var generation = _generation;
        var picked = await Context.Services.Dialogs.PickObjectsAsync(Context.Session, [ObjectKind.Group], multiSelect: false).ConfigureAwait(true);
        if (picked.Count == 0 || generation != _generation || !IsSessionCurrent)
        {
            return;
        }

        UnixGroup? group;
        try
        {
            var session = Context.Session;
            var dn = picked[0];
            group = await Task.Run(() => UnixGroupReader.ReadAsync(session, dn, CancellationToken.None)).ConfigureAwait(true);
        }
        catch (DirectoryException ex)
        {
            ChooseError = Localizer.Format(L.RareTabs.GroupReadFailed, Context.Services.Errors.Translate(ex));
            return;
        }

        if (generation != _generation || IsReadOnly)
        {
            return;
        }

        if (group is null)
        {
            ChooseError = Localizer[L.Fields.NotFound];
        }
        else if (group.GidNumber is not { } gid)
        {
            ChooseError = Localizer.Format(L.RareTabs.GroupWithoutGid, group.Name);
        }
        else
        {
            Value = gid.ToString(CultureInfo.InvariantCulture);

            // Picked, not typed: the name is looked up at once (this replaces the delayed lookup of the change).
            await LookUpAsync(TimeSpan.Zero, CancellationToken.None).ConfigureAwait(true);
        }
    }

    private async Task LookUpAsync(TimeSpan delay, CancellationToken outer)
    {
        var token = _lookups.Next();
        if (!UnixIdRules.TryParse(Value, out var gid) || !IsSessionCurrent)
        {
            GroupText = string.Empty;
            IsResolving = false;
            return;
        }

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, outer);
        try
        {
            if (delay > TimeSpan.Zero)
            {
                await Task.Delay(delay, Context.Services.Time, linked.Token).ConfigureAwait(true);
            }

            IsResolving = true;
            GroupText = Localizer[L.Common.Loading];
            var session = Context.Session;
            var cancellationToken = linked.Token;
            var groups = await Task.Run(() => UnixGroupReader.FindByGidAsync(session, gid, cancellationToken), cancellationToken).ConfigureAwait(true);
            linked.Token.ThrowIfCancellationRequested();
            GroupText = groups.Count == 0
                ? Localizer[L.RareTabs.NoGroupWithGid]
                : string.Join(", ", groups.Select(g => g.Name));
        }
        catch (OperationCanceledException) when (linked.IsCancellationRequested)
        {
            // A newer lookup says what is shown; a stopped read of the object leaves no "loading" behind.
            if (_lookups.IsCurrent(token))
            {
                GroupText = string.Empty;
            }
        }
        catch (DirectoryException ex) when (_lookups.IsCurrent(token))
        {
            GroupText = Localizer.Format(L.RareTabs.GroupReadFailed, Context.Services.Errors.Translate(ex));
        }
        catch (DirectoryException)
        {
            // A replaced lookup failed.
        }
        finally
        {
            if (_lookups.IsCurrent(token))
            {
                IsResolving = false;
            }
        }
    }
}

/// <summary>A group of the account that has a GID (the read-only list of the UNIX tab).</summary>
public sealed class UnixGroupRowViewModel
{
    internal UnixGroupRowViewModel(UnixGroup group, bool isPrimary, ILocalizer localizer)
    {
        Dn = group.DistinguishedName;
        Name = group.Name;
        GidNumber = group.GidNumber ?? 0;
        IsPrimary = isPrimary;
        Note = isPrimary ? localizer[L.RareTabs.PrimaryGroup] : string.Empty;
        Path = DirectoryItem.Unresolved(group.DistinguishedName, localizer).Path;
    }

    public string Dn { get; }

    public string Name { get; }

    public int GidNumber { get; }

    public bool IsPrimary { get; }

    /// <summary>"Primary group", or empty.</summary>
    public string Note { get; }

    public string Path { get; }

    /// <summary>No name, no DN.</summary>
    public override string ToString() => $"{nameof(UnixGroupRowViewModel)} {{ GidNumber = {GidNumber} }}";
}

/// <summary>
/// The account's direct groups that have a GID, read only: the <c>memberOf</c> groups and the primary group (which is not in
/// <c>memberOf</c>). Read when the tab is first shown.
/// </summary>
public sealed partial class UnixGroupListFieldViewModel : PropertyFieldViewModel
{
    private readonly SerialCancellation _reads = new();
    private DirectoryObject? _object;
    private bool _activated;

    internal UnixGroupListFieldViewModel(FieldContext context)
        : base(context, Attr.MemberOf, context.Localizer[L.RareTabs.GroupsTitle])
    {
        IsInformational = true;
    }

    public BulkObservableCollection<UnixGroupRowViewModel> Items { get; } = [];

    /// <summary>That the groups are read, that none has a GID, why they could not be read; empty otherwise.</summary>
    [ObservableProperty]
    public partial string StatusText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsReading { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenCommand))]
    public partial UnixGroupRowViewModel? SelectedItem { get; set; }

    internal override IReadOnlyList<string> WrittenAttributes => [];

    internal override IReadOnlyList<string> ReadAttributes => [Attr.MemberOf, Attr.PrimaryGroupId, Attr.ObjectSid];

    internal override Task ActivateAsync()
    {
        if (_activated)
        {
            return Task.CompletedTask;
        }

        _activated = true;
        return ReadAsync(CancellationToken.None);
    }

    internal override Task LoadDetailsAsync(CancellationToken cancellationToken) =>
        _activated ? ReadAsync(cancellationToken) : Task.CompletedTask;

    internal override void EndOperations()
    {
        _reads.Cancel();
        IsReading = false;
    }

    [RelayCommand(CanExecute = nameof(CanOpen))]
    private Task OpenAsync(UnixGroupRowViewModel? row)
    {
        var target = row ?? SelectedItem;
        return target is null ? Task.CompletedTask : Context.Services.Dialogs.ShowPropertiesAsync(target.Dn);
    }

    private bool CanOpen(UnixGroupRowViewModel? row) => (row ?? SelectedItem) is not null;

    protected override void LoadCore(DirectoryObject obj)
    {
        _object = obj;
        _reads.Cancel();
        IsReading = false;
        StatusText = string.Empty;
        Items.ReplaceAll([]);
    }

    protected override void RevertCore()
    {
    }

    protected override bool ComputeIsDirty() => false;

    protected override IEnumerable<BatchOperation> CreateOperations() => [];

    private async Task ReadAsync(CancellationToken outer)
    {
        if (_object is not { } obj || !ReferenceEquals(Context.Services.Sessions.Current, Context.Session))
        {
            return;
        }

        var token = _reads.Next();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, outer);
        IsReading = true;
        StatusText = Localizer[L.Common.Loading];
        try
        {
            var session = Context.Session;
            var cancellationToken = linked.Token;
            var (groups, primary) = await Task.Run(() => ReadGroupsAsync(session, obj, cancellationToken), cancellationToken).ConfigureAwait(true);
            linked.Token.ThrowIfCancellationRequested();
            Items.ReplaceAll(groups.Select(g => new UnixGroupRowViewModel(
                g, primary is not null && DistinguishedName.AreEqual(g.DistinguishedName, primary), Localizer)));
            StatusText = Items.Count == 0 ? Localizer[L.RareTabs.NoGroupsWithGid] : string.Empty;
        }
        catch (OperationCanceledException) when (linked.IsCancellationRequested)
        {
            if (_reads.IsCurrent(token))
            {
                StatusText = string.Empty;
            }
        }
        catch (DirectoryException ex) when (_reads.IsCurrent(token))
        {
            StatusText = Localizer.Format(L.RareTabs.GroupReadFailed, Context.Services.Errors.Translate(ex));
        }
        catch (DirectoryException)
        {
            // A replaced read failed.
        }
        finally
        {
            if (_reads.IsCurrent(token))
            {
                IsReading = false;
            }
        }
    }

    private static async Task<(IReadOnlyList<UnixGroup> Groups, string? PrimaryDn)> ReadGroupsAsync(
        IDirectorySession session, DirectoryObject obj, CancellationToken cancellationToken)
    {
        List<string> dns = [.. await DirectoryLookup.AllValuesAsync(session, obj, Attr.MemberOf, cancellationToken).ConfigureAwait(false)];
        var primary = await FindPrimaryGroupAsync(session, obj, cancellationToken).ConfigureAwait(false);
        if (primary is not null && !dns.Any(dn => DistinguishedName.AreEqual(dn, primary)))
        {
            dns.Add(primary);
        }

        return (await UnixGroupReader.ReadWithGidAsync(session, dns, cancellationToken).ConfigureAwait(false), primary);
    }

    /// <summary>The DN of the group of <c>primaryGroupID</c> (SID of the account's domain and that RID), or null.</summary>
    private static async Task<string?> FindPrimaryGroupAsync(IDirectorySession session, DirectoryObject account, CancellationToken cancellationToken)
    {
        if (account.ObjectSid is not { } sid
            || sid.LastIndexOf('-') is not (> 0 and var dash)
            || account.GetInt64(Attr.PrimaryGroupId) is not ({ } rid and > 0 and <= uint.MaxValue))
        {
            return null;
        }

        byte[] bytes;
        try
        {
            bytes = AdConvert.SidToBytes(string.Create(CultureInfo.InvariantCulture, $"{sid[..dash]}-{rid}"));
        }
        catch (Exception ex) when (ex is FormatException or OverflowException)
        {
            return null;
        }

        var search = new DirectorySearch
        {
            BaseDn = session.Info.DefaultNamingContext,
            Filter = LdapFilter.EqualBinary(Attr.ObjectSid, bytes),
            Attributes = [Attr.Name],
            SizeLimit = 1,
        };
        await foreach (var found in session.SearchAsync(search, cancellationToken).ConfigureAwait(false))
        {
            return found.DistinguishedName;
        }

        return null;
    }
}
