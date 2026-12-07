using System.Collections;
using System.Globalization;
using System.Resources;
using System.Text;
using System.Text.RegularExpressions;
using AdMng.Core.PowerShell;
using AdMng.PowerShell.Commands;

namespace AdMng.PowerShell.Tests;

/// <summary>
/// The PowerShell window names the program "Sternik AD" (ADR-0011; docs/dev/rename-sternik-ad.md, unit RN-U3): the texts of the
/// commands (<c>CommandStrings</c>), the host's name and title (RN-D15 – the name module logging writes into event 4103), the
/// messages of the guards and the host, the help and every other string of the engine, never an old name.
/// </summary>
public sealed partial class ProductNameTests
{
    /// <summary>
    /// The gap between two words of a name, as in G1 of the rename note: spaces, or a line break with an optional comment or
    /// quote marker – so a name split across the lines of a value is found too.
    /// </summary>
    private const string Gap = @"(?:[^\S\r\n]|\r?\n[^\S\r\n]*(?:///?|#|>|\*|--)?[^\S\r\n]*)+";

    private static readonly ResourceManager CommandStrings = new("AdMng.PowerShell.Resources.CommandStrings", typeof(AdmCommands).Assembly);

    /// <summary>
    /// The forms of the program's name a text may use (RN-D1, RN-D3): "Sternik" never stands alone and "Sternik AD" is never
    /// shortened; Polish declines "Sternik" ("w Sterniku AD" is written "w programie Sternik AD").
    /// </summary>
    private static readonly Dictionary<string, string[]> NameForms = new(StringComparer.Ordinal)
    {
        ["en"] = ["Sternik AD"],
        ["pl"] = ["Sternik AD", "Sternika AD", "Sternikowi AD", "Sternikiem AD"],
    };

    [Theory]
    [InlineData("en")]
    [InlineData("pl")]
    public void NoCommandText_NamesTheProgramByAnOldName_AndTheNewNameIsWrittenAsTheRuleSays(string language)
    {
        var entries = Load(language);
        var old = entries
            .SelectMany(e => OldName().Matches(e.Value).Select(m => $"{e.Key}: {string.Join(' ', m.Value.Split())}"))
            .Order(StringComparer.Ordinal)
            .ToList();
        var named = entries
            .SelectMany(e => NewName().Matches(e.Value).Select(m => (e.Key, Form: string.Join(' ', m.Value.Split()))))
            .ToList();
        var wrong = named
            .Where(n => !NameForms[language].Contains(n.Form, StringComparer.Ordinal))
            .Select(n => $"{n.Key}: {n.Form}")
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(entries.Count > 40, $"{entries.Count} texts");
        Assert.Equal([], old);
        Assert.Equal([], wrong);

        // The two texts that explain a limit of the program keep its name (RN-D14): a command outside a connected window, and a
        // search by the value of a secret attribute.
        Assert.Contains("Sternik AD", entries["Context.Missing"], StringComparison.Ordinal);
        Assert.Contains("Sternik AD", entries["Search.Secret"], StringComparison.Ordinal);
    }

    /// <summary>
    /// RN-D15: <c>$Host.Name</c> is what module logging writes into the "Host Name" field of event 4103 (the guide tells security
    /// teams so, chapter 8), and the raw UI's title says the same.
    /// </summary>
    [Fact]
    public async Task TheHost_AndItsTitle_AreSternikAdPowerShell()
    {
        await using var session = await TestSessions.CreateAsync();

        var items = await TestSessions.RunAsync(session, "$Host.Name; $Host.UI.RawUI.WindowTitle");

        Assert.Equal("Sternik AD PowerShell\nSternik AD PowerShell\n", TestSessions.Text(items));
    }

    /// <summary>
    /// What the window refuses, by every guard and every part of the host that can say it here: each message names "the Sternik AD
    /// PowerShell window" (the guide quotes it, chapter 11). Two messages no session here can show are checked as texts in
    /// <see cref="NoStringOfTheEngine_NamesTheProgramByAnOldName"/>: the script file guard's (the engine asks an authorization
    /// manager on Windows only; SessionCommandsTests) and the replacement commands' outside a session of the window.
    /// </summary>
    public static TheoryData<string, string, bool> Refusals { get; } = new()
    {
        { "Start-Job", "Start-Job { 1 }", false },
        { "Import-Module", "Import-Module Microsoft.PowerShell.Utility", false },
        { "Invoke-Command", "Invoke-Command { 1 }", false },
        { "Invoke-Expression", "Invoke-Expression '1'", false },
        { "Get-Credential", "Get-Credential", false },
        { "Start-Process", "Start-Process pwsh", false },
        { "Out-GridView", "1 | Out-GridView", false },
        { "a file writer", "1 | Out-File out.txt", false },
        { "using module", "using module ActiveDirectory", false },
        { "the background operator", "Get-Date &", false },
        { "ForEach-Object -Parallel", "1 | ForEach-Object -Parallel { $_ }", false },
        { "a redirection to a file", "'x' > out.txt", false },
        { "a command too deep", "$x = " + new string('(', 200) + "1" + new string(')', 200), false },
        { "Start-Transcript without a file", "Start-Transcript", false },
        { "module auto-loading (the variable's description)", "(Get-Variable PSModuleAutoLoadingPreference).Description", false },
        { "a nested prompt", "$Host.EnterNestedPrompt()", true },
        { "a single key", "$Host.UI.RawUI.ReadKey()", true },
        { "a credential prompt", "$Host.UI.PromptForCredential('caption', 'message', 'user', 'target')", true },
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public async Task EveryRefusal_NamesTheSternikAdPowerShellWindow(string what, string script, bool trusted)
    {
        await using var session = await TestSessions.CreateAsync();
        if (trusted)
        {
            await session.SetLanguageModeAsync(PowerShellLanguageMode.Full, TestContext.Current.CancellationToken);
        }

        var items = await TestSessions.RunAsync(session, script);
        var text = string.Concat(items.OfType<PowerShellTextItem>().Select(t => t.Text));

        Assert.True(text.Contains("Sternik AD PowerShell window", StringComparison.Ordinal), $"{what}: {text}");
        Assert.DoesNotMatch(OldName(), text);
    }

    /// <summary>The help of the commands (English, MAML) names the program "Sternik AD": <c>Get-AdmVersion</c> tells its version.</summary>
    [Fact]
    public async Task TheHelp_NamesTheProgramSternikAd()
    {
        var file = File.ReadAllText(Path.Combine(Path.GetDirectoryName(typeof(AdmCommands).Assembly.Location)!, AdmCommands.HelpFileName));
        await using var session = await TestSessions.CreateAsync();

        var items = await TestSessions.RunAsync(session, "$h = Get-Help Get-AdmVersion -Full; $h.Synopsis.Trim(); $h.description[0].Text.Trim()");

        Assert.Equal([], OldName().Matches(file).Select(m => string.Join(' ', m.Value.Split())));
        var lines = TestSessions.Text(items).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(2, lines.Length);
        Assert.All(lines, line => Assert.Contains("Sternik AD", line, StringComparison.Ordinal));
    }

    /// <summary>
    /// Every string literal in the engine's code – the messages above, the host's name, the names of its threads (a debugger shows
    /// them) and whatever is added later – names no old name. Comments are not strings: they are swept with the rest of the code's
    /// comments (unit RN-U11), and the repository's own check (RN-U10) covers every file.
    /// </summary>
    [Fact]
    public void NoStringOfTheEngine_NamesTheProgramByAnOldName()
    {
        var folder = Path.Combine(Root(), "src", "AdMng.PowerShell");
        var files = System.IO.Directory.GetFiles(folder, "*.cs", SearchOption.AllDirectories)
            .Where(file => !Path.GetRelativePath(folder, file).Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj"))
            .ToList();

        var strings = files.SelectMany(file => Literals(File.ReadAllText(file)).Select(s => (File: Path.GetFileName(file), s.Line, s.Text))).ToList();
        var found = strings
            .Where(s => OldName().IsMatch(s.Text))
            .Select(s => $"{s.File}:{s.Line}: {s.Text}")
            .ToList();

        Assert.True(files.Count > 40, $"{files.Count} files");
        Assert.Contains(strings, s => s.File == "WindowHost.cs" && s.Text == "Sternik AD PowerShell");
        Assert.Equal([], found);
    }

    /// <summary>The literals the scan above reads: strings of every C# form, never a comment or a character literal.</summary>
    [Fact]
    public void TheScan_ReadsStrings_NotComments()
    {
        const string Code = """
            /// <summary>AD Manager in a comment.</summary>
            var a = "AD Manager"; // "AD Manager" in a trailing comment
            var b = @"say ""AD"" Manager"; var c = '"'; var d = '\'';
            var e = $"in {a} window", f = "a \" quote";
            /* AD Manager
               in a block comment */ var g = "after";
            var h = $@"verbatim {a}", i = "http://x";
            """;

        var literals = Literals(Code).Select(s => (s.Line, s.Text)).ToList();

        Assert.Equal(
            [(2, "AD Manager"), (3, "say \"AD\" Manager"), (4, "in {a} window"), (4, "a \\\" quote"), (6, "after"), (7, "verbatim {a}"), (7, "http://x")],
            literals);
    }

    /// <summary>
    /// The old names in G1's whole-value form: "AD Manager" with its Polish endings, "AdMng Watchdog", "AD Watchdog", "ADManager" and
    /// "AD_MNG".
    /// </summary>
    [GeneratedRegex("AD" + Gap + @"Manager\w*|AdMng" + Gap + "Watchdog|AD" + Gap + @"Watchdog|ADManager\b|\bAD_MNG\b", RegexOptions.CultureInvariant)]
    private static partial Regex OldName();

    /// <summary>"Sternik" in any form with the word after it, the word split from it by a line break too.</summary>
    [GeneratedRegex(@"\bSternik\w*(?:" + Gap + @"\w+)?", RegexOptions.CultureInvariant)]
    private static partial Regex NewName();

    private static Dictionary<string, string> Load(string language)
    {
        var culture = language == "en" ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(language);
        var set = CommandStrings.GetResourceSet(culture, createIfNotExists: true, tryParents: false)
            ?? throw new InvalidOperationException($"No command texts for '{language}'.");
        return set.Cast<DictionaryEntry>().ToDictionary(e => (string)e.Key, e => (string?)e.Value ?? string.Empty, StringComparer.Ordinal);
    }

    private static string Root()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "AdMng.slnx")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        return root.FullName;
    }

    /// <summary>
    /// The string literals of C# <paramref name="code"/> with the line each starts on: regular (escapes kept as written), verbatim
    /// (<c>""</c> read as one quote), interpolated (holes kept as text) and raw; comments and character literals are skipped.
    /// </summary>
    private static IEnumerable<(int Line, string Text)> Literals(string code)
    {
        var line = 1;
        var i = 0;
        while (i < code.Length)
        {
            var c = code[i];
            var next = i + 1 < code.Length ? code[i + 1] : '\0';
            if (c == '\n')
            {
                line++;
                i++;
            }
            else if (c == '/' && next == '/')
            {
                while (i < code.Length && code[i] != '\n')
                {
                    i++;
                }
            }
            else if (c == '/' && next == '*')
            {
                var end = code.IndexOf("*/", i + 2, StringComparison.Ordinal);
                end = end < 0 ? code.Length : end + 2;
                line += code.AsSpan(i, end - i).Count('\n');
                i = end;
            }
            else if (c == '\'')
            {
                i++;
                while (i < code.Length && code[i] != '\'')
                {
                    i += code[i] == '\\' ? 2 : 1;
                }

                i++;
            }
            else if (c == '"')
            {
                var start = line;
                var verbatim = i > 0 && (code[i - 1] == '@' || (code[i - 1] == '$' && i > 1 && code[i - 2] == '@'));
                var text = new StringBuilder();
                if (code.AsSpan(i).StartsWith("\"\"\""))
                {
                    var quotes = 0;
                    while (i < code.Length && code[i] == '"')
                    {
                        quotes++;
                        i++;
                    }

                    var close = new string('"', quotes);
                    var end = code.IndexOf(close, i, StringComparison.Ordinal);
                    end = end < 0 ? code.Length : end;
                    text.Append(code, i, end - i);
                    i = end + quotes;
                }
                else
                {
                    i++;
                    while (i < code.Length)
                    {
                        if (code[i] == '"' && verbatim && i + 1 < code.Length && code[i + 1] == '"')
                        {
                            text.Append('"');
                            i += 2;
                        }
                        else if (code[i] == '"')
                        {
                            i++;
                            break;
                        }
                        else if (code[i] == '\\' && !verbatim && i + 1 < code.Length)
                        {
                            text.Append(code, i, 2);
                            i += 2;
                        }
                        else
                        {
                            text.Append(code[i]);
                            i++;
                        }
                    }
                }

                line += text.ToString().Count(ch => ch == '\n');
                yield return (start, text.ToString());
            }
            else
            {
                i++;
            }
        }
    }
}
