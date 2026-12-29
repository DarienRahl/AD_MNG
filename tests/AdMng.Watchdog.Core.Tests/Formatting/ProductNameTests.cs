using System.Collections;
using System.Globalization;
using System.Resources;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AdMng.Watchdog.Contracts.Configuration;
using AdMng.Watchdog.Contracts.Events;
using AdMng.Watchdog.Core.Configuration;
using AdMng.Watchdog.Core.Formatting;
using AdMng.Watchdog.Core.Formatting.AdaptiveCards;
using AdMng.Watchdog.Core.Formatting.Webhooks;
using AdMng.Watchdog.Core.Model;
using AdMng.Watchdog.Core.Tests.Formatting.AdaptiveCards;
using EventAttribution = AdMng.Watchdog.Contracts.Events.Attribution;

namespace AdMng.Watchdog.Core.Tests.Formatting;

/// <summary>
/// The service is "Sternik Watchdog" and the desktop program "Sternik AD" (ADR-0011; docs/dev/rename-sternik-ad.md, unit
/// RN-U4): the texts of both <c>NotificationStrings</c> files name them, never an old name; a text that names the
/// installation takes its configured instance name instead of a product name (RN-D10), so an installation that keeps its
/// stored "AD Watchdog" does not mix two names; and the defaults that reach new installations say "Sternik Watchdog".
/// </summary>
public sealed partial class ProductNameTests
{
    /// <summary>
    /// The gap between two words of a name, as in G1 of the rename note: spaces, or a line break with an optional comment or
    /// quote marker – so a name split across the lines of a value is found too.
    /// </summary>
    private const string Gap = @"(?:[^\S\r\n]|\r?\n[^\S\r\n]*(?:///?|#|>|\*|--)?[^\S\r\n]*)+";

    /// <summary>An instance name no product name contains, so a text that takes it is told from one that names the product.</summary>
    private const string Instance = "Watchdog – Kraków";

    private static readonly ResourceManager Resources = new(NotificationText.ResourceBaseName, typeof(NotificationText).Assembly);

    /// <summary>
    /// The forms of the new names a text may use (RN-D1, RN-D3): "Sternik AD" is never shortened and Polish declines
    /// "Sternik" ("w Sterniku AD" is written "w programie Sternik AD"); "Sternik Watchdog" is not declined – the head noun
    /// carries the case ("usługi Sternik Watchdog").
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

        var found = entries
            .SelectMany(e => OldName().Matches(e.Value).Select(m => $"{e.Key}: {string.Join(' ', m.Value.Split())}"))
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(entries.Count > 500, $"{entries.Count} texts");
        Assert.Equal([], found);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("pl")]
    public void TheNewNames_AreWrittenAsTheNamingRuleSays(string language)
    {
        var entries = Load(language);

        var found = entries
            .SelectMany(e => NewName().Matches(e.Value).Select(m => (e.Key, Form: string.Join(' ', m.Value.Split()))))
            .ToList();
        var wrong = found
            .Where(f => !NewNameForms[language].Contains(f.Form, StringComparer.Ordinal))
            .Select(f => $"{f.Key}: {f.Form}")
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal([], wrong);
        // The e-mail line that points to the desktop program (RN-D10) and the planned stop texts of design 12.1 (RN-D11).
        Assert.Equal(["Email.InAdMng", "Email.InAdMngList"], found.Where(f => f.Form != "Sternik Watchdog").Select(f => f.Key).Order(StringComparer.Ordinal));
        Assert.Equal(["Email.ServiceStopped", "Subject.ServiceStopped"], found.Where(f => f.Form == "Sternik Watchdog").Select(f => f.Key).Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// RN-D3: "Sternik Watchdog" is not declined, so a Polish text never puts it straight after a preposition – the head noun
    /// carries the case ("przez usługę Sternik Watchdog").
    /// </summary>
    [Fact]
    public void Polish_NeverPutsSternikWatchdogStraightAfterAPreposition()
    {
        Assert.Matches(PrepositionBeforeTheService(), "Otwórz w Sternik Watchdog");
        Assert.Matches(PrepositionBeforeTheService(), "W Sternik\n  Watchdog");
        Assert.DoesNotMatch(PrepositionBeforeTheService(), "To jest wiadomość testowa usługi Sternik Watchdog.");

        var found = Load("pl")
            .Where(e => PrepositionBeforeTheService().IsMatch(e.Value))
            .Select(e => $"{e.Key}: {string.Join(' ', PrepositionBeforeTheService().Match(e.Value).Value.Split())}")
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal([], found);
    }

    /// <summary>
    /// RN-D10: the e-mail line names the desktop program, where the event is found ("W programie Sternik AD: Narzędzia →
    /// Watchdog → …"); the Teams button says what it opens, the HTML event page in the browser, in the words of the e-mail's
    /// link row.
    /// </summary>
    [Theory]
    [InlineData("en", "In Sternik AD: Tools → Watchdog → event no. 18342", "In Sternik AD: Tools → Watchdog", "Open in the browser")]
    [InlineData("pl", "W programie Sternik AD: Narzędzia → Watchdog → zdarzenie nr 18342", "W programie Sternik AD: Narzędzia → Watchdog", "Otwórz w przeglądarce")]
    public void ThePointersToTheProgramAndThePage_SayWhereTheyLead(string language, string inProgram, string inProgramList, string open)
    {
        var text = NotificationText.For(language);
        var card = TeamsCardFormatterTests.AssertValidMessage(TeamsAlertCardFormatter.Alert(FormattingSamples.PrivilegeGranted(), FormattingSamples.Rule(),
            FormattingSamples.Context(language)));

        Assert.Equal(inProgram, text.Format("Email.InAdMng", "18342"));
        Assert.Equal(inProgramList, text.Get("Email.InAdMngList"));
        Assert.Equal(open, text.Get("Card.OpenInWatchdog"));
        Assert.Equal(text.Get("Email.OpenInBrowser"), text.Get("Card.OpenInWatchdog"));
        Assert.Equal(open, Assert.Single(card["actions"]!.AsArray())!["title"]!.GetValue<string>());
    }

    /// <summary>
    /// RN-D10: the test card's title, the <c>message</c> of the test webhook (which SIEM receivers see) and the sentence of a
    /// test event name the installation by its instance name, not by a product name.
    /// </summary>
    [Theory]
    [InlineData("en", Instance + " – test message", "This is a test message of " + Instance + ".")]
    [InlineData("pl", Instance + " – wiadomość testowa", "To jest wiadomość testowa usługi " + Instance + ".")]
    public void TheTestMessages_NameTheInstance(string language, string title, string sentence)
    {
        var context = NotificationContext.Create(Configuration(language, Instance), DetailLevel.Full);

        var card = TeamsCardFormatterTests.AssertValidMessage(TeamsAlertCardFormatter.Test(context, FormattingSamples.Now));
        var webhook = WebhookPayloadFormatter.Test(context, FormattingSamples.Now);
        var data = JsonNode.Parse(webhook.Body)!["data"]!;

        Assert.Equal(title, card["body"]![0]!["items"]![0]!["text"]!.GetValue<string>());
        Assert.Equal(title, card["fallbackText"]!.GetValue<string>());
        Assert.DoesNotContain(Instance, TeamsCardFormatterTests.AllText(card).Split('\n'));   // no second line with the name alone
        Assert.Equal(title, data["message"]!.GetValue<string>());
        Assert.Equal(Instance, data["instance"]!.GetValue<string>());
        Assert.Equal(title, webhook.Title);
        Assert.Equal(sentence, AlertContentBuilder.Sentence(TestEvent(), context));
    }

    /// <summary>
    /// RN-D10: the fallback text of a Teams card – the preview a phone shows – starts with the instance name, as the
    /// installation's own e-mails carry its configured prefix: every card the service sends.
    /// </summary>
    [Fact]
    public void TheTeamsPreview_StartsWithTheInstanceName()
    {
        var context = NotificationContext.Create(Configuration("pl", Instance), DetailLevel.Full);
        var granted = FormattingSamples.PrivilegeGranted();
        var created = Enumerable.Range(1, 3).Select(i => FormattingSamples.UserCreated(i)).ToList();

        var cards = new Dictionary<string, RenderedHttpMessage>(StringComparer.Ordinal)
        {
            ["alert"] = TeamsAlertCardFormatter.Alert(granted, FormattingSamples.Rule(), context),
            ["burst"] = TeamsAlertCardFormatter.Burst(created, 0, FormattingSamples.Rule("new-accounts", "Nowe konta"), context),
            ["follow-up"] = TeamsAlertCardFormatter.FollowUp([granted], FormattingSamples.Rule(), context),
            ["digest"] = TeamsDigestCardFormatter.Format(DigestSamples.Full(), context),
        };

        foreach (var (name, message) in cards)
        {
            var fallback = TeamsCardFormatterTests.AssertValidMessage(message)["fallbackText"]!.GetValue<string>();
            Assert.True(fallback.StartsWith(Instance + ": ", StringComparison.Ordinal), $"{name}: {fallback}");
        }
    }

    /// <summary>
    /// RN-D10: what a new installation gets – the records' defaults, the formatters' fallbacks for a document without the
    /// section – says "Sternik Watchdog"; a stored configuration keeps its own values (the samples of the other tests pin
    /// "[AD Watchdog]", what real installations keep). The automatic configuration migrations name the service in the
    /// configuration audit.
    /// </summary>
    [Fact]
    public void TheDefaults_NameSternikWatchdog()
    {
        var defaults = NotificationContext.Create(new WatchdogConfiguration(), DetailLevel.Full);
        var withoutSections = NotificationContext.Create(new WatchdogConfiguration { General = null!, Notifications = null! }, DetailLevel.Full);
        var stored = NotificationContext.Create(FormattingSamples.Configuration(), DetailLevel.Full);

        Assert.Equal("Sternik Watchdog", new GeneralSettings().InstanceName);
        Assert.Equal("[Sternik Watchdog]", new NotificationSettings().SubjectPrefix);
        Assert.Equal("Sternik Watchdog", defaults.InstanceName);
        Assert.Equal("[Sternik Watchdog]", defaults.SubjectPrefix);
        Assert.Equal("Sternik Watchdog", withoutSections.InstanceName);
        Assert.Equal("[Sternik Watchdog]", withoutSections.SubjectPrefix);
        Assert.Equal("[Sternik Watchdog] Wiadomość testowa", EmailSubjectBuilder.Test(defaults));
        Assert.Equal("AD Watchdog", stored.InstanceName);
        Assert.Equal("[AD Watchdog]", stored.SubjectPrefix);
        Assert.Equal("Sternik Watchdog", ConfigurationMigration.MigrationAccount);
    }

    private static WatchdogConfiguration Configuration(string language, string instance) =>
        FormattingSamples.Configuration(language) is var configuration
            ? configuration with { General = configuration.General with { InstanceName = instance } }
            : throw new InvalidOperationException();

    /// <summary>A test event: the service's own object, nameless, so it is named by the instance name.</summary>
    private static WatchEvent TestEvent() => new()
    {
        Id = 1,
        EventId = Guid.Parse("0192f3a4-5b6c-7d8e-9f00-000000000001"),
        Kind = WatchEventKind.Test,
        Severity = Severity.Info,
        Object = new ObjectRef { Dn = string.Empty, Name = string.Empty, Kind = WatchObjectKind.Watchdog },
        Domain = "contoso.com",
        DetectedAt = FormattingSamples.Now,
        Source = DetectionSource.IncrementalPoll,
        Attribution = new EventAttribution { Status = AttributionStatus.NotApplicable },
    };

    /// <summary>
    /// The old names in G1's whole-value form: "AD Manager" with its Polish endings, "AdMng Watchdog", "AD Watchdog",
    /// "ADManager" and "AD_MNG" (the repository's name, which the e-mails used for the program).
    /// </summary>
    [GeneratedRegex("AD" + Gap + @"Manager\w*|AdMng" + Gap + "Watchdog|AD" + Gap + @"Watchdog|ADManager\b|\bAD_MNG\b", RegexOptions.CultureInvariant)]
    private static partial Regex OldName();

    /// <summary>"Sternik" in any form with the word after it, the word split from it by a line break too.</summary>
    [GeneratedRegex(@"\bSternik\w*(?:" + Gap + @"\w+)?", RegexOptions.CultureInvariant)]
    private static partial Regex NewName();

    /// <summary>A Polish preposition right before "Sternik Watchdog" (any letter case, a line break between the words too).</summary>
    [GeneratedRegex(@"\b(?:przez|w|we|z|ze|do|od|ode|o|na|dla|po|u|bez|przy|za|ku|nad|pod|przed|wobec|dzięki)" + Gap + "Sternik" + Gap + "Watchdog",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex PrepositionBeforeTheService();

    private static Dictionary<string, string> Load(string language)
    {
        var culture = language == "en" ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(language);
        var set = Resources.GetResourceSet(culture, createIfNotExists: true, tryParents: false)
            ?? throw new InvalidOperationException($"No notification texts for '{language}'.");
        return set.Cast<DictionaryEntry>().ToDictionary(e => (string)e.Key, e => (string?)e.Value ?? string.Empty, StringComparer.Ordinal);
    }
}
