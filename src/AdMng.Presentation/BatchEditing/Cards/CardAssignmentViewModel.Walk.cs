using AdMng.Core.Cards;
using AdMng.Core.Schema;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.BatchEditing.Cards;

/// <summary>The scans of the walk (design note docs/dev/phase3-card-assignment.md D3, D4, D5, D6, D7, D11).</summary>
public sealed partial class CardAssignmentViewModel
{
    /// <summary>What happened to a line.</summary>
    private enum LineResult
    {
        Rejected,
        Ignored,
        Held,
        Assigned,
    }

    /// <summary>
    /// One finished line of the scan box (the line end removed): it goes through the window's keyboard source, which tells a
    /// scan from a typed line by <paramref name="timing"/> (D4), and comes back to the walk as a read (D17).
    /// </summary>
    public void SubmitLine(string text, KeyTiming timing)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(timing);
        if (!_disposed)
        {
            _source.Submit(text, timing);
        }
    }

    /// <summary>
    /// A line of <em>Type a number…</em> (D4): read with the entry's own format and marked <em>Typed by hand</em>. A line at
    /// scan speed came from the reader and is rejected.
    /// </summary>
    public void SubmitTypedLine(string text, KeyTiming timing)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(timing);
        if (_disposed || !IsTypedEntryOpen || text.Length == 0)
        {
            return;
        }

        if (_source.Classifier.Classify(text, timing) == KeyLineKind.Scan)
        {
            TypedText = string.Empty;
            Reject(ErrorNote(L.Cards.TypedFromReader));
            return;
        }

        if (TypedEncoding != CardSettings.TypedEncoding || TypedByteOrder != CardSettings.TypedByteOrder)
        {
            var encoding = TypedEncoding;
            var order = TypedByteOrder;
            _ = SaveSettingsAsync(settings =>
            {
                settings.TypedEncoding = encoding;
                settings.TypedByteOrder = order;
            });
        }

        var input = new CardInputFormat { Encoding = TypedEncoding, ByteOrder = TypedByteOrder, AcceptOtherLengths = CardSettings.Format.AcceptOtherLengths };
        if (ProcessLine(text, CardReadOrigin.KeyboardTyped, input, typedEntry: true) != LineResult.Rejected)
        {
            IsTypedEntryOpen = false;
            TypedText = string.Empty;
            Refresh();
        }
    }

    /// <summary>
    /// The process-wide guard stopped a scan (D4, D5): in this window outside the scanning state (<paramref name="otherWindowTitle"/>
    /// null), or in another window, with what it could restore. The note and the attention tone follow; no row changes. The
    /// title is shown, never logged (rule 1).
    /// </summary>
    public void ReportStrayScan(string? otherWindowTitle = null, CardStrayOutcome outcome = CardStrayOutcome.NotRestored)
    {
        if (_disposed)
        {
            return;
        }

        _pendingMove = null;
        if (otherWindowTitle is null)
        {
            Note = KeyNote(CardNoteKind.Attention, IsShown ? L.Cards.StrayNotReady : L.Cards.StrayOnPreview);
        }
        else
        {
            var restored = outcome switch
            {
                CardStrayOutcome.Restored => L.Cards.StrayRestored,
                CardStrayOutcome.PasswordField => L.Cards.StrayPasswordField,
                CardStrayOutcome.ListSelection => L.Cards.StrayListSelection,
                _ => L.Cards.StrayCheckWindow,
            };
            Note = Rebuildable(() => new CardWalkNote(
                CardNoteKind.Attention,
                L.Cards.StrayOtherWindow,
                $"{_localizer.Format(L.Cards.StrayOtherWindow, otherWindowTitle)}. {_localizer[restored]}"));
        }

        Play(ScanTone.Attention);
        Refresh();
    }

    /// <summary>
    /// The behaviour saw a scan-speed run of 8 or more characters and then 1 s of silence (D4): the reader sends no line end.
    /// The note offers <em>End lines after a pause</em>.
    /// </summary>
    public void ReportNoLineEnd()
    {
        if (_disposed)
        {
            return;
        }

        _pendingMove = null;
        Note = Rebuildable(() => new CardWalkNote(CardNoteKind.Attention, L.Cards.NoLineEnd, _localizer[L.Cards.NoLineEnd])
        {
            Actions = [new CardNoteAction(_localizer[L.Cards.EndLinesAfterPause], EndLinesAfterPauseCommand)],
        });
        Play(ScanTone.Attention);
        Refresh();
    }

    /// <summary>Reads the window's source (D17) and hands every read to the walk on the UI thread.</summary>
    private async Task RunSourceAsync(CancellationToken token)
    {
        try
        {
            await foreach (var read in _source.ReadAsync(token).ConfigureAwait(false))
            {
                await _services.Dispatcher.RunAsync(() => HandleReadSafely(read)).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The window closed.
        }
    }

    /// <summary>A read that fails unexpectedly says why in the note; the walk keeps reading (a dead loop would take no scan).</summary>
    private void HandleReadSafely(CardRead read)
    {
        try
        {
            HandleRead(read);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Reject(new CardWalkNote(CardNoteKind.Error, L.Cards.ScanBox, _services.Errors.Translate(ex)));
        }
    }

    private void HandleRead(CardRead read)
    {
        if (_disposed)
        {
            return;
        }

        _lastLine = new LastLine(read.RawText, read.LargestKeyGap is { } gap ? (int)Math.Round(gap.TotalMilliseconds) : null);
        if (CheckScan is { } check && !IsSessionEnded && IsShown)
        {
            // A read of another card ends the repeated-read memory (D3); the reader resending the last card does not.
            if (_lastAccepted is { } last && !string.Equals(last.RawText, read.RawText, StringComparison.Ordinal))
            {
                _lastAccepted = null;
            }

            if (check.Accept(read) is { } good)
            {
                Play(good ? ScanTone.Accepted : ScanTone.Rejected);
            }

            Refresh();
            return;
        }

        ProcessLine(read.RawText, read.Origin, CardSettings.Format.ToInputFormat(), typedEntry: false);
    }

    /// <summary>
    /// One line of the walk (D3): reported as a stray scan while the window is not ready for it (D4, D5), dropped quietly when
    /// it repeats the last card, rejected while the people are read or a question is open, rejected when it does not parse
    /// (D7), does not fit the attribute (D11), nobody is current or another person of this walk has the card (with <em>Move
    /// it here</em>); held for the Replace question when the current person has a card of this walk; else assigned to the
    /// current person, and the walk moves on.
    /// </summary>
    private LineResult ProcessLine(string raw, CardReadOrigin origin, CardInputFormat input, bool typedEntry)
    {
        if (_disposed)
        {
            return LineResult.Rejected;
        }

        if (IsSessionEnded)
        {
            Reject(KeyNote(CardNoteKind.Attention, L.Cards.SessionEndedNote));
            return LineResult.Rejected;
        }

        // A line the window was not ready for (the settings pane or the typed entry open, another step shown) is reported
        // before anything else looks at it – a resent card or a pending question included – and changes nothing of the walk.
        if (!typedEntry && (IsSettingsOpen || IsTypedEntryOpen || !IsShown))
        {
            ReportStrayScan();
            return LineResult.Rejected;
        }

        // A typed number keeps its bytes and the entry's own format, also under As sent: rendering it again never reads its
        // text with the reader's input (D4, D8).
        var outcome = Render(raw, null, input, CardSettings.Format.ToOutputFormat(), AttributeDefinition, Attribute, offers: !typedEntry, keepBytes: typedEntry);
        var scan = outcome.Value is { } value
            ? new CardScan(raw, outcome.Uid, value, origin)
            {
                // Digits only is a question about the reader (D6), never about a number typed with the entry's format.
                DigitsOnly = !typedEntry && outcome.Parsed?.DigitsOnly == true && input.Encoding == CardInputEncoding.Hex,
                UnusualLength = outcome.Parsed?.UnusualLength == true,
                EntryInput = typedEntry ? input : null,
            }
            : null;

        // A repeated read is dropped quietly wherever the walk would take the line, also while the people are read or a
        // question is pending; any other line clears the memory, a rejected one included (D3).
        if (IsRepeat(raw, scan))
        {
            Note = KeyNote(CardNoteKind.Info, L.Cards.RepeatedRead);
            Refresh();
            return LineResult.Ignored;
        }

        _lastAccepted = null;
        _pendingMove = null;
        if (!ArePeopleRead || IsReadingPeople)
        {
            Reject(ErrorNote(L.Cards.RejectReading));
            return LineResult.Rejected;
        }

        if (Question is not null)
        {
            Reject(ErrorNote(L.Cards.RejectQuestionPending));
            return LineResult.Rejected;
        }

        var findings = !typedEntry && outcome.Parsed is { } parsed ? RecordLine(parsed, input.Encoding) : [];
        if (scan is null)
        {
            Reject(WithFindings(raw, outcome.Rejection!, findings));
            return LineResult.Rejected;
        }

        if (CurrentRow is not { } row)
        {
            Reject(ErrorNote(L.Cards.RejectNobodyWaiting));
            return LineResult.Rejected;
        }

        if (Rows.FirstOrDefault(r => !ReferenceEquals(r, row) && r.Scan is { } other && SameCard(other.Value, scan.Value)) is { } holder)
        {
            _pendingMove = new PendingMove(holder, row, scan);
            var holderName = holder.Name;
            Reject(Rebuildable(() => new CardWalkNote(CardNoteKind.Error, L.Cards.AlreadyScannedFor, _localizer.Format(L.Cards.AlreadyScannedFor, holderName))
            {
                Actions = [new CardNoteAction(_localizer[L.Cards.MoveItHere], MoveItHereCommand)],
            }));
            return LineResult.Rejected;
        }

        if (row.Scan is { } earlier)
        {
            _pendingReplace = new PendingReplace(row, scan);
            var (name, earlierValue, heldValue) = (row.Name, earlier.Value, scan.Value);
            Question = Rebuildable(() => new CardWalkNote(
                CardNoteKind.Attention,
                L.Cards.ReplaceQuestion,
                _localizer.Format(L.Cards.ReplaceQuestion, name, earlierValue, heldValue))
            {
                Actions =
                [
                    new CardNoteAction(_localizer[L.Cards.Replace], ReplaceCommand),
                    new CardNoteAction(_localizer[L.Cards.Keep], KeepCommand),
                ],
            });
            Note = null;
            Play(ScanTone.Attention);
            Refresh();
            return LineResult.Held;
        }

        Assign(row, scan, replaced: false, from: null);
        AfterAssign(row, scan, findings);
        return LineResult.Assigned;
    }

    /// <summary>
    /// A repeated read (D3): the same card as the last one assigned, read before any other card – or the card held by the
    /// Replace question, or the card the current person already has from this walk.
    /// </summary>
    private bool IsRepeat(string raw, CardScan? scan)
    {
        bool Same(CardScan other) => scan is not null ? SameCard(other.Value, scan.Value) : string.Equals(other.RawText, raw, StringComparison.Ordinal);
        return (_lastAccepted is { } last && Same(last))
            || (_pendingReplace is { } pending && Same(pending.Scan))
            || (scan is not null && CurrentRow?.Scan is { } own && SameCard(own.Value, scan.Value));
    }

    /// <summary>Assigns a card (a good scan, <em>Replace</em> or <em>Move it here</em>) with a step of Undo last scan, and moves on.</summary>
    private void Assign(CardPersonRowViewModel row, CardScan scan, bool replaced, CardPersonRowViewModel? from)
    {
        CardPersonRowViewModel[] touched = from is null ? [row] : [from, row];
        _undo.Add(new CardUndoEntry([.. touched.Select(r => (r, r.Capture()))], row));
        from?.RemoveCard();
        var check = CheckOf(row, scan.Value);
        row.Assign(scan, check, replaced, from?.Name);
        if (check.Kind == CardCheckKind.Pending)
        {
            _lateCandidates.Add(row);
        }

        _lastAccepted = scan;
        Highlight(row);
        SetCurrent(NextAwaiting(row));
    }

    /// <summary>The note and the tone after an assignment: In use, the digits-only question, the checks across scans (D6, D12).</summary>
    private void AfterAssign(CardPersonRowViewModel row, CardScan scan, IReadOnlyList<CardLineFinding> findings)
    {
        Note = null;
        var tone = ScanTone.Accepted;
        if (row.State == CardRowState.InUse && row.Check.Holder is { } holder)
        {
            Note = Rebuildable(() => new CardWalkNote(CardNoteKind.Error, L.Cards.InUseNote, InUseText(holder)));
            tone = ScanTone.Attention;
        }
        else if (findings.Where(f => f.Issue != CardLineIssue.DigitsOnlyQuestion).ToList() is { Count: > 0 } notes)
        {
            Note = Rebuildable(() => new CardWalkNote(CardNoteKind.Attention, CardWalkText.LineIssueKey(notes[0].Issue), string.Join(" · ", notes.Select(FindingText))));
        }
        else if (scan.DigitsOnly)
        {
            Note = KeyNote(CardNoteKind.Attention, DisplayNames.IssueKey(CardIssueCodes.DigitsOnly));
        }

        if (findings.Any(f => f.Issue == CardLineIssue.DigitsOnlyQuestion))
        {
            _digitsQuestion = true;
            var key = CardWalkText.LineIssueKey(CardLineIssue.DigitsOnlyQuestion);
            Question = Rebuildable(() => new CardWalkNote(CardNoteKind.Attention, key, _localizer[key])
            {
                Actions =
                [
                    new CardNoteAction(_localizer[L.Cards.SendsDecimal], SendsDecimalCommand),
                    new CardNoteAction(_localizer[L.Cards.SendsHex], SendsHexCommand),
                ],
            });
            tone = ScanTone.Attention;
        }

        Play(tone);
        Refresh();
    }

    /// <summary>Records a parsed line and returns what the checks across scans find about it (D6).</summary>
    private IReadOnlyList<CardLineFinding> RecordLine(CardParseResult parsed, CardInputEncoding encoding)
    {
        _lines.Add(parsed);
        return CardLineChecks.Check(_lines, encoding, _hexConfirmed);
    }

    private string FindingText(CardLineFinding finding)
    {
        var key = CardWalkText.LineIssueKey(finding.Issue);
        return finding.Issue switch
        {
            CardLineIssue.RepeatedPrefix or CardLineIssue.RepeatedSuffix => _localizer.Format(key, finding.Affix),
            CardLineIssue.MixedLengths => _localizer.Format(key, MixedLengths().First, MixedLengths().Second),
            _ => _localizer[key],
        };
    }

    /// <summary>The two lengths of a mixed walk: the earlier accepted length and the last one.</summary>
    private (int First, int Second) MixedLengths()
    {
        var accepted = _lines.Where(l => l.IsAccepted).ToList();
        return accepted.Count < 2 ? (0, 0) : (accepted[0].ByteCount, accepted[^1].ByteCount);
    }

    /// <summary>
    /// A rejection of <paramref name="raw"/> with the findings of the checks across scans appended, and their offers
    /// (<em>Remove prefix</em>, <em>Remove suffix</em>): a repeated foreign run is offered as the reader's whole affix it
    /// belongs to (<see cref="ReaderAffix"/>), and named so in the note; with none, the note has no button.
    /// </summary>
    private CardWalkNote WithFindings(string raw, CardWalkNote rejection, IReadOnlyList<CardLineFinding> findings)
    {
        if (findings.Count == 0)
        {
            return rejection;
        }

        // The digits-only question comes with its answers after an assignment only (AfterAssign), never as text here.
        var actions = rejection.Actions.ToList();
        var shown = new List<CardLineFinding>();
        foreach (var finding in findings.Where(f => f.Issue != CardLineIssue.DigitsOnlyQuestion))
        {
            if (ReaderAffix(raw, finding) is not { } affix)
            {
                shown.Add(finding);
                continue;
            }

            shown.Add(finding with { Affix = affix });
            actions.Add(finding.Issue == CardLineIssue.RepeatedPrefix
                ? new CardNoteAction(_localizer.Format(L.Cards.RemovePrefix, affix), RemovePrefixCommand, affix)
                : new CardNoteAction(_localizer.Format(L.Cards.RemoveSuffix, affix), RemoveSuffixCommand, affix));
        }

        return rejection with
        {
            Text = string.Join(" · ", [rejection.Text, .. shown.Select(FindingText)]),
            Actions = actions,
        };
    }

    /// <summary>
    /// The reader's prefix (or suffix) a repeated foreign run of <paramref name="finding"/> belongs to (D6): the one the check
    /// scan finds (<see cref="CardCheckScanViewModel.FindAffixes"/>) when it starts (or ends) with that run, so its removal
    /// leaves a card – <c>ID:</c> for the foreign <c>I</c> of <c>ID:04A1B2C3</c>, where <c>D</c> and <c>:</c> belong to hex
    /// input. Null for another finding and when no such affix exists (<c>ID04A1B2C3</c>): removing the bare run would make
    /// every later scan fail.
    /// </summary>
    private string? ReaderAffix(string raw, CardLineFinding finding)
    {
        if (finding.Issue is not (CardLineIssue.RepeatedPrefix or CardLineIssue.RepeatedSuffix))
        {
            return null;
        }

        var (prefix, suffix) = CardCheckScanViewModel.FindAffixes(raw, CardSettings.Format);
        return finding.Issue == CardLineIssue.RepeatedPrefix
            ? prefix.Length > 0 && prefix.StartsWith(finding.Affix, StringComparison.Ordinal) ? prefix : null
            : suffix.Length > 0 && suffix.EndsWith(finding.Affix, StringComparison.Ordinal) ? suffix : null;
    }

    /// <summary>Two values are the same card when they share a key of <see cref="CardUidKeyer"/> – the planner's rule (D13).</summary>
    private static bool SameCard(string first, string second)
    {
        var keys = CardUidKeyer.Instance.KeysOf(first).Select(k => k.Key).ToHashSet(StringComparer.Ordinal);
        return CardUidKeyer.Instance.KeysOf(second).Any(k => keys.Contains(k.Key));
    }

    private void Highlight(CardPersonRowViewModel row)
    {
        foreach (var other in Rows.Where(r => r.IsHighlighted && !ReferenceEquals(r, row)))
        {
            other.IsHighlighted = false;
        }

        row.IsHighlighted = true;
    }

    private void Reject(CardWalkNote note)
    {
        Note = note;
        Play(ScanTone.Rejected);
        Refresh();
    }

    private CardWalkNote ErrorNote(string key) => KeyNote(CardNoteKind.Error, key);

    /// <summary>A note of one text of the walk, said again in a new UI language (D15).</summary>
    private CardWalkNote KeyNote(CardNoteKind kind, string key) => Rebuildable(() => new CardWalkNote(kind, key, _localizer[key]));

    /// <summary>A note built by <paramref name="build"/>, which is kept with it to build it again in a new UI language (D15).</summary>
    private static CardWalkNote Rebuildable(Func<CardWalkNote> build) => build() with { Rebuild = build };

    /// <summary>The tone (when <em>Sounds</em> is on) and its visual twin (always, D4).</summary>
    private void Play(ScanTone tone)
    {
        FeedbackGiven?.Invoke(this, tone);
        if (CardSettings.Sounds)
        {
            _feedback.Play(tone);
        }
    }

    /// <summary>
    /// A line or a stored scan in a format (D7, D8, D11): the value, the bytes, the parse result, or why it does not fit and
    /// what the note offers. <paramref name="uid"/> is the scan's bytes when they are known (an Apply re-renders from them).
    /// <paramref name="keepBytes"/> parses the line under <em>As sent</em> too (a typed number, D4), so its bytes are kept.
    /// </summary>
    private RenderResult Render(
        string raw, CardUid? uid, CardInputFormat input, CardOutputFormat output, AttributeDefinition? definition, string attribute, bool offers,
        bool keepBytes = false)
    {
        CardParseResult? parsed = null;
        string? text = null;
        var asSent = output.Encoding == CardOutputEncoding.AsSent;
        if (asSent)
        {
            if (!CardUidParser.TryStripAffixes(raw, input, out text, out var affixError) || text.Length == 0)
            {
                var result = new CardParseResult { Error = text.Length == 0 && affixError == CardParseError.None ? CardParseError.Empty : affixError, Text = text };
                return RenderResult.Failed(new CardWalkNote(CardNoteKind.Error, CardWalkText.ParseErrorKey(result.Error), CardWalkText.Rejection(_localizer, result, input)));
            }
        }

        if (uid is null && (!asSent || keepBytes))
        {
            parsed = CardUidParser.Parse(raw, input);
            if (parsed.Uid is not { } read)
            {
                var actions = offers ? ParseOffers(parsed.Error) : [];
                return RenderResult.Failed(
                    new CardWalkNote(CardNoteKind.Error, CardWalkText.ParseErrorKey(parsed.Error), CardWalkText.Rejection(_localizer, parsed, input)) { Actions = actions },
                    parsed);
            }

            uid = read;
        }

        if (!CardUidFormatter.TryFormat(uid, text ?? string.Empty, output, out var value))
        {
            var digits = CardUidFormatter.TryFormat(uid!, output with { Padding = CardDecimalPadding.None }, out var plain) ? plain.Length : 0;
            return RenderResult.Failed(
                new CardWalkNote(CardNoteKind.Error, L.Cards.FixedWidthExceeded, _localizer.Format(L.Cards.FixedWidthExceeded, digits, output.FixedWidth)),
                parsed);
        }

        if (definition is not null && ValueRules.Validate(definition, value) is { Error: not ValueRuleError.None } rule)
        {
            return RenderResult.Failed(
                new CardWalkNote(CardNoteKind.Error, CardWalkText.ValueRuleKey(rule.Error), CardWalkText.Rejection(_localizer, rule, attribute)),
                parsed);
        }

        return new RenderResult(value, asSent && !keepBytes ? null : uid, parsed, null);
    }

    private IReadOnlyList<CardNoteAction> ParseOffers(CardParseError error) => error switch
    {
        CardParseError.LooksDecimal => [new CardNoteAction(_localizer[L.Cards.ReadAsDecimal], ReadAsDecimalCommand)],
        CardParseError.HexInDecimal => [new CardNoteAction(_localizer[L.Cards.ReadAsHex], ReadAsHexCommand)],
        _ => [],
    };

    // ---- Commands of the walk (D3) ------------------------------------------------------------------------

    /// <summary>
    /// <em>Undo last scan</em> (Ctrl+Z): the last assigned card goes and the rows it touched are restored (a replaced or moved
    /// card included), checked again and shown in the current format; that person is current again (D3). A restored card that
    /// no longer fits the current format (an <em>Apply</em> and <em>It sends decimal</em> checked the cards on the rows, not
    /// this one) is removed, and the note names it and the reason with the rejection tone – as <em>It sends decimal</em> does
    /// for the rows (D6, D8). A digits-only card that <em>It sends decimal</em> could not read again (kept without bytes) is
    /// read in the input of this moment and keeps the bytes and the markers of that reading, as a scan does, so a later input
    /// change keeps it as every other card (D8).
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanUndoLastScan))]
    private void UndoLastScan()
    {
        if (!CanUndoLastScan())
        {
            return;
        }

        var entry = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        foreach (var (row, before) in entry.Rows.Reverse())
        {
            row.Restore(before);
        }

        var format = CardSettings.Format;
        var removed = new List<(CardPersonRowViewModel Row, string Reason)>();
        foreach (var (row, _) in entry.Rows)
        {
            if (row.Scan is not { } scan)
            {
                continue;
            }

            var input = scan.EntryInput ?? format.ToInputFormat();
            var rendered = Render(scan.RawText, scan.Uid, input, format.ToOutputFormat(), AttributeDefinition, Attribute, offers: false);
            if (rendered.Value is { } value)
            {
                if (scan is { Uid: null, DigitsOnly: true })
                {
                    // Read in the input of this moment (none under As sent): the bytes and the markers of that reading.
                    row.Rescan(scan with
                    {
                        Uid = rendered.Uid,
                        Value = value,
                        DigitsOnly = rendered.Parsed?.DigitsOnly == true && input.Encoding == CardInputEncoding.Hex,
                        UnusualLength = rendered.Parsed?.UnusualLength == true,
                    });
                }
                else
                {
                    row.Rerender(value);
                }

                row.SetCheck(CheckOf(row, value));
            }
            else
            {
                row.RemoveCard();
                _lateCandidates.Remove(row);
                removed.Add((row, rendered.Rejection?.Text ?? string.Empty));
            }
        }

        _lastAccepted = null;
        _pendingMove = null;
        CloseReplaceQuestion();
        Note = null;
        if (LastRow is { } last)
        {
            Highlight(last);
        }
        else
        {
            entry.Target.IsHighlighted = false;
        }

        SetCurrent(entry.Target);
        if (removed.OrderBy(r => r.Row.Index).ToList() is [var (first, reason), ..] gone)
        {
            Reject(new CardWalkNote(
                CardNoteKind.Error,
                CardWalkText.UndoRemovedKey(gone.Count),
                CardWalkText.UndoRemoved(_localizer, gone.Count, first.Name, first.Number, reason)));
            return;
        }

        Refresh();
    }

    // Undo, Remove card and Move it here change the scanned cards: not while the settings pane is open, whose draft was
    // checked against them (D8: the walk is paused).
    private bool CanUndoLastScan() => !_disposed && !IsSessionEnded && !IsSettingsOpen && _undo.Count > 0;

    /// <summary><em>Make current</em> (Alt+C, double-click, Enter on the row): the next scan is for this person (D3).</summary>
    [RelayCommand(CanExecute = nameof(CanMakeCurrent))]
    private void MakeCurrent(CardPersonRowViewModel? row)
    {
        if (row is null || !CanMakeCurrent(row))
        {
            return;
        }

        if (row.Skipped)
        {
            row.Unskip();
        }

        CloseReplaceQuestion();
        SetCurrent(row);
        Refresh();
    }

    private bool CanMakeCurrent(CardPersonRowViewModel? row) =>
        row is { IsRead: true, IsMissing: false } && !_disposed && !IsSessionEnded && Rows.Contains(row);

    /// <summary><em>Previous person</em> (Alt+P): the row before the current one (after the end, the last row).</summary>
    [RelayCommand(CanExecute = nameof(CanWalk))]
    private void Previous()
    {
        var before = CurrentRow?.Index ?? Rows.Count;
        if (Rows.Take(before).LastOrDefault(r => r.IsRead && !r.IsMissing) is { } previous)
        {
            MakeCurrent(previous);
        }
    }

    /// <summary><em>Skip</em> (Alt+S): the current person is left out and the walk moves on.</summary>
    [RelayCommand(CanExecute = nameof(CanSkip))]
    private void Skip()
    {
        if (CurrentRow is not { } row)
        {
            return;
        }

        CloseReplaceQuestion();
        row.Skip();
        SetCurrent(NextAwaiting(row));
        Refresh();
    }

    private bool CanSkip() => CanWalk() && CurrentRow is not null;

    private bool CanWalk() => !_disposed && !IsSessionEnded && ArePeopleRead;

    /// <summary><em>Remove card</em>: the row's card of this walk is dropped (back to <em>Waiting</em>).</summary>
    [RelayCommand(CanExecute = nameof(CanRemoveCard))]
    private void RemoveCard(CardPersonRowViewModel? row)
    {
        if (row is null || !CanRemoveCard(row))
        {
            return;
        }

        if (_pendingReplace?.Row == row)
        {
            CloseReplaceQuestion();
        }

        if (_pendingMove?.From == row)
        {
            DropMoveOffer();
        }

        row.RemoveCard();
        _lateCandidates.Remove(row);
        if (CurrentRow is null)
        {
            SetCurrent(NextAwaiting(null));
        }

        Refresh();
    }

    private bool CanRemoveCard(CardPersonRowViewModel? row) => row is { HasScan: true } && !_disposed && !IsSessionEnded && !IsSettingsOpen;

    /// <summary><em>Move it here</em> (Alt+M): the card goes from the other person (back to <em>Waiting</em>) to the current one.</summary>
    [RelayCommand(CanExecute = nameof(CanMoveItHere))]
    private void MoveItHere()
    {
        if (!CanMoveItHere() || _pendingMove is not { } move)
        {
            return;
        }

        _pendingMove = null;
        if (InCurrentFormat(move.Scan) is not { } scan)
        {
            return;
        }

        Assign(move.To, scan, replaced: move.To.HasScan, from: move.From);
        AfterAssign(move.To, scan, []);
    }

    private bool CanMoveItHere() => _pendingMove is not null && !_disposed && !IsSessionEnded && !IsSettingsOpen;

    /// <summary><em>Replace</em> (Alt+R): the held card replaces the person's card of this walk, marked <em>Replaced</em>.</summary>
    [RelayCommand(CanExecute = nameof(CanAnswerReplace))]
    private void Replace()
    {
        if (_pendingReplace is not { } pending)
        {
            return;
        }

        CloseReplaceQuestion();
        if (InCurrentFormat(pending.Scan) is not { } scan)
        {
            return;
        }

        Assign(pending.Row, scan, replaced: true, from: null);
        AfterAssign(pending.Row, scan, []);
    }

    /// <summary>
    /// A card held by <em>Move it here</em> or the Replace question, rendered again in the walk's format before it is assigned
    /// (from its bytes, else its raw text; D8, D16): a held card never brings back a format the walk has left. Null, with the
    /// rejection, when it no longer fits.
    /// </summary>
    private CardScan? InCurrentFormat(CardScan scan)
    {
        var format = CardSettings.Format;
        var rendered = Render(scan.RawText, scan.Uid, scan.EntryInput ?? format.ToInputFormat(), format.ToOutputFormat(), AttributeDefinition, Attribute, offers: false);
        if (rendered.Value is { } value)
        {
            return scan with { Value = value };
        }

        Reject(rendered.Rejection!);
        return null;
    }

    /// <summary>
    /// The <em>Move it here</em> offer lives with its note (D3): any other note – a repeated read, a rejection, an error,
    /// none – drops it, so the command never moves a card the note under the scan box no longer offers.
    /// </summary>
    partial void OnNoteChanged(CardWalkNote? value)
    {
        if (value?.Key != L.Cards.AlreadyScannedFor)
        {
            _pendingMove = null;
        }
    }

    /// <summary>
    /// Drops the <em>Move it here</em> offer and its note: the offer holds a card in the format of its line for the person
    /// current then, so it ends with an Apply, a check, a format offer, another note or another current person.
    /// </summary>
    private void DropMoveOffer()
    {
        _pendingMove = null;
        if (Note?.Key == L.Cards.AlreadyScannedFor)
        {
            Note = null;
        }
    }

    /// <summary><em>Keep</em> (Alt+K): the held card is dropped, the person keeps the card of this walk.</summary>
    [RelayCommand(CanExecute = nameof(CanAnswerReplace))]
    private void Keep()
    {
        CloseReplaceQuestion();
        Note = null;
        Refresh();
    }

    private bool CanAnswerReplace() => _pendingReplace is not null && !_disposed;

    private void CloseReplaceQuestion()
    {
        if (_pendingReplace is not null)
        {
            _pendingReplace = null;
            Question = null;
        }
    }

    private void CloseQuestion()
    {
        _pendingReplace = null;
        _digitsQuestion = false;
        Question = null;
    }

    /// <summary><em>Keep the old card too</em> (D10): the card is added to the person's other values (marker <em>2 cards</em>).</summary>
    [RelayCommand(CanExecute = nameof(CanKeepOldCard))]
    private void KeepOldCard(CardPersonRowViewModel? row)
    {
        if (row is { CanKeepOldCard: true })
        {
            row.SetKeepOldCard(!row.KeepOldCard);
            Refresh();
        }
    }

    private bool CanKeepOldCard(CardPersonRowViewModel? row) => row is { CanKeepOldCard: true } && !_disposed;

    /// <summary><em>Store in the chosen format</em> (D10): the person's own card, stored in another format, is rewritten.</summary>
    [RelayCommand(CanExecute = nameof(CanStoreInChosenFormat))]
    private void StoreInChosenFormat(CardPersonRowViewModel? row)
    {
        if (row is { CanStoreInChosenFormat: true })
        {
            row.SetStoreInChosenFormat(!row.StoreInChosenFormat);
            Refresh();
        }
    }

    private bool CanStoreInChosenFormat(CardPersonRowViewModel? row) => row is { CanStoreInChosenFormat: true } && !_disposed;

    /// <summary>The last line of the reader, for the live preview of the settings pane (D8; memory only).</summary>
    private sealed record LastLine(string RawText, int? LargestGap)
    {
        public override string ToString() => $"LastLine {{ Length = {RawText.Length} }}";
    }

    /// <summary>A line in a format: the value and the bytes, or why not.</summary>
    private sealed record RenderResult(string? Value, CardUid? Uid, CardParseResult? Parsed, CardWalkNote? Rejection)
    {
        public static RenderResult Failed(CardWalkNote rejection, CardParseResult? parsed = null) => new(null, null, parsed, rejection);

        public override string ToString() => $"RenderResult {{ Accepted = {Value is not null} }}";
    }
}
