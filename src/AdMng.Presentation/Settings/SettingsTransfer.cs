using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AdMng.Core.Messaging;
using AdMng.Presentation.Pki.Certificates;
using AdMng.Presentation.Settings.Catalog;

namespace AdMng.Presentation.Settings;

/// <summary>Why a file cannot be imported as settings (D15).</summary>
public enum SettingsFileProblem
{
    /// <summary>Another format marker, no settings object, or not JSON at all.</summary>
    NotASettingsFile,

    /// <summary>Larger than <see cref="SettingsTransfer.MaxFileBytes"/>.</summary>
    TooLarge,
}

/// <summary>A file that is not a settings file of the program, or one too large to be one (D15).</summary>
public sealed class SettingsFileException : Exception
{
    public SettingsFileException(SettingsFileProblem problem)
        : base(problem == SettingsFileProblem.TooLarge ? "The file is too large to be a settings file." : "Not a settings file of the program.")
    {
        Problem = problem;
    }

    public SettingsFileException(SettingsFileProblem problem, Exception inner)
        : base("Not a settings file of the program.", inner)
    {
        Problem = problem;
    }

    public SettingsFileProblem Problem { get; }
}

/// <summary>
/// An exported settings file as read (D15): the groups chosen when it was written and the partial settings it holds. Choices
/// only, never directory data or a password (rules 1 and 2); <see cref="ToString"/> names the groups and counts the values.
/// </summary>
public sealed class SettingsFile
{
    internal SettingsFile(IReadOnlySet<ExportGroup> groups, JsonObject settings, string? app)
    {
        Groups = groups;
        Settings = settings;
        App = app;
    }

    /// <summary>The groups the file says were exported (<em>Preferences and configuration</em> always).</summary>
    public IReadOnlySet<ExportGroup> Groups { get; }

    /// <summary>The version of the program that wrote it ("1.0.0"), or null.</summary>
    public string? App { get; }

    /// <summary>The partial settings: only the paths of the exported values, nulls written out.</summary>
    internal JsonObject Settings { get; }

    public override string ToString() => $"SettingsFile {{ Groups = {string.Join(", ", Groups.Order())}, Values = {Settings.Count} }}";
}

/// <summary>What an import put into the draft (D15).</summary>
/// <param name="Changed">The values that differed from the draft and were put into it, in catalog order.</param>
/// <param name="TrustFallback">
/// The file asked for an SMTP certificate pin or an insecure TLS mode that this computer has not confirmed: the safe choice was
/// taken instead, and the line says so.
/// </param>
public sealed record SettingsImportResult(IReadOnlyList<SettingDescriptor> Changed, bool TrustFallback)
{
    /// <summary>The categories of the changed values.</summary>
    public int CategoryCount => Changed.Select(d => d.CategoryId).Distinct(StringComparer.Ordinal).Count();

    public override string ToString() => $"SettingsImportResult {{ Changed = {Changed.Count}, Categories = {CategoryCount}, TrustFallback = {TrustFallback} }}";
}

/// <summary>
/// Export and import of the settings, version 1 (design note docs/dev/v5-settings.md D15): a JSON file with the store's
/// options – <c>{"format": "AdMng.Settings", "version": 1, "app": "1.0.0", "groups": [...], "settings": {...}}</c> – that
/// holds the values of the chosen groups only. <em>Preferences and configuration</em> always travel; <em>E-mail: sender and
/// server</em> and <em>Connections</em> when their boxes are ticked. Libraries, remembered state, trust decisions and the
/// Watchdog address never do (their export group is <see cref="ExportGroup.None"/>), and the settings hold no password.
/// </summary>
/// <remarks>
/// An import puts into the draft only the values of the groups the file names, and of those only the values whose every path
/// the file holds (a file of an older version does not reset a value it never had). Trust travels with its value or not at
/// all: a pinned SMTP certificate without this computer's pin reads as the system's trust, an insecure TLS mode without this
/// computer's confirmation as STARTTLS required. Saved connections are added by name, never replaced or deleted (a saved
/// connection also decides which one the Connect window offers first).
/// </remarks>
public static class SettingsTransfer
{
    /// <summary>The format marker of an exported settings file (the pattern of the views file, <c>AdMng.Views</c>).</summary>
    public const string FormatMarker = "AdMng.Settings";

    /// <summary>The version of the file this program writes.</summary>
    public const int CurrentVersion = 1;

    /// <summary>A larger file is refused unread: a settings file is a few kilobytes.</summary>
    public const long MaxFileBytes = 5L * 1024 * 1024;

    private const string SavedConnectionsId = "connections.saved";

    /// <summary>The proposed file name: <c>AdMng-settings-2026-12-02.json</c> – no computer or user name in it.</summary>
    public static string DefaultFileName(DateOnly date) =>
        $"AdMng-settings-{date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)}.json";

    /// <summary>The groups an export with these boxes writes: <em>Preferences and configuration</em> always.</summary>
    public static IReadOnlySet<ExportGroup> Groups(bool mailSender, bool connections)
    {
        var groups = new HashSet<ExportGroup> { ExportGroup.Preferences };
        if (mailSender)
        {
            groups.Add(ExportGroup.MailSender);
        }

        if (connections)
        {
            groups.Add(ExportGroup.Connections);
        }

        return groups;
    }

    /// <summary>
    /// The descriptors an export of <paramref name="groups"/> writes, in catalog order: of the cards <paramref name="features"/>
    /// offer (null: the default features).
    /// </summary>
    public static IReadOnlyList<SettingDescriptor> Exported(IReadOnlySet<ExportGroup> groups, CertificateFeatures? features = null)
    {
        ArgumentNullException.ThrowIfNull(groups);
        return [.. SettingsCatalog.DescriptorsOf(features).Where(d => d.ExportGroup != ExportGroup.None && groups.Contains(d.ExportGroup))];
    }

    /// <summary>The file of the saved settings <paramref name="saved"/> with the values of <paramref name="groups"/>.</summary>
    public static string Export(AppSettings saved, IReadOnlySet<ExportGroup> groups, string appVersion, CertificateFeatures? features = null)
    {
        ArgumentNullException.ThrowIfNull(saved);
        ArgumentNullException.ThrowIfNull(groups);
        var full = JsonSerializer.SerializeToNode(saved, JsonSettingsStore.SerializerOptions)!.AsObject();
        var partial = new JsonObject();
        foreach (var descriptor in Exported(groups, features))
        {
            foreach (var path in descriptor.Paths)
            {
                // A null value is written out (the store's options leave it out): the file says the value is empty, and an
                // import puts the empty value in, instead of keeping the other computer's.
                SetAt(partial, path, NodeAt(full, path)?.DeepClone());
            }
        }

        var file = new JsonObject
        {
            ["format"] = FormatMarker,
            ["version"] = CurrentVersion,
            ["app"] = appVersion,
            ["groups"] = new JsonArray([.. groups.Where(g => g != ExportGroup.None).Order().Select(g => (JsonNode?)JsonValue.Create(g.ToString()))]),
            ["settings"] = partial,
        };
        return file.ToJsonString(JsonSettingsStore.SerializerOptions);
    }

    /// <summary>Reads a settings file: larger than <see cref="MaxFileBytes"/>, not JSON or of another format is refused.</summary>
    /// <exception cref="SettingsFileException">The file is not a settings file of the program.</exception>
    public static async Task<SettingsFile> ReadAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(path);
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
        if (stream.Length > MaxFileBytes)
        {
            throw new SettingsFileException(SettingsFileProblem.TooLarge);
        }

        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return Parse(await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Parses the text of a settings file.</summary>
    /// <exception cref="SettingsFileException">Not JSON, another format marker or no settings object.</exception>
    public static SettingsFile Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        if (Encoding.UTF8.GetByteCount(json) > MaxFileBytes)
        {
            throw new SettingsFileException(SettingsFileProblem.TooLarge);
        }

        JsonNode? root;
        try
        {
            root = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        }
        catch (JsonException ex)
        {
            throw new SettingsFileException(SettingsFileProblem.NotASettingsFile, ex);
        }

        if (root is not JsonObject file
            || file["format"] is not JsonValue format || !format.TryGetValue<string>(out var marker)
            || !string.Equals(marker, FormatMarker, StringComparison.Ordinal)
            || file["settings"] is not JsonObject settings)
        {
            throw new SettingsFileException(SettingsFileProblem.NotASettingsFile);
        }

        var groups = new HashSet<ExportGroup> { ExportGroup.Preferences };
        if (file["groups"] is JsonArray names)
        {
            foreach (var name in names.OfType<JsonValue>())
            {
                // A group's name only (any case): Enum.TryParse would also take a number ("2") or a list of flags.
                if (name.TryGetValue<string>(out var text)
                    && Enum.GetNames<ExportGroup>().FirstOrDefault(n => string.Equals(n, text, StringComparison.OrdinalIgnoreCase)) is { } known
                    && Enum.Parse<ExportGroup>(known) is var group and not ExportGroup.None)
                {
                    groups.Add(group);
                }
            }
        }

        var app = file["app"] is JsonValue appValue && appValue.TryGetValue<string>(out var version) ? version : null;
        return new SettingsFile(groups, settings, app);
    }

    /// <summary>
    /// Puts the values of <paramref name="file"/> into <paramref name="draft"/>: the descriptors of the groups the file names
    /// whose every path it holds, normalized as the store would, with trust only as this computer confirmed it. A value equal
    /// to the draft's is no change, so importing the same file twice changes nothing the second time.
    /// </summary>
    /// <exception cref="SettingsFileException">The settings object cannot be read as settings.</exception>
    public static SettingsImportResult Apply(SettingsFile file, AppSettings draft, CertificateFeatures? features = null)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(draft);
        AppSettings imported;
        try
        {
            imported = file.Settings.Deserialize<AppSettings>(JsonSettingsStore.SerializerOptions) ?? new AppSettings();
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException or FormatException)
        {
            throw new SettingsFileException(SettingsFileProblem.NotASettingsFile, ex);
        }

        // Trust is this computer's (D15): the file never carries it, so the file's values are read with this computer's pin and
        // confirmation - an insecure TLS mode the draft has not confirmed normalizes to STARTTLS required.
        imported.UserMessages ??= new();
        imported.UserMessages.Smtp ??= new();
        var smtp = imported.UserMessages.Smtp;
        smtp.PinnedSha256 = draft.UserMessages?.Smtp?.PinnedSha256;
        smtp.InsecureTlsConfirmed = draft.UserMessages?.Smtp?.InsecureTlsConfirmed ?? false;
        var askedTls = smtp.Tls;
        var askedCertificate = smtp.Certificate;
        imported.Normalize();
        var trustFallback = false;
        if (smtp.Certificate == SmtpCertificateCheck.PinnedSha256 && smtp.PinnedSha256 is null)
        {
            smtp.Certificate = SmtpCertificateCheck.SystemTrust;
        }

        var changed = new List<SettingDescriptor>();
        foreach (var descriptor in Exported(file.Groups, features).Where(d => d.Paths.All(p => HasPath(file.Settings, p))))
        {
            if (descriptor.Id == SavedConnectionsId)
            {
                if (AddConnections(imported, draft))
                {
                    changed.Add(descriptor);
                }

                continue;
            }

            if (descriptor.Id is "messages.smtpTls" && askedTls != smtp.Tls
                || descriptor.Id is "messages.smtpCertificate" && askedCertificate != smtp.Certificate)
            {
                trustFallback = true;
            }

            if (!descriptor.HasSameValue(imported, draft))
            {
                descriptor.CopyValue(imported, draft);
                changed.Add(descriptor);
            }
        }

        return new SettingsImportResult(changed, trustFallback);
    }

    /// <summary>The saved connections of the file whose names the draft does not have are added after the draft's own.</summary>
    private static bool AddConnections(AppSettings imported, AppSettings draft)
    {
        var names = new HashSet<string>(draft.ConnectionProfiles.Select(p => p.Name), StringComparer.OrdinalIgnoreCase);
        var added = imported.ConnectionProfiles.Where(p => names.Add(p.Name)).ToList();
        if (added.Count == 0)
        {
            return false;
        }

        draft.ConnectionProfiles = [.. draft.ConnectionProfiles, .. added];
        return true;
    }

    private static JsonNode? NodeAt(JsonObject root, string path)
    {
        JsonNode? node = root;
        foreach (var part in path.Split('.'))
        {
            node = node is JsonObject obj && obj.TryGetPropertyValue(part, out var child) ? child : null;
        }

        return node;
    }

    private static bool HasPath(JsonObject root, string path)
    {
        var parts = path.Split('.');
        JsonObject? node = root;
        for (var i = 0; i < parts.Length - 1; i++)
        {
            node = node?[parts[i]] as JsonObject;
        }

        return node is not null && node.ContainsKey(parts[^1]);
    }

    private static void SetAt(JsonObject root, string path, JsonNode? value)
    {
        var parts = path.Split('.');
        var node = root;
        for (var i = 0; i < parts.Length - 1; i++)
        {
            if (node[parts[i]] is not JsonObject child)
            {
                child = new JsonObject();
                node[parts[i]] = child;
            }

            node = child;
        }

        node[parts[^1]] = value;
    }
}
