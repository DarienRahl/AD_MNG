using System.Globalization;
using System.Text;
using AdMng.Core.Cards;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Settings;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.BatchEditing.Cards;

/// <summary>Where the check scan is (design note docs/dev/phase3-card-assignment.md D6).</summary>
public enum CardCheckStage
{
    /// <summary>Waiting for the first read of any card.</summary>
    First,

    /// <summary>Waiting for the second read of the same card.</summary>
    Second,

    /// <summary>The two reads agree: the operator picks a reading, keeps the settings or compares with a stored card.</summary>
    Answer,

    /// <summary>Waiting for the card of the person picked for <em>Compare with a stored card</em>.</summary>
    Compare,
}

/// <summary>
/// One way to read a line (D6): the input format (encoding and the prefix and suffix the check found), the output format,
/// the value it gives and its name ("Hex, Decimal, Reversed, without leading zeros").
/// </summary>
/// <param name="Input">What the reader sends.</param>
/// <param name="Output">What is stored.</param>
/// <param name="Value">The value this reading gives (a card value: shown, never logged).</param>
/// <param name="Text">The name of the reading.</param>
public sealed record CardCheckReading(CardInputFormat Input, CardOutputFormat Output, string Value, string Text)
{
    /// <summary>The formats only: the value is a card value (rule 1).</summary>
    public override string ToString() => $"CardCheckReading {{ Input = {Input.Encoding}, Output = {Output.Encoding}, ByteOrder = {Output.ByteOrder} }}";
}

/// <summary>
/// The check scan of the card walk (D6): it assigns nothing. The operator scans any card twice; the first read is shown with
/// its invisible characters made visible, its bytes, its largest gap and every reading; the second must give the same text
/// (else a random ID or an unstable reader). A constant prefix or suffix is offered for removal. <em>Compare with a stored
/// card</em> lists the settings that reproduce a stored value of a person exactly. The walk confirms the chosen format and
/// the learned scan gap (<see cref="CardAssignmentViewModel"/>).
/// </summary>
/// <remarks>
/// The reads and their readings live in memory only and are dropped with the check (rule 1); the settings keep the chosen
/// formats and the gap, never a read (D16).
/// </remarks>
public sealed partial class CardCheckScanViewModel : ObservableObject
{
    /// <summary>How many characters past the foreign run of a line the prefix or suffix search tries (<c>ID:</c> past <c>I</c>).</summary>
    private const int AffixReach = 4;

    private static readonly string[] ControlNames =
    [
        "NUL", "SOH", "STX", "ETX", "EOT", "ENQ", "ACK", "BEL", "BS", "HT", "LF", "VT", "FF", "CR", "SO", "SI",
        "DLE", "DC1", "DC2", "DC3", "DC4", "NAK", "SYN", "ETB", "CAN", "EM", "SUB", "ESC", "FS", "GS", "RS", "US",
    ];

    private readonly ILocalizer _localizer;
    private readonly CardFormatSettings _current;
    private readonly List<int> _gaps = [];
    private readonly Func<IReadOnlyList<CardPersonRowViewModel>> _candidates;

    // The kind of the walk's attribute: the readings and Compare with a stored card offer only the outputs it takes (T7, T4).
    private readonly CardAttributeKind _kind;
    private string? _first;

    // The last read: a resend of it is ignored once the reads agree.
    private string? _previous;

    /// <param name="localizer">The texts of the window.</param>
    /// <param name="current">The walk's format when the check opens.</param>
    /// <param name="candidates">The people <em>Compare with a stored card</em> offers.</param>
    /// <param name="kind">
    /// The kind of the walk's attribute (docs/dev/phase3-card-lookup.md T4, T7): only the outputs it takes are offered.
    /// </param>
    internal CardCheckScanViewModel(
        ILocalizer localizer,
        CardFormatSettings current,
        Func<IReadOnlyList<CardPersonRowViewModel>> candidates,
        CardAttributeKind kind = CardAttributeKind.Text)
    {
        _localizer = localizer ?? throw new ArgumentNullException(nameof(localizer));
        _current = (current ?? throw new ArgumentNullException(nameof(current))).Clone();
        _candidates = candidates ?? throw new ArgumentNullException(nameof(candidates));
        _kind = kind;
    }

    [ObservableProperty]
    public partial CardCheckStage Stage { get; private set; }

    /// <summary>The first read with spaces, tabs and control characters made visible (· ⇥ ⏎ ‹STX›).</summary>
    [ObservableProperty]
    public partial string? RawText { get; private set; }

    /// <summary>The bytes of the first read (as hex input, else as decimal input); null when it reads as neither.</summary>
    [ObservableProperty]
    public partial int? ByteCount { get; private set; }

    /// <summary>The largest gap between two characters of the last read in milliseconds; null for a line not timed key by key.</summary>
    [ObservableProperty]
    public partial int? LargestGap { get; private set; }

    /// <summary>Every reading of the first read.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<CardCheckReading> Readings { get; private set; } = [];

    /// <summary>The two reads differ: a random ID or an unstable reader (the check starts over); null otherwise.</summary>
    [ObservableProperty]
    public partial string? Problem { get; private set; }

    /// <summary>The constant prefix the check found (removed in the readings), or empty.</summary>
    [ObservableProperty]
    public partial string Prefix { get; private set; } = string.Empty;

    /// <summary>The constant suffix the check found (removed in the readings), or empty.</summary>
    [ObservableProperty]
    public partial string Suffix { get; private set; } = string.Empty;

    /// <summary><em>Remove prefix "x"</em>, or null.</summary>
    public string? PrefixOffer => Prefix.Length > 0 && Prefix != _current.Prefix ? _localizer.Format(L.Cards.RemovePrefix, Prefix) : null;

    /// <summary><em>Remove suffix "x"</em>, or null.</summary>
    public string? SuffixOffer => Suffix.Length > 0 && Suffix != _current.Suffix ? _localizer.Format(L.Cards.RemoveSuffix, Suffix) : null;

    /// <summary>The people whose row has a value, for <em>Compare with a stored card</em> (once the people are read).</summary>
    public IReadOnlyList<CardPersonRowViewModel> CompareCandidates => _candidates();

    /// <summary>The walk's rows changed (read, read again): <see cref="CompareCandidates"/> is computed again by whoever shows it.</summary>
    internal void CandidatesChanged() => OnPropertyChanged(nameof(CompareCandidates));

    /// <summary>The person whose stored card is compared.</summary>
    [ObservableProperty]
    public partial CardPersonRowViewModel? ComparePerson { get; private set; }

    /// <summary>The settings that reproduce a stored value of <see cref="ComparePerson"/> exactly.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<CardCheckReading> CompareResults { get; private set; } = [];

    /// <summary><em>These settings reproduce a stored value of Jan Kowalski:</em> or <em>No setting reproduces…</em>; null before.</summary>
    [ObservableProperty]
    public partial string? CompareText { get; private set; }

    /// <summary>The reading the operator picked (<em>Use this format</em>), or null.</summary>
    [ObservableProperty]
    public partial CardCheckReading? Chosen { get; private set; }

    /// <summary><em>Keep my settings</em> was picked.</summary>
    [ObservableProperty]
    public partial bool KeepsSettings { get; private set; }

    /// <summary>Something to confirm: a reading, or the settings kept.</summary>
    public bool HasChoice => Chosen is not null || KeepsSettings;

    /// <summary>The check had reads (the scan gap can be learned, and a hex choice confirms hex for the digits-only question).</summary>
    public bool HasReads => _gaps.Count > 0 || _first is not null;

    /// <summary>The scan gap learned from the reads (D4: 1.5 × the largest gap, 30–100 ms); null when no read was timed.</summary>
    public int? LearnedGap => _gaps.Count == 0 ? null : KeyboardLineClassifier.LearnedGap(_gaps.Max());

    /// <summary>The ready note while the check runs.</summary>
    public string Instruction => Stage switch
    {
        CardCheckStage.Second => _localizer[L.Cards.CheckSecond],
        CardCheckStage.Compare when ComparePerson is { } person => _localizer.Format(L.Cards.Ready, person.Name),
        _ => _localizer[L.Cards.CheckFirst],
    };

    /// <summary>
    /// The format to confirm: the chosen reading with the walk's other choices (<em>Accept other lengths</em>, <em>End lines
    /// after a pause</em>), or the walk's settings; null without a choice. <paramref name="current"/> is the walk's format
    /// when the check is confirmed, not when it opened: an offer taken meanwhile is kept.
    /// </summary>
    public CardFormatSettings? ChosenFormat(CardFormatSettings current)
    {
        ArgumentNullException.ThrowIfNull(current);
        if (KeepsSettings)
        {
            return current.Clone();
        }

        if (Chosen is not { } reading)
        {
            return null;
        }

        return CardFormatSettings.From(reading.Input with { AcceptOtherLengths = current.AcceptOtherLengths }, reading.Output, current.EndLinesAfterPause);
    }

    /// <summary>The line with spaces, tabs and control characters made visible.</summary>
    public static string Visible(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var visible = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            visible.Append(c switch
            {
                ' ' => "·",
                '\t' => "⇥",
                '\r' or '\n' => "⏎",
                < ' ' => "‹" + ControlNames[c] + "›",
                '\u007f' => "‹DEL›",
                _ when char.IsControl(c) => "‹U+" + ((int)c).ToString("X4", CultureInfo.InvariantCulture) + "›",
                _ => c.ToString(),
            });
        }

        return visible.ToString();
    }

    /// <summary>
    /// The prefix and suffix of a line that are not part of a card number: the current settings' ones when the line has them;
    /// else the shortest foreign start and end (characters that are no hex digit or separator, D6) – or a start that ends
    /// with a separator a few characters further, over no whole byte (<see cref="Cuts"/>) – whose removal leaves a line the
    /// parser accepts as hex or as decimal (<c>ID:</c> of <c>ID:04A1B2C3</c>, where <c>D</c> and <c>:</c> belong to hex
    /// input); else none. A cut
    /// that leaves 4, 7 or 10 bytes wins; only when none does, <em>Accept other lengths</em> lets a cut leave another length
    /// – else <c>D:04A1B2C3</c> (5 bytes) would make the prefix <c>I</c> with the option on.
    /// </summary>
    public static (string Prefix, string Suffix) FindAffixes(string line, CardFormatSettings current)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(current);
        if ((current.Prefix.Length > 0 || current.Suffix.Length > 0)
            && CardUidParser.TryStripAffixes(line, current.ToInputFormat(), out _, out _))
        {
            return (current.Prefix, current.Suffix);
        }

        var (foreignPrefix, foreignSuffix) = CardLineChecks.ForeignAffixes(line, CardInputEncoding.Hex);
        if (foreignPrefix.Length == 0 && foreignSuffix.Length == 0)
        {
            return (string.Empty, string.Empty);
        }

        if (foreignPrefix.Length == line.Length)
        {
            return (string.Empty, string.Empty);
        }

        return CutAffixes(line, foreignPrefix.Length, foreignSuffix.Length, acceptOtherLengths: false)
            ?? (current.AcceptOtherLengths ? CutAffixes(line, foreignPrefix.Length, foreignSuffix.Length, acceptOtherLengths: true) : null)
            ?? (string.Empty, string.Empty);
    }

    /// <summary>The shortest cuts (<see cref="Cuts"/>) whose removal leaves a card of the lengths given; null when none does.</summary>
    private static (string Prefix, string Suffix)? CutAffixes(string line, int foreignPrefix, int foreignSuffix, bool acceptOtherLengths)
    {
        foreach (var p in Cuts(line, foreignPrefix, fromEnd: false))
        {
            foreach (var s in Cuts(line, foreignSuffix, fromEnd: true))
            {
                if (p + s >= line.Length || !ReadsAsCard(line[p..^s], acceptOtherLengths))
                {
                    continue;
                }

                var start = p;
                var end = line.Length - s;
                while (start < end && CardUidParser.IsHexSeparator(line[start]))
                {
                    start++;
                }

                while (end > start && CardUidParser.IsHexSeparator(line[end - 1]))
                {
                    end--;
                }

                var prefix = line[..start];
                var suffix = line[end..];
                return prefix.Length <= CardFormatSettings.MaxAffixLength && suffix.Length <= CardFormatSettings.MaxAffixLength
                    ? (prefix, suffix)
                    : (string.Empty, string.Empty);
            }
        }

        return null;
    }

    /// <summary>
    /// Where a prefix (or a suffix, <paramref name="fromEnd"/>) may end: after the foreign run of <paramref name="foreign"/>
    /// characters, or – up to <see cref="AffixReach"/> characters further, over no decimal digit and at most one hex letter –
    /// right after a separator (<c>ID:</c> of <c>ID:04A1B2C3</c>, where <c>D</c> and <c>:</c> are characters of hex input).
    /// Never over a whole byte: <c>:4E</c> of <c>x0A:1B:2C:3D:4E</c>, <c>:EF</c> of <c>x0A:1B:2C:3D:EF</c> and <c>AB:</c> of
    /// <c>xAB:1B:2C:3D:4E</c> are bytes of a 5-byte badge, not a suffix or a prefix.
    /// </summary>
    private static IEnumerable<int> Cuts(string line, int foreign, bool fromEnd)
    {
        yield return foreign;
        var hexLetters = 0;
        for (var cut = foreign + 1; cut <= Math.Min(line.Length - 1, foreign + AffixReach); cut++)
        {
            var last = fromEnd ? line[^cut] : line[cut - 1];
            if (char.IsAsciiDigit(last) || (char.IsAsciiHexDigit(last) && ++hexLetters >= 2))
            {
                yield break;
            }

            if (CardUidParser.IsHexSeparator(last))
            {
                yield return cut;
            }
        }
    }

    /// <summary>Every reading of a line (the body after the prefix and suffix): hex and decimal input, both byte orders, with and without leading zeros.</summary>
    public static IReadOnlyList<CardCheckReading> ReadingsOf(ILocalizer localizer, string body, string prefix, string suffix, bool acceptOtherLengths)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(body);
        var readings = new List<CardCheckReading>();
        foreach (var encoding in Enum.GetValues<CardInputEncoding>())
        {
            var input = new CardInputFormat { Encoding = encoding, Prefix = prefix, Suffix = suffix, AcceptOtherLengths = acceptOtherLengths };
            var parsed = CardUidParser.Parse(body, input with { Prefix = string.Empty, Suffix = string.Empty });
            if (parsed.Uid is not { } uid)
            {
                continue;
            }

            var values = new HashSet<string>(StringComparer.Ordinal);
            foreach (var output in ReadingOutputs)
            {
                if (CardUidFormatter.TryFormat(uid, output, out var value) && values.Add(value))
                {
                    readings.Add(new CardCheckReading(input, output, value, Name(localizer, input, output)));
                }
            }
        }

        return readings;
    }

    /// <summary>The outputs a reading shows: hex in both orders, decimal in both orders with and without leading zeros.</summary>
    private static readonly CardOutputFormat[] ReadingOutputs =
    [
        new() { Encoding = CardOutputEncoding.HexUpper },
        new() { Encoding = CardOutputEncoding.HexUpper, ByteOrder = CardByteOrder.Reversed },
        new() { Encoding = CardOutputEncoding.Decimal },
        new() { Encoding = CardOutputEncoding.Decimal, Padding = CardDecimalPadding.FullWidth },
        new() { Encoding = CardOutputEncoding.Decimal, ByteOrder = CardByteOrder.Reversed },
        new() { Encoding = CardOutputEncoding.Decimal, ByteOrder = CardByteOrder.Reversed, Padding = CardDecimalPadding.FullWidth },
    ];

    /// <summary>
    /// The settings that reproduce one of <paramref name="stored"/> exactly from a line: hex and decimal input, every output
    /// encoding, byte order, separator and padding (a fixed width of each stored value's length), and <em>As sent</em>. The
    /// output search is <see cref="CardFormatMatcher.Reproducing"/> (Core, shared with <em>Find card owner</em>); the input
    /// readings, <em>As sent</em> and the names stay here. Only the outputs <paramref name="kind"/> takes are tried
    /// (<see cref="CardFormatRules.Allows"/>; docs/dev/phase3-card-lookup.md T4, T7): a Numeric String is reproduced in decimal
    /// only, never as sent.
    /// </summary>
    public static IReadOnlyList<CardCheckReading> Reproducing(
        ILocalizer localizer,
        string body,
        string prefix,
        string suffix,
        bool acceptOtherLengths,
        IReadOnlyList<string> stored,
        CardAttributeKind kind = CardAttributeKind.Text)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(stored);
        var widths = CardFormatMatcher.WidthsOf(stored);
        var found = new List<CardCheckReading>();
        foreach (var encoding in Enum.GetValues<CardInputEncoding>())
        {
            var input = new CardInputFormat { Encoding = encoding, Prefix = prefix, Suffix = suffix, AcceptOtherLengths = acceptOtherLengths };
            if (CardUidParser.Parse(body, input with { Prefix = string.Empty, Suffix = string.Empty }).Uid is not { } uid)
            {
                continue;
            }

            foreach (var match in CardFormatMatcher.Reproducing(uid, stored, kind, widths))
            {
                found.Add(new CardCheckReading(input, match.Output, match.Value, Name(localizer, input, match.Output)));
            }
        }

        var asSent = new CardOutputFormat { Encoding = CardOutputEncoding.AsSent };
        if (stored.Contains(body, StringComparer.Ordinal) && CardFormatRules.Allows(kind, asSent))
        {
            var input = new CardInputFormat { Prefix = prefix, Suffix = suffix, AcceptOtherLengths = acceptOtherLengths };
            found.Add(new CardCheckReading(input, asSent, body, Name(localizer, input, asSent)));
        }

        return found;
    }

    /// <summary>"Hex, Decimal, Reversed, without leading zeros".</summary>
    private static string Name(ILocalizer localizer, CardInputFormat input, CardOutputFormat output) =>
        output.Encoding == CardOutputEncoding.AsSent
            ? OutputName(localizer, output)
            : $"{localizer[CardWalkText.InputKey(input.Encoding)]}, {OutputName(localizer, output)}";

    /// <summary>
    /// The name of an output format alone, "Decimal, Reversed, without leading zeros" – how a stored card was written
    /// (<em>Find card owner</em>: <em>Stored as …</em>, docs/dev/phase3-card-lookup.md T7).
    /// </summary>
    internal static string OutputName(ILocalizer localizer, CardOutputFormat output)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(output);
        var parts = new List<string> { localizer[CardWalkText.OutputKey(output.Encoding)] };
        if (output.Encoding != CardOutputEncoding.AsSent)
        {
            parts.Add(localizer[CardWalkText.ByteOrderKey(output.ByteOrder)]);
        }

        if (output.Encoding is CardOutputEncoding.HexUpper or CardOutputEncoding.HexLower && output.Separator != CardHexSeparator.None)
        {
            parts.Add(localizer[CardWalkText.SeparatorKey(output.Separator)]);
        }

        if (output.Encoding == CardOutputEncoding.Decimal)
        {
            parts.Add(output.Padding switch
            {
                CardDecimalPadding.None => localizer[L.Cards.CheckNoLeadingZeros],
                CardDecimalPadding.FullWidth => localizer[L.Cards.CheckLeadingZeros],
                _ => $"{localizer[CardWalkText.PaddingKey(output.Padding)]} {output.FixedWidth.ToString(localizer.Culture)}",
            });
        }

        return string.Join(", ", parts);
    }

    /// <summary>Starts <em>Compare with a stored card</em>: the next read is the card of <paramref name="person"/>.</summary>
    internal void StartCompare(CardPersonRowViewModel person)
    {
        ComparePerson = person ?? throw new ArgumentNullException(nameof(person));
        CompareResults = [];
        CompareText = null;
        Stage = CardCheckStage.Compare;
        Changed();
    }

    /// <summary><em>Use this format</em>.</summary>
    internal void Choose(CardCheckReading reading)
    {
        Chosen = reading ?? throw new ArgumentNullException(nameof(reading));
        KeepsSettings = false;
        Changed();
    }

    /// <summary><em>Keep my settings</em>.</summary>
    internal void KeepSettings()
    {
        Chosen = null;
        KeepsSettings = true;
        Changed();
    }

    /// <summary>
    /// One read of the reader (the check assigns nothing). Returns false for a read that shows a problem, null for a read the
    /// check ignores: once the two reads agree, the reader resending the card it still holds changes nothing (D3).
    /// </summary>
    internal bool? Accept(CardRead read)
    {
        ArgumentNullException.ThrowIfNull(read);
        var line = read.RawText;
        if (Stage == CardCheckStage.Answer && string.Equals(line, _previous, StringComparison.Ordinal))
        {
            return null;
        }

        _previous = line;
        LargestGap = read.LargestKeyGap is { } gap ? (int)Math.Round(gap.TotalMilliseconds) : null;
        if (LargestGap is { } measured)
        {
            _gaps.Add(measured);
        }

        bool good;
        switch (Stage)
        {
            case CardCheckStage.Second:
                good = AcceptSecond(line);
                break;
            case CardCheckStage.Compare when ComparePerson is { } person:
                Compare(person, line);
                good = true;
                break;
            default:
                AcceptFirst(line);
                good = true;
                break;
        }

        Changed();
        return good;
    }

    private void AcceptFirst(string line)
    {
        _first = line;
        Problem = null;
        Chosen = null;
        KeepsSettings = false;
        RawText = Visible(line);
        (Prefix, Suffix) = FindAffixes(line, _current);
        var body = Body(line);
        Readings = [.. ReadingsOf(_localizer, body, Prefix, Suffix, _current.AcceptOtherLengths)
            .Where(r => CardFormatRules.Allows(_kind, r.Output))];
        var hex = CardUidParser.Parse(body, new CardInputFormat { AcceptOtherLengths = true });
        var dec = CardUidParser.Parse(body, new CardInputFormat { Encoding = CardInputEncoding.Decimal, AcceptOtherLengths = true });
        ByteCount = hex.Uid?.Length ?? dec.Uid?.Length;
        Stage = CardCheckStage.Second;
    }

    private bool AcceptSecond(string line)
    {
        if (string.Equals(line, _first, StringComparison.Ordinal))
        {
            Stage = CardCheckStage.Answer;
            return true;
        }

        // Same length (or the same number of bytes): another number on every read – a random ID. Else an unstable reader.
        var first = _first ?? string.Empty;
        Problem = _localizer[first.Length == line.Length ? L.Cards.CheckRandomId : L.Cards.CheckUnstable];
        Readings = [];
        Chosen = null;
        KeepsSettings = false;
        Stage = CardCheckStage.First;
        return false;
    }

    private void Compare(CardPersonRowViewModel person, string line)
    {
        var (prefix, suffix) = FindAffixes(line, _current);
        var body = line.Length >= prefix.Length + suffix.Length ? line[prefix.Length..^suffix.Length] : line;
        CompareResults = Reproducing(_localizer, body, prefix, suffix, _current.AcceptOtherLengths, person.CurrentValues, _kind);
        CompareText = _localizer.Format(CompareResults.Count > 0 ? L.Cards.CompareFound : L.Cards.CompareNone, person.Name);
        Stage = CardCheckStage.Answer;
    }

    private string Body(string line) =>
        line.StartsWith(Prefix, StringComparison.Ordinal) && line.EndsWith(Suffix, StringComparison.Ordinal) && line.Length >= Prefix.Length + Suffix.Length
            ? line[Prefix.Length..^Suffix.Length]
            : line;

    private static bool ReadsAsCard(string body, bool acceptOtherLengths) =>
        CardUidParser.Parse(body, new CardInputFormat { AcceptOtherLengths = acceptOtherLengths }).IsAccepted
        || CardUidParser.Parse(body, new CardInputFormat { Encoding = CardInputEncoding.Decimal, AcceptOtherLengths = acceptOtherLengths }).IsAccepted;

    private void Changed()
    {
        OnPropertyChanged(nameof(PrefixOffer));
        OnPropertyChanged(nameof(SuffixOffer));
        OnPropertyChanged(nameof(HasChoice));
        OnPropertyChanged(nameof(Instruction));
    }

    /// <summary>The stage only (rule 1).</summary>
    public override string ToString() => $"CardCheckScan {{ Stage = {Stage} }}";
}
