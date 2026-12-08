using System.Reflection;
using System.Text.RegularExpressions;
using AdMng.Testing.SourceCode;
using AdMng.Watchdog.Client;
using AdMng.Watchdog.Contracts;
using AdMng.Watchdog.Core;
using AdMng.Watchdog.Keytab;
using AdMng.Watchdog.Service.Hosting;
using AdMng.Watchdog.Service.Tests.Infrastructure;
using Microsoft.Extensions.Logging;

namespace AdMng.Watchdog.Service.Tests.Hosting;

/// <summary>
/// The service names itself "Sternik Watchdog" (ADR-0011; docs/dev/rename-sternik-ad.md, RN-D6, RN-D10, RN-D11): the file
/// properties of its assemblies – the projects that ship only in the Debian package set "Sternik Watchdog"; the contracts
/// and the client, which ship with the desktop program too, keep its "Sternik AD" –, its journal lines and every other
/// string of its code. Company and copyright name the repository until the owner decides on it.
/// </summary>
public sealed partial class ProductNameTests
{
    /// <summary>
    /// The gap between two words of a name, as in G1 of the rename note: spaces, or a line break with an optional comment or
    /// quote marker – so a name split across the lines of a string is found too.
    /// </summary>
    private const string Gap = @"(?:[^\S\r\n]|\r?\n[^\S\r\n]*(?:///?|#|>|\*|--)?[^\S\r\n]*)+";

    /// <summary>The projects of the service and the ones it shares with the desktop program.</summary>
    private static readonly string[] Projects =
        ["AdMng.Watchdog.Contracts", "AdMng.Watchdog.Core", "AdMng.Watchdog.Service", "AdMng.Watchdog.Keytab", "AdMng.Watchdog.Client"];

    [Fact]
    public void TheServicesOwnAssemblies_NameTheService()
    {
        Assert.Equal("Sternik Watchdog", Product(typeof(ServiceVersion).Assembly));
        Assert.Equal("Sternik Watchdog", Product(typeof(KeytabTool).Assembly));
        Assert.Equal("Sternik Watchdog", Product(typeof(WatchdogCoreServiceCollectionExtensions).Assembly));
        Assert.Equal("AdMng.Watchdog", typeof(ServiceVersion).Assembly.GetName().Name);
        Assert.Equal("admng-watchdog-keytab", typeof(KeytabTool).Assembly.GetName().Name);
    }

    [Fact]
    public void TheAssembliesSharedWithTheDesktop_NameTheProgram()
    {
        foreach (var assembly in new[] { typeof(WatchdogRoutes).Assembly, typeof(IWatchdogClient).Assembly })
        {
            Assert.Equal("Sternik AD", Product(assembly));
            Assert.Equal("AD_MNG", assembly.GetCustomAttribute<AssemblyCompanyAttribute>()?.Company);
            Assert.Equal("AD_MNG contributors", assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright);
        }
    }

    /// <summary>
    /// RN-D11: the journal lines name the service – the start line (event 1001, with the configured instance name) and the
    /// line of a host that could not even be configured. The identifier <c>admng-watchdog</c> and the event ids stay; the
    /// crit line of <c>admng-watchdog-failed.service</c> is <see cref="PackagingFilesTests"/>'.
    /// </summary>
    [Fact]
    public void TheJournalLines_NameTheService()
    {
        var log = typeof(StartupChecks).GetNestedType("Log", BindingFlags.NonPublic)!;
        var started = log.GetMethod("Started", BindingFlags.Public | BindingFlags.Static)!.GetCustomAttribute<LoggerMessageAttribute>()!;

        Assert.Equal("Sternik Watchdog {Version} started (instance {Instance}).", started.Message);
        Assert.Equal(EventLogIds.ServiceStarted, started.EventId);
        Assert.StartsWith("Sternik Watchdog: the service could not be configured (exit code ", StartupFailureLog.Message("json.invalid"), StringComparison.Ordinal);
    }

    /// <summary>
    /// Every string literal in the code of the service and of the projects it shares with the desktop program – notification
    /// fallbacks, defaults, the account of the automatic configuration migrations, journal lines and whatever is added later –
    /// names no old name. Kept on purpose: the SQL comments of the applied migrations (history, RN-D17) and the Windows event
    /// source of 0.2.0, created by its install script (an identifier of the Windows code, removed with it; note 1.14). Comments
    /// were swept with the rest of the code's comments (RN-U11), and the repository's own check (RN-U10) keeps every file clean.
    /// </summary>
    [Fact]
    public void NoStringOfTheService_NamesAnOldName()
    {
        var files = Projects
            .Select(project => RepositoryFiles.Path("src/" + project))
            .SelectMany(folder => System.IO.Directory.GetFiles(folder, "*.cs", SearchOption.AllDirectories)
                .Where(file => !Path.GetRelativePath(folder, file).Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj")))
            .ToList();

        var strings = files
            .SelectMany(file => CSharpStringLiterals.Read(File.ReadAllText(file))
                .Select(s => (File: Path.GetRelativePath(RepositoryFiles.Root, file).Replace('\\', '/'), s.Line, s.Text)))
            .ToList();
        var found = strings
            .SelectMany(s => OldName().Matches(s.Text).Select(m => (s.File, s.Line, Name: string.Join(' ', m.Value.Split()))))
            .Where(s => !KeptOnPurpose(s.File, s.Name))
            .Select(s => $"{s.File}:{s.Line}: {s.Name}")
            .ToList();

        Assert.True(files.Count > 300, $"{files.Count} files");
        Assert.Contains(strings, s => s.File.EndsWith("Configuration/GeneralSettings.cs", StringComparison.Ordinal) && s.Text == "Sternik Watchdog");
        Assert.Contains(strings, s => s.File.EndsWith("Hosting/LoggingSetup.cs", StringComparison.Ordinal) && s.Text == "AdMng Watchdog");
        Assert.Equal([], found);
    }

    private static bool KeptOnPurpose(string file, string name) =>
        (file.StartsWith("src/AdMng.Watchdog.Service/Storage/Migrations/Migration000", StringComparison.Ordinal) && name == "AdMng Watchdog")
        || (file == "src/AdMng.Watchdog.Service/Hosting/LoggingSetup.cs" && name == "AdMng Watchdog");

    private static string? Product(Assembly assembly) => assembly.GetCustomAttribute<AssemblyProductAttribute>()?.Product;

    /// <summary>
    /// The old names in G1's whole-value form: "AD Manager" with its Polish endings, "AdMng Watchdog", "AD Watchdog",
    /// "ADManager" and "AD_MNG". The identifiers <c>AdMng-Watchdog/{version}</c> (the user agent, RN-D2) and
    /// <c>AdMng.Watchdog</c> are not names.
    /// </summary>
    [GeneratedRegex("AD" + Gap + @"Manager\w*|AdMng" + Gap + "Watchdog|AD" + Gap + @"Watchdog|ADManager\b|\bAD_MNG\b", RegexOptions.CultureInvariant)]
    private static partial Regex OldName();
}
