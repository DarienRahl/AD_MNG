namespace AdMng.Presentation.Settings.Catalog;

/// <summary>
/// What a remembered value is (design note docs/dev/v5-settings.md 2.2): it decides the mark of a card, which resets touch
/// it and whether it travels in an exported settings file.
/// </summary>
public enum SettingKind
{
    /// <summary>A user choice with a default (P): marked <em>Custom</em> when it differs, reset by every reset.</summary>
    Preference,

    /// <summary>
    /// Configuration of the environment (C): servers, addresses, attributes, rules. Expected to differ once configured (no
    /// mark); reset only by its card's restore or by <em>Restore all defaults</em> with the configuration ticked.
    /// </summary>
    Configuration,

    /// <summary>Things saved with names (L): views, filters, templates, saved connections. Never reset here.</summary>
    Library,

    /// <summary>Remembered state (S): the last run, recent containers, column layouts. Never reset here.</summary>
    State,

    /// <summary>A trust decision (T): pinned certificates, a confirmation. Confirmed on each computer; never reset or exported.</summary>
    Trust,
}

/// <summary>Which part of an exported settings file a value belongs to (D15).</summary>
public enum ExportGroup
{
    /// <summary>Never exported: libraries, remembered state, trust decisions and the Watchdog address.</summary>
    None,

    /// <summary><em>Preferences and configuration</em> - always exported.</summary>
    Preferences,

    /// <summary><em>E-mail: sender and server</em> - the operator's own addresses and the SMTP server, ticked by default.</summary>
    MailSender,

    /// <summary><em>Connections (domain, server, account name – never a password)</em> - unticked by default.</summary>
    Connections,
}
