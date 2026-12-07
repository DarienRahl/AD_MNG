using AdMng.Core.ActiveDirectory;
using AdMng.Core.Cards;
using AdMng.Core.Directory;
using AdMng.Core.Model;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Icons;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.Settings;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.BatchEditing.Cards;

/// <summary>One state pill of a result card (design note docs/dev/phase3-card-lookup.md L8): the picture and the word.</summary>
/// <param name="Kind">The picture of the pill.</param>
/// <param name="Text">The word (<em>Enabled</em>, <em>Locked out</em>, <em>Account expires 12.12.2026</em>…).</param>
public sealed record CardOwnerPill(StatusPillKind Kind, string Text)
{
    /// <summary>The kind only.</summary>
    public override string ToString() => $"CardOwnerPill {{ Kind = {Kind} }}";
}

/// <summary>What became of one looked-up line (the history of L11).</summary>
public enum CardOwnerOutcome
{
    /// <summary>One owner: the history shows the name.</summary>
    OneOwner,

    /// <summary>Several owners: <em>Owners: 2</em>.</summary>
    SeveralOwners,

    /// <summary>No owner.</summary>
    NoOwner,

    /// <summary>The line is no card number.</summary>
    NotANumber,

    /// <summary>The lookup failed.</summary>
    Failed,
}

/// <summary>
/// One line of <em>Recent lookups (this window only)</em> (L11): the time, the number as read (prefix and suffix removed),
/// <em>Typed by hand</em> when typed, and the outcome. Memory only: dropped with the window, never saved, logged or exported
/// (rule 1); <see cref="ToString"/> names the outcome kind only.
/// </summary>
public sealed partial class CardOwnerHistoryEntryViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;
    private readonly DateTimeOffset _at;
    private readonly TimeZoneInfo _timeZone;
    private string? _name;
    private int _owners;

    internal CardOwnerHistoryEntryViewModel(
        ILocalizer localizer, DateTimeOffset at, TimeZoneInfo timeZone, string number, string rawLine, bool typed)
    {
        _localizer = localizer;
        _at = at;
        _timeZone = timeZone;
        Number = number;
        RawLine = rawLine;
        IsTyped = typed;
    }

    /// <summary>The time of the line end, in the operator's time zone and the window's language.</summary>
    public string TimeText => TimeZoneInfo.ConvertTime(_at, _timeZone).ToString("T", _localizer.Culture);

    /// <summary>The number as read: the line without the reader's prefix and suffix (a card value: shown, never logged).</summary>
    public string Number { get; }

    /// <summary>The line was typed by hand (by its timing, or <em>Find</em> with the box's text).</summary>
    public bool IsTyped { get; }

    /// <summary><em>Typed by hand</em>, or null.</summary>
    public string? TypedText => IsTyped ? _localizer[CardWalkText.MarkerKey(CardMarkerKind.TypedByHand)] : null;

    public CardOwnerOutcome Outcome { get; private set; }

    /// <summary>The name of the owner, <em>Owners: 2</em>, <em>No owner</em>, <em>Not a card number</em> or <em>Failed</em>.</summary>
    public string OutcomeText => Outcome switch
    {
        CardOwnerOutcome.OneOwner => _name ?? string.Empty,
        CardOwnerOutcome.SeveralOwners => _localizer.Format(L.CardOwner.HistoryOwners, _owners),
        CardOwnerOutcome.NoOwner => _localizer[L.CardOwner.NoOwner],
        CardOwnerOutcome.NotANumber => _localizer[L.CardOwner.HistoryNotANumber],
        _ => _localizer[L.CardOwner.HistoryFailed],
    };

    /// <summary>The line as it came (with the prefix and suffix): <em>Look up again</em> reads it with the settings of that moment.</summary>
    internal string RawLine { get; }

    /// <summary>Sets the outcome (the thorough read of the same line changes it).</summary>
    internal void SetOutcome(CardOwnerOutcome outcome, string? name = null, int owners = 0)
    {
        Outcome = outcome;
        _name = name;
        _owners = owners;
        OnPropertyChanged(nameof(Outcome));
        OnPropertyChanged(nameof(OutcomeText));
    }

    /// <summary>The texts again in a new UI language.</summary>
    internal void Relocalize() => OnPropertyChanged(string.Empty);

    /// <summary>The outcome kind only: the number and the name are directory data (rule 1).</summary>
    public override string ToString() => $"CardOwnerHistoryEntry {{ Outcome = {Outcome}, Typed = {IsTyped} }}";
}

/// <summary>
/// One owner of a looked-up card (L8): the person as read with the lookup, the photo read after it, the account state as
/// pills, the card line and how the card was stored (T7). The texts that depend on the card settings – whether <em>Assign a
/// new card…</em> and <em>Use this format</em> apply – are worked out from the settings of the moment (another window may
/// change them while this one is open). Memory only (rule 1); <see cref="ToString"/> names the kind and the match count.
/// </summary>
public sealed partial class CardOwnerResultViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;
    private readonly Func<CardAssignmentSettings> _settings;
    private readonly AccountStatus? _status;
    private readonly IReadOnlyList<StoredReading> _readings;
    private readonly bool _onlyOtherReading;

    internal CardOwnerResultViewModel(
        ILocalizer localizer,
        Func<CardAssignmentSettings> settings,
        CardOwnerHit hit,
        CardOwnerLookupContext context)
    {
        _localizer = localizer;
        _settings = settings;
        Hit = hit;
        Context = context;
        var entry = hit.Entry;
        IsContact = entry.Kind == ObjectKind.Contact;
        _status = IsContact ? null : AccountStatus.Evaluate(entry, context.Now, context.TimeZone);
        var numbered = hit.Matches.Where(m => m.Number is not null).ToList();
        _onlyOtherReading = !context.Typed && numbered.Count > 0 && numbered.TrueForAll(m => m.Number!.Encoding != context.InputEncoding);
        _readings = ReadingsOf(hit, context);
        EmployeeId = context.Attributes.Contains(Attr.EmployeeId, StringComparer.OrdinalIgnoreCase) ? null : entry.GetString(Attr.EmployeeId);
        Path = entry.Dn.Parent is { IsRoot: false } parent ? AddressResolver.ToDisplayPath(parent.ToString()) : string.Empty;
    }

    /// <summary>The hit as the search returned it.</summary>
    internal CardOwnerHit Hit { get; }

    /// <summary>What the lookup that found it read with.</summary>
    internal CardOwnerLookupContext Context { get; }

    public string DistinguishedName => Hit.DistinguishedName;

    /// <summary>displayName, else cn, else the RDN value.</summary>
    public string Name => Hit.Name;

    public ObjectKind Kind => Hit.Entry.Kind;

    /// <summary>A contact: no account, no card of the walk.</summary>
    public bool IsContact { get; }

    public string? Login => Hit.Entry.GetString(Attr.SamAccountName);

    public string? Upn => Hit.Entry.GetString(Attr.UserPrincipalName);

    public string? Department => Hit.Entry.GetString(Attr.Department);

    public string? Title => Hit.Entry.GetString(Attr.Title);

    public string? Company => Hit.Entry.GetString(Attr.Company);

    public string? Office => Hit.Entry.GetString(Attr.Office);

    /// <summary>employeeID, unless it is a searched attribute (the card line shows it then).</summary>
    public string? EmployeeId { get; }

    /// <summary>The canonical path of the container ("contoso.test/Firma/Pracownicy/IT").</summary>
    public string Path { get; }

    /// <summary>
    /// The picture of the result card without a photo (L8): the kind of the object with its state, as the tree draws it – a
    /// disabled or locked-out account has its own picture.
    /// </summary>
    public ObjectIcon Icon => IsContact
        ? ObjectIcon.Contact
        : ObjectIcons.For(Kind, _status is { HasAccountControl: true, IsDisabled: true }, _status is { HasAccountControl: true, IsLocked: true });

    /// <summary>Login · UPN (the parts the person has; empty for a contact without them).</summary>
    public string IdentityLine => JoinLine(Login, Upn);

    /// <summary>Department · title · company · office (the parts the person has).</summary>
    public string WorkLine => JoinLine(Department, Title, Company, Office);

    /// <summary>thumbnailPhoto, read after the search with <em>Show photos</em> (L8); null without one.</summary>
    [ObservableProperty]
    public partial byte[]? Photo { get; internal set; }

    /// <summary>
    /// The match the card line, <em>Stored as</em> and <em>Copy the card value</em> name: the one <see cref="StoredAsText"/> came
    /// from, else the first (null for an entry the DC returned without one).
    /// </summary>
    public CardOwnerMatch? Match => Shown()?.Match ?? (Hit.Matches.Count > 0 ? Hit.Matches[0] : null);

    /// <summary>"uLLegPracCSN = 3283263748 (decimal, reversed)".</summary>
    public string CardLine => Match is { } match
        ? _localizer.Format(L.CardOwner.CardLine, match.Attribute, match.StoredValue, CardWalkText.ReadingName(_localizer, match.Reading))
        : string.Empty;

    /// <summary>The account state (Enabled / Disabled, Locked out, Expired, Account expires …; a contact; State unknown).</summary>
    public IReadOnlyList<CardOwnerPill> Pills
    {
        get
        {
            if (IsContact)
            {
                return [new CardOwnerPill(StatusPillKind.Info, _localizer[L.CardOwner.PillContact])];
            }

            if (_status is not { HasAccountControl: true } status)
            {
                return [new CardOwnerPill(StatusPillKind.Unknown, _localizer[L.CardOwner.PillUnknown])];
            }

            var pills = new List<CardOwnerPill>
            {
                status.IsDisabled
                    ? new CardOwnerPill(StatusPillKind.Error, _localizer[DisplayNames.ChipKey(QuickFilterKind.Disabled)])
                    : new CardOwnerPill(StatusPillKind.Ok, _localizer[DisplayNames.ChipKey(QuickFilterKind.Enabled)]),
            };
            if (status.IsLocked)
            {
                pills.Add(new CardOwnerPill(StatusPillKind.Error, _localizer[DisplayNames.ChipKey(QuickFilterKind.Locked)]));
            }

            if (status.IsAccountExpired)
            {
                pills.Add(new CardOwnerPill(StatusPillKind.Error, _localizer[DisplayNames.ChipKey(QuickFilterKind.Expired)]));
            }
            else if (status is { AccountDaysLeft: >= 0, AccountLastDay: { } lastDay } && status.AccountDaysLeft <= Context.ExpiringDays)
            {
                pills.Add(new CardOwnerPill(StatusPillKind.Attention, _localizer.Format(L.CardOwner.PillExpires, lastDay.ToString("d", _localizer.Culture))));
            }

            return pills;
        }
    }

    /// <summary>A user account that may be used now: not disabled, locked out or expired (a contact has none).</summary>
    public bool HasUsableAccount => _status is { HasAccountControl: true, IsDisabled: false, IsLocked: false, IsAccountExpired: false };

    /// <summary>The hit came only from the other reading of a scanned line (L8): the reader settings may be wrong.</summary>
    public bool MatchesOnlyThroughOtherReading => _onlyOtherReading;

    /// <summary>
    /// The hit came from the number of the reader's input encoding or from a typed line (L8): a reading of the line confirms it
    /// (not only the DC's matching rule, <see cref="CardOwnerSearch.ExactReading"/>), and not only through the other reading
    /// of a scan. Only such a hit of a usable account plays <em>Accepted</em>.
    /// </summary>
    public bool IsCertain => Hit.IsConfirmed && !_onlyOtherReading;

    /// <summary><em>Matches only if the number is read as decimal – check the reader settings</em>, or null.</summary>
    public string? OtherReadingNote => _onlyOtherReading
        ? _localizer.Format(L.CardOwner.OtherReading, CardOwnerLookupViewModel.EncodingWord(_localizer, Other(Context.InputEncoding)))
        : null;

    /// <summary>
    /// <em>Stored as Decimal, Reversed, without leading zeros</em> (T7): the card settings' own output when it writes the stored
    /// value, else the first output that does; null when none does.
    /// </summary>
    public string? StoredAsText => Shown() is { } shown
        ? _localizer.Format(L.CardOwner.StoredAs, CardCheckScanViewModel.OutputName(_localizer, shown.Format.Output))
        : null;

    /// <summary><em>Found in a format the quick search does not try – stored as …</em>: a hit of the thorough read (L7).</summary>
    public string? ThoroughNote => Context.Thorough && Match is { } match ? _localizer.Format(L.CardOwner.FoundByThoroughRead, match.StoredValue) : null;

    /// <summary>
    /// Why <em>Assign a new card…</em> is off (L9), with the card settings of this moment: a contact, or a card found in an
    /// attribute the walk does not write (the old card would stay there); null when it applies.
    /// </summary>
    public string? ReissueDisabledReason
    {
        get
        {
            if (!CardAssignmentRequest.IsCardKind(Kind))
            {
                return _localizer[L.CardOwner.ContactNoCard];
            }

            var written = _settings().Attribute;
            return Hit.Matches.FirstOrDefault(m => !string.Equals(m.Attribute, written, StringComparison.OrdinalIgnoreCase)) is { } other
                ? _localizer.Format(L.CardOwner.ReissueDisabled, other.Attribute, written)
                : null;
        }
    }

    /// <summary>
    /// <em>Use this format for assigning cards</em> applies (T7): the card was stored in the walk's attribute, the line was typed
    /// or its number came from the reader's encoding, and none of the outputs that write such a stored value is the card
    /// settings' own (the settings already write it – another output of the same value, such as <em>without leading zeros</em>
    /// for <em>full width</em>, would only write other cards differently). <em>As sent</em> writes what the reader sent: it
    /// already writes a stored value that is the scanned text as it stands.
    /// </summary>
    public bool CanUseFormat
    {
        get
        {
            var settings = _settings();
            var own = settings.Format.ToOutputFormat();
            var offered = Offered(settings);
            return offered.Count > 0
                && !offered.Any(r => r.Formats.Any(f => SameOutput(f.Output, own)) || WrittenAsSent(r.Match));
        }
    }

    /// <summary>The format <em>Use this format</em> saves, and the match it came from: the first output of the first offered reading.</summary>
    internal (CardOwnerMatch Match, CardFormatMatch Format)? StoredFormat =>
        Offered(_settings()) is [var first, ..] ? (first.Match, first.Formats[0]) : null;

    /// <summary>The texts and the setting-dependent parts again (a new UI language, other card settings).</summary>
    internal void Refresh() => OnPropertyChanged(string.Empty);

    /// <summary>The kind and the match count only: names, DNs and values are directory data (rule 1).</summary>
    public override string ToString() => $"CardOwnerResult {{ Kind = {Kind}, Matches = {Hit.Matches.Count} }}";

    /// <summary>The settings write <em>As sent</em>, and a scan's text is the stored value as it stands.</summary>
    private bool WrittenAsSent(CardOwnerMatch match) =>
        _settings().Format.OutputEncoding == CardOutputEncoding.AsSent
        && !Context.Typed
        && string.Equals(match.StoredValue, Context.SentText, StringComparison.Ordinal);

    /// <summary>The parts that have a value, joined with a middle dot (a line of the result card).</summary>
    private static string JoinLine(params string?[] parts) => string.Join(" · ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));

    private static CardInputEncoding Other(CardInputEncoding encoding) =>
        encoding == CardInputEncoding.Hex ? CardInputEncoding.Decimal : CardInputEncoding.Hex;

    /// <summary>
    /// Every match whose number some output format writes exactly as stored, with all those outputs (T7), in the order the walk
    /// would read the line: the numbers of the encoding of a typed number (<see cref="CardOwnerLookupContext.TypedEncoding"/>) or
    /// of the reader's encoding first. The attribute's kind decides which outputs count.
    /// </summary>
    private static IReadOnlyList<StoredReading> ReadingsOf(CardOwnerHit hit, CardOwnerLookupContext context)
    {
        var preferred = context.Typed ? context.TypedEncoding : context.InputEncoding;
        var readings = new List<StoredReading>();
        foreach (var match in hit.Matches.Where(m => m.Number is not null).OrderBy(m => m.Number!.Encoding == preferred ? 0 : 1))
        {
            var kind = context.Schema.FindAttribute(match.Attribute) is { } definition ? CardAttributeKinds.Of(definition) : CardAttributeKind.Text;
            var formats = CardFormatMatcher.Reproducing(match.Number!.Uid, [match.StoredValue], kind, CardFormatMatcher.WidthsOf([match.StoredValue]));
            if (formats.Count > 0)
            {
                readings.Add(new StoredReading(match, formats));
            }
        }

        return readings;
    }

    /// <summary>
    /// The readings <em>Use this format</em> may learn from (T7), with the card settings of this moment: in the walk's attribute,
    /// and typed or of the reader's encoding.
    /// </summary>
    private List<StoredReading> Offered(CardAssignmentSettings settings) =>
        [.. _readings.Where(r =>
            string.Equals(r.Match.Attribute, settings.Attribute, StringComparison.OrdinalIgnoreCase)
            && (Context.Typed || r.Match.Number!.Encoding == Context.InputEncoding))];

    /// <summary>
    /// What <em>Stored as</em> names: among the offered readings (else all of them), the card settings' own output where it
    /// writes the stored value, else the first output of the first reading.
    /// </summary>
    private (CardOwnerMatch Match, CardFormatMatch Format)? Shown()
    {
        var settings = _settings();
        var own = settings.Format.ToOutputFormat();
        var offered = Offered(settings);
        IReadOnlyList<StoredReading> readings = offered.Count > 0 ? offered : _readings;
        foreach (var reading in readings)
        {
            if (reading.Formats.FirstOrDefault(f => SameOutput(f.Output, own)) is { } format)
            {
                return (reading.Match, format);
            }
        }

        return readings is [var first, ..] ? (first.Match, first.Formats[0]) : null;
    }

    /// <summary>The same output (the width counts only with the fixed padding, as the settings compare it).</summary>
    private static bool SameOutput(CardOutputFormat a, CardOutputFormat b) =>
        a.Encoding == b.Encoding && a.ByteOrder == b.ByteOrder
        && (a.Encoding is not (CardOutputEncoding.HexUpper or CardOutputEncoding.HexLower) || a.Separator == b.Separator)
        && (a.Encoding != CardOutputEncoding.Decimal || (a.Padding == b.Padding && (a.Padding != CardDecimalPadding.Fixed || a.FixedWidth == b.FixedWidth)));

    /// <summary>A match and every output that writes its number exactly as stored, in <see cref="CardFormatMatcher.Reproducing"/>'s order.</summary>
    private sealed record StoredReading(CardOwnerMatch Match, IReadOnlyList<CardFormatMatch> Formats)
    {
        /// <summary>Counts only (rule 1).</summary>
        public override string ToString() => $"StoredReading {{ Formats = {Formats.Count} }}";
    }
}

/// <summary>
/// What one lookup read with (L4, L5, L13): the session it ran on, the attributes it searched, the reader's input of that moment
/// (<em>Use this format</em> confirms the settings only while they still have it, T7), whether the line was typed, and the
/// time the account states are judged at. Memory only.
/// </summary>
internal sealed record CardOwnerLookupContext(
    IDirectorySession Session,
    ReadOnlyDirectoryReader Reader,
    IReadOnlyList<string> Attributes,
    CardInputFormat Input,
    bool Typed,
    DateTimeOffset Now,
    TimeZoneInfo TimeZone)
{
    /// <summary>The reader's input encoding of the lookup.</summary>
    public CardInputEncoding InputEncoding => Input.Encoding;

    /// <summary>The encoding the walk reads a typed number with (<see cref="CardAssignmentSettings.TypedEncoding"/>): a typed line's first reading.</summary>
    public CardInputEncoding TypedEncoding { get; init; } = CardInputEncoding.Decimal;

    /// <summary><em>End lines after a pause</em> of the lookup: part of the reader input a scan confirms.</summary>
    public bool EndLinesAfterPause { get; init; }

    /// <summary>Found by the thorough read (L7).</summary>
    public bool Thorough { get; init; }

    /// <summary>Days ahead of the <em>Account expires</em> pill: <see cref="AppSettings.ExpiringDays"/> of the lookup (N5).</summary>
    public int ExpiringDays { get; init; } = QuickFilterDays.Default.Expiring;

    /// <summary>The line without the reader's prefix and suffix – what <em>As sent</em> would write (a card value: never logged).</summary>
    public string SentText { get; init; } = string.Empty;

    public Core.Schema.ISchemaCatalog Schema => Reader.Schema;

    /// <summary>Counts only.</summary>
    public override string ToString() =>
        $"CardOwnerLookupContext {{ Attributes = {Attributes.Count}, Typed = {Typed}, Thorough = {Thorough} }}";
}

/// <summary>Formats the bytes of a card for <em>What was searched</em>: <c>04 A1 B2 C3</c>.</summary>
internal static class CardBytesText
{
    public static string Of(CardUid uid)
    {
        ArgumentNullException.ThrowIfNull(uid);
        var hex = uid.ToHex();
        return string.Join(' ', Enumerable.Range(0, hex.Length / 2).Select(i => hex.Substring(i * 2, 2)));
    }
}
