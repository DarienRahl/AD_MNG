using AdMng.Core.Directory;
using AdMng.Core.Model;
using AdMng.Core.Schema;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Shell;

/// <summary>
/// Copying values of the list selection (phase 1 "Kopiowanie wartości"): "Kopiuj jako…" (<see cref="CopyAsCommand"/>),
/// Ctrl+C with the visible columns (<see cref="CopyRowsCommand"/>) and the copy buttons of the details pane
/// (<see cref="CopyDetailsValueCommand"/>). Only the clipboard is written; values the formats read come live from the
/// session's DC.
/// </summary>
public sealed partial class ShellViewModel
{
    /// <summary>Copy commands whose CanExecute follows the selection and the session (see <see cref="RefreshCommandStates"/>).</summary>
    private IRelayCommand[] CopyStateCommands => [CopyAsCommand, CopyRowsCommand, CopyRowsWithHeadersCommand];

    /// <summary>
    /// "Kopiuj jako…": the value of <paramref name="format"/> for every selected object, in list order. Formats other than
    /// name, DN and canonical path read the objects again (in batches) - the rows only hold the visible columns. Objects
    /// without the value are skipped and counted in the confirmation. The read is cancelled when the session changes
    /// (disconnect, another connection) or the window closes; nothing is copied then.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanCopyAs))]
    private async Task CopyAsAsync(CopyFormat format, CancellationToken cancellationToken)
    {
        var rows = OrderedSelection();
        var session = Sessions.Current;
        if (rows.Count == 0 || !CanCopyAs(format))
        {
            return;
        }

        var loading = LoadingRowsNote();

        var label = Localizer[ObjectCopyFormats.LabelKey(format)];
        var attributes = ObjectCopyFormats.Attributes(format);
        List<DirectoryObject?> objects;
        if (attributes.Count == 0)
        {
            objects = [.. rows.Select(r => r.Object)];
        }
        else
        {
            try
            {
                var dns = rows.Select(r => r.Dn).ToList();
                var found = await Task.Run(() => DirectoryLookup.ReadManyAsync(session!, dns, attributes, cancellationToken), cancellationToken)
                    .ConfigureAwait(true);
                objects = [.. rows.Select(r => found.GetValueOrDefault(DnKey.For(r.Dn)))];
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // The session changed or the window closed meanwhile: the values would belong to a list that is gone.
                return;
            }
            catch (Exception ex) when (ex is DirectoryException or OperationCanceledException or ObjectDisposedException)
            {
                // A session closed meanwhile may fail the read before the cancellation (posted to the UI thread) lands.
                if (!cancellationToken.IsCancellationRequested && ReferenceEquals(Sessions.Current, session))
                {
                    await _dialogs.ShowErrorAsync(label, Errors.Translate(ex)).ConfigureAwait(true);
                }

                return;
            }

            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }
        }

        var netBios = session?.Info.DomainNetBiosName;
        var values = new List<string>();
        var skipped = 0;
        foreach (var obj in objects)
        {
            if (obj is not null && ObjectCopyFormats.ValueOf(obj, format, netBios) is { } value)
            {
                values.Add(value);
            }
            else
            {
                skipped++;
            }
        }

        var isMail = format == CopyFormat.Mail;
        if (isMail)
        {
            // One recipient once, whoever else has the same address (a contact and its user, a shared mailbox).
            values = [.. values.Distinct(StringComparer.OrdinalIgnoreCase)];
        }

        ClipboardCopy.Values(_clipboard, _notifications, Localizer, values, skipped, ObjectCopyFormats.Separator(format, Settings.Current.MailSeparator), label, isMail, loading);
    }

    private bool CanCopyAs(CopyFormat format)
    {
        if (!HasCopySelection())
        {
            return false;
        }

        var session = Sessions.Current;
        if (ObjectCopyFormats.Attributes(format).Count > 0 && session is null)
        {
            return false;
        }

        if (format == CopyFormat.DomainLogin && string.IsNullOrWhiteSpace(session?.Info.DomainNetBiosName))
        {
            return false;
        }

        return ObjectCopyFormats.IsAllowed(format, session?.Schema);
    }

    /// <summary>Ctrl+C: the selected rows with the visible columns as tab-separated text (Excel, Teams, tickets).</summary>
    [RelayCommand(CanExecute = nameof(HasCopySelection))]
    private Task CopyRowsAsync() => CopySelectedRowsAsync(includeHeaders: false);

    /// <summary>The selected rows with the column headers as the first line.</summary>
    [RelayCommand(CanExecute = nameof(HasCopySelection))]
    private Task CopyRowsWithHeadersAsync() => CopySelectedRowsAsync(includeHeaders: true);

    /// <summary>A copy button of the details pane: the line's value, confirmed with its label.</summary>
    [RelayCommand(CanExecute = nameof(CanCopyDetailsValue))]
    private void CopyDetailsValue(SummaryField? field)
    {
        if (field is { CanCopy: true, CopyText: { } text })
        {
            ClipboardCopy.Value(_clipboard, _notifications, Localizer, text, field.Label);
        }
    }

    private bool CanCopyDetailsValue(SummaryField? field) => field?.CanCopy == true;

    /// <remarks>
    /// Columns with secret values (passwords, LAPS, BitLocker, attributes the schema marks confidential - added in the
    /// column chooser or by a saved view) are left out: a secret is copied only after the explicit reveal of the Attribute
    /// Editor, which keeps it out of the clipboard history. The cells are formatted off the UI thread (a selection of a
    /// large list); the clipboard is written on it.
    /// </remarks>
    private async Task CopySelectedRowsAsync(bool includeHeaders)
    {
        var rows = OrderedSelection();
        if (SelectedDocument is not { } document || rows.Count == 0)
        {
            return;
        }

        var loading = LoadingRowsNote();
        var schema = Sessions.Current?.Schema;
        var columns = document.VisibleColumns.ToList();
        var secret = columns.Where(c => SecretAttributes.IsSecret(c.Attribute, schema)).ToList();
        var copied = columns.Where(c => !secret.Contains(c)).ToList();
        var leftOut = secret.Count == 0 ? null : Localizer.Format(L.Copy.SecretColumnsLeftOut, string.Join(", ", secret.Select(c => c.Header)));
        if (copied.Count == 0)
        {
            if (leftOut is not null)
            {
                _notifications.Show(NotificationSeverity.Warning, leftOut);
            }

            return;
        }

        var headers = copied.Select(c => c.Header).ToList();
        var attributes = copied.Select(c => c.Attribute).ToList();
        var text = await Task.Run(() => ListClipboardText.Format(
            headers,
            rows.Select(r => (IReadOnlyList<string>)[.. attributes.Select(r.FormatUncached)]),
            includeHeaders)).ConfigureAwait(true);
        if (!_clipboard.SetText(text))
        {
            return;
        }

        var message = string.Join(' ', new[] { Localizer.Format(L.Copy.CopiedRows, rows.Count), leftOut, loading }.OfType<string>());
        _notifications.Show(leftOut is null && loading is null ? NotificationSeverity.Info : NotificationSeverity.Warning, message);
    }

    /// <summary>
    /// An object is selected - without copying the selection (the menu items of every copy format ask on each selection
    /// change, and a list may have tens of thousands of rows selected). The view's selection may hold "Loading…" rows of a
    /// virtual list (End, PageDown, Shift+End onto rows not read yet): they have no object, so a selection of only such
    /// rows copies nothing. The scan stops at the first real row - at once in a loaded list, which has no placeholders.
    /// </summary>
    private bool HasCopySelection()
    {
        if (SelectedDocument is not { } document)
        {
            return false;
        }

        if (document.SelectedItems is not { Count: > 0 } items)
        {
            return document.SelectedItem is { IsPlaceholder: false };
        }

        if (document.SelectedItem is { IsPlaceholder: false })
        {
            return true;
        }

        foreach (var item in items)
        {
            if (item is ObjectRowViewModel { IsPlaceholder: false })
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>"Rows still loading were not copied: N." when <see cref="LoadingRowCount"/> is not zero, else null.</summary>
    private string? LoadingRowsNote() =>
        LoadingRowCount() is var loading and > 0 ? Localizer.Format(L.Copy.SkippedLoading, loading) : null;

    /// <summary>
    /// The selected "Loading…" rows of a virtual list: their objects are not read yet, so they are not part of
    /// <see cref="ObjectListViewModel.Selection"/> and a command on the selection has to say that it left them out.
    /// </summary>
    private int LoadingRowCount()
    {
        if (SelectedDocument is not { IsVirtual: true, SelectedItems: { Count: > 0 } items })
        {
            return 0;
        }

        var loading = 0;
        foreach (var item in items)
        {
            if (item is ObjectRowViewModel { IsPlaceholder: true })
            {
                loading++;
            }
        }

        return loading;
    }

    /// <summary>The selection in the list's order (the view's selection is in click order).</summary>
    private List<ObjectRowViewModel> OrderedSelection()
    {
        var selection = CurrentSelection;
        if (selection.Count < 2 || SelectedDocument is not { } document)
        {
            return [.. selection];
        }

        if (document.VirtualRows is { } virtualRows)
        {
            // A virtual list (VLV) holds no Items: its rows know their position in the server's sort order - also a row
            // whose page left the cache meanwhile (a lookup - walking the whole list would read every page of the container).
            return [.. selection.OrderBy(r => virtualRows.PositionOf(r) is var index and >= 0 ? index : int.MaxValue)];
        }

        var positions = new Dictionary<ObjectRowViewModel, int>(document.Items.Count);
        for (var i = 0; i < document.Items.Count; i++)
        {
            positions[document.Items[i]] = i;
        }

        return [.. selection.OrderBy(r => positions.TryGetValue(r, out var position) ? position : int.MaxValue)];
    }
}
