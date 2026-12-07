using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Resources;
using System.Text.RegularExpressions;
using AdMng.Core.Ldap;
using AdMng.Presentation.Localization;
using AdMng.Watchdog.Contracts;

namespace AdMng.Presentation.Tests.Localization;

/// <summary>
/// The program is "Sternik AD" and the service "Sternik Watchdog" (ADR-0011; docs/dev/rename-sternik-ad.md, unit RN-U2):
/// the texts of both <c>Strings</c> files, the window title and the assembly attributes name them, never an old name.
/// </summary>
public sealed partial class ProductNameTests
{
    /// <summary>
    /// The gap between two words of a name, as in G1 of the rename note: spaces, or a line break with an optional comment or
    /// quote marker – so a name split across the lines of a value is found too.
    /// </summary>
    private const string Gap = @"(?:[^\S\r\n]|\r?\n[^\S\r\n]*(?:///?|#|>|\*|--)?[^\S\r\n]*)+";

    private static readonly ResourceManager Resources = new(ResxLocalizer.ResourceBaseName, typeof(ResxLocalizer).Assembly);

    /// <summary>The transition line of the About text (RN-D9), the one place an old name stays until 1.0.0.</summary>
    private static readonly Dictionary<string, string> AboutTransitionLine = new(StringComparer.Ordinal)
    {
        ["en"] = "Formerly AD Manager.",
        ["pl"] = "Dawniej AD Manager.",
    };

    /// <summary>
    /// The forms of the new names a text may use (RN-D1, RN-D3): "Sternik" never stands alone and "Sternik AD" is never
    /// shortened; Polish declines "Sternik" (but "w Sterniku AD" is written "w programie Sternik AD"), and "Sternik Watchdog"
    /// is not declined – the head noun carries the case ("w usłudze Sternik Watchdog").
    /// </summary>
    private static readonly Dictionary<string, string[]> NewNameForms = new(StringComparer.Ordinal)
    {
        ["en"] = ["Sternik AD", "Sternik Watchdog"],
        ["pl"] = ["Sternik AD", "Sternika AD", "Sternikowi AD", "Sternikiem AD", "Sternik Watchdog"],
    };

    [Theory]
    [InlineData("en")]
    [InlineData("pl")]
    public void NoValue_NamesTheProgramOrTheServiceByAnOldName(string language)
    {
        var entries = Load(language);
        var line = AboutTransitionLine[language];
        var about = entries[L.Ui.AboutText].ReplaceLineEndings("\n");

        // RN-D9: the About text ends with the transition line until 1.0.0 (not before 2027-03-01); when it goes, so does
        // this exception.
        Assert.EndsWith("\n\n" + line, about, StringComparison.Ordinal);
        entries[L.Ui.AboutText] = about[..^line.Length];

        var found = entries
            .SelectMany(e => OldName().Matches(e.Value).Select(m => $"{e.Key}: {string.Join(' ', m.Value.Split())}"))
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(entries.Count > 5000);
        Assert.Equal([], found);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("pl")]
    public void TheNewNames_AreWrittenAsTheNamingRuleSays(string language)
    {
        var entries = Load(language);
        var forms = NewNameForms[language];

        var found = entries
            .SelectMany(e => NewName().Matches(e.Value).Select(m => (e.Key, Form: string.Join(' ', m.Value.Split()))))
            .ToList();
        var wrong = found
            .Where(f => !forms.Contains(f.Form, StringComparer.Ordinal))
            .Select(f => $"{f.Key}: {f.Form}")
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal([], wrong);
        Assert.True(found.Count(f => f.Form.EndsWith(" AD", StringComparison.Ordinal)) > 40, "The program is named in the texts.");
        Assert.True(found.Count(f => f.Form == "Sternik Watchdog") > 25, "The service is named in the texts.");
    }

    /// <summary>
    /// RN-D3: "Sternik Watchdog" is not declined, so a Polish text never puts it straight after a preposition – the head noun
    /// carries the case: "przez usługę Sternik Watchdog", "w usłudze Sternik Watchdog", "z usługą Sternik Watchdog". A
    /// value whose placeholder the transport's description fills ("Wysyłka przez usługę {0}") is held by the composer's
    /// tests (<c>UserMessageComposerTests.Transport_TheWatchdog_IsNamedWithTheHeadNounThePolishCaseNeeds</c>).
    /// </summary>
    [Fact]
    public void Polish_NeverPutsSternikWatchdogStraightAfterAPreposition()
    {
        Assert.Matches(PrepositionBeforeTheService(), "Wysyłka przez Sternik Watchdog (https://admng-wd.contoso.com:8443)");
        Assert.Matches(PrepositionBeforeTheService(), "W Sternik\n  Watchdog");
        Assert.DoesNotMatch(PrepositionBeforeTheService(), "Wysyłka przez usługę Sternik Watchdog");

        var found = Load("pl")
            .Where(e => PrepositionBeforeTheService().IsMatch(e.Value))
            .Select(e => $"{e.Key}: {string.Join(' ', PrepositionBeforeTheService().Match(e.Value).Value.Split())}")
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal([], found);
    }

    /// <summary>
    /// RN-D5: the window title ends with the product's name instead of the name of Microsoft's snap-in – in both languages,
    /// so the title of a connection window reads "contoso.com – CONTOSO\anna – Sternik AD".
    /// </summary>
    [Theory]
    [InlineData("en")]
    [InlineData("pl")]
    public void TheTitles_AreTheProductsName(string language)
    {
        var entries = Load(language);

        Assert.Equal("Sternik AD", entries[L.App.Title]);
        Assert.Equal("Sternik AD", entries[L.App.ShortTitle]);
    }

    /// <summary>
    /// RN-D6: every assembly of the desktop program says "Sternik AD" in its file properties (the product name of
    /// <c>Directory.Build.props</c>); the shared Watchdog contracts ship with the program and keep it. Company and copyright
    /// name the repository until the owner decides on it (RN-Q4). <c>AdMng.exe</c> itself is checked by the CI smoke step
    /// and the release workflow, its file description too.
    /// </summary>
    [Fact]
    public void TheAssemblies_NameTheProduct()
    {
        foreach (var assembly in new[] { typeof(ResxLocalizer).Assembly, typeof(LdapFilter).Assembly, typeof(WatchdogRoutes).Assembly })
        {
            Assert.Equal("Sternik AD", assembly.GetCustomAttribute<AssemblyProductAttribute>()?.Product);
            Assert.Equal("AD_MNG", assembly.GetCustomAttribute<AssemblyCompanyAttribute>()?.Company);
            Assert.Equal("AD_MNG contributors", assembly.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright);
        }
    }

    /// <summary>
    /// The old names in G1's whole-value form: "AD Manager" with its Polish endings, "AdMng Watchdog", "AD Watchdog",
    /// "ADManager" and "AD_MNG" (which WPF also takes for an access key on a button: "AD_MNG" showed as "ADMNG").
    /// </summary>
    [GeneratedRegex("AD" + Gap + @"Manager\w*|AdMng" + Gap + "Watchdog|AD" + Gap + @"Watchdog|ADManager\b|\bAD_MNG\b", RegexOptions.CultureInvariant)]
    private static partial Regex OldName();

    /// <summary>A Polish preposition right before "Sternik Watchdog" (any letter case, a line break between the words too).</summary>
    [GeneratedRegex(@"\b(?:przez|w|we|z|ze|do|od|ode|o|na|dla|po|u|bez|przy|za|ku|nad|pod|przed|wobec|dzięki)" + Gap + "Sternik" + Gap + "Watchdog",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex PrepositionBeforeTheService();

    /// <summary>"Sternik" in any form with the word after it, the word split from it by a line break too.</summary>
    [GeneratedRegex(@"\bSternik\w*(?:" + Gap + @"\w+)?", RegexOptions.CultureInvariant)]
    private static partial Regex NewName();

    private static Dictionary<string, string> Load(string language)
    {
        var culture = language == "en" ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(language);
        var set = Resources.GetResourceSet(culture, createIfNotExists: true, tryParents: false)
            ?? throw new InvalidOperationException($"No resources for '{language}'.");
        return set.Cast<DictionaryEntry>().ToDictionary(e => (string)e.Key, e => (string?)e.Value ?? string.Empty, StringComparer.Ordinal);
    }
}
