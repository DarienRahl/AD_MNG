namespace AdMng.Core.Cards;

/// <summary>Where card reads come from (design note docs/dev/phase3-card-assignment.md D17).</summary>
public enum CardSourceKind
{
    /// <summary>A reader in keyboard emulation (v1).</summary>
    Keyboard,

    /// <summary>A PC/SC reader (later stage).</summary>
    SmartCard,

    /// <summary>A reader on a virtual COM port (later stage).</summary>
    SerialPort,
}

/// <summary>How one read arrived.</summary>
public enum CardReadOrigin
{
    /// <summary>A keyboard line at scan speed.</summary>
    KeyboardScan,

    /// <summary>A keyboard line at typing speed, or the typed entry ("Typed by hand").</summary>
    KeyboardTyped,

    SmartCard,

    SerialPort,
}

/// <summary>One read of a card source.</summary>
/// <param name="RawText">The line as the source gave it (the line end removed); empty for PC/SC.</param>
/// <param name="Uid">The UID when the source gives bytes (PC/SC), else null (the walk parses <paramref name="RawText"/>).</param>
/// <param name="Origin">How the read arrived.</param>
/// <param name="At">When it arrived.</param>
public sealed record CardRead(string RawText, CardUid? Uid, CardReadOrigin Origin, DateTimeOffset At)
{
    /// <summary>
    /// The largest gap between two characters of a keyboard line (D4: it decided scan or typed; the live preview and the
    /// check scan show it, and the check scan learns the scan gap from it); null for a source without keys and for a keyboard
    /// line that did not come key by key.
    /// </summary>
    public TimeSpan? LargestKeyGap { get; init; }

    /// <summary>Names the origin and length only: a card value is never logged (rule 1).</summary>
    public override string ToString() => $"CardRead {{ Origin = {Origin}, Length = {RawText.Length} }}";
}
