using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Resources;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Watchdog;
using AdMng.Watchdog.Contracts.Api;
using AdMng.Watchdog.Contracts.Configuration;
using AdMng.Watchdog.Contracts.Events;

namespace AdMng.Presentation.Tests.Watchdog;

/// <summary>Every "Watchdog.*" key family the tab builds at run time exists in English and Polish.</summary>
public sealed class WatchdogLocalizationTests
{
    private static readonly ResourceManager Resources = new(ResxLocalizer.ResourceBaseName, typeof(ResxLocalizer).Assembly);

    /// <summary>Keys whose Polish text is the same word as in English (product names, protocol terms).</summary>
    private static readonly HashSet<string> SameInBothLanguages = new(StringComparer.Ordinal)
    {
        "Watchdog.Title", "Watchdog.ObjectKind.Watchdog", "Watchdog.ChannelType.Email", "Watchdog.ChannelType.Teams",
        "Watchdog.ChannelType.Webhook", "Watchdog.EntraCloud.UsGovernment", "Watchdog.HealthState.Ok", "Watchdog.Role.Admin",
        "Watchdog.Stage.Tls", "Watchdog.Stage.Token", "Watchdog.Tag.krbtgt", "Watchdog.Ui.SmtpPort",

        // stage B: attack, product and section names
        "Watchdog.Tag.badSuccessor", "Watchdog.AttributionSource.OpenWec", "Watchdog.Ui.CardHost",
    };

    public static TheoryData<string, string[]> Families() => new()
    {
        { "Kind", [.. Enum.GetValues<WatchEventKind>().Select(WatchdogDisplay.KindKey)] },
        { "Category", [.. Enum.GetValues<EventCategory>().Select(WatchdogDisplay.CategoryKey)] },
        { "Severity", [.. Enum.GetValues<Severity>().Select(WatchdogDisplay.SeverityKey)] },
        { "ObjectKind", [.. Enum.GetValues<WatchObjectKind>().Select(WatchdogDisplay.ObjectKindKey)] },
        { "Reason", [.. WatchdogDisplay.ReasonCodes.SelectMany(c => new[] { WatchdogDisplay.ReasonKey(c), WatchdogDisplay.RemedyKey(c) })] },
        { "Health", [.. WatchdogDisplay.HealthCodes.SelectMany(c => new[] { WatchdogDisplay.HealthKey(c), WatchdogDisplay.HealthRemedyKey(c) })] },
        { "Hint", [.. WatchdogDisplay.Hints.Select(WatchdogDisplay.HintKey)] },
        { "Validation", [.. WatchdogDisplay.ValidationCodes.Select(WatchdogDisplay.ValidationKey)] },
        { "Stage", [.. Enum.GetValues<DeliveryStage>().Select(WatchdogDisplay.StageKey)] },
        { "Outbox", [.. Enum.GetValues<OutboxStatus>().Select(WatchdogDisplay.OutboxKey)] },
        { "State", [.. Enum.GetValues<WatchdogConnectionState>().Select(WatchdogDisplay.StateKey)] },
        { "DetailLevel", [.. Enum.GetValues<DetailLevel>().Select(WatchdogDisplay.DetailLevelKey)] },
        { "DeliveryHours", [.. Enum.GetValues<DeliveryHours>().Select(WatchdogDisplay.DeliveryHoursKey)] },
        { "SmtpSecurity", [.. Enum.GetValues<SmtpSecurity>().Select(WatchdogDisplay.SmtpSecurityKey)] },
        { "SmtpAuthentication", [.. Enum.GetValues<SmtpAuthentication>().Select(WatchdogDisplay.SmtpAuthenticationKey)] },
        { "TeamsAuthMode", [.. Enum.GetValues<TeamsAuthMode>().Select(WatchdogDisplay.TeamsAuthModeKey)] },
        { "GroupFilter", [.. Enum.GetValues<GroupFilter>().Select(WatchdogDisplay.GroupFilterKey)] },
        { "EntraCloud", [.. Enum.GetValues<EntraCloud>().Select(WatchdogDisplay.EntraCloudKey)] },
        { "Tag", [.. WatchdogDisplay.Tags.Select(WatchdogDisplay.TagKey)] },
        { "AttributionStatus", [.. Enum.GetValues<AttributionStatus>().Select(WatchdogDisplay.AttributionStatusKey)] },
        { "Suggestion", [.. WatchdogDisplay.SuggestionReasons.Select(WatchdogDisplay.SuggestionKey)] },
        { "SourceOrigin", [.. WatchdogDisplay.SourceMethods.Select(WatchdogDisplay.SourceOriginKey)] },
        { "Confidence", [.. Enum.GetValues<AttributionConfidence>().Select(WatchdogDisplay.ConfidenceKey)] },
        { "HealthState", [.. Enum.GetValues<HealthState>().Select(WatchdogDisplay.HealthStateKey)] },
        { "ChannelType", [.. Enum.GetValues<DeliveryChannelType>().Select(WatchdogDisplay.ChannelTypeKey)] },
        { "DeliveryKind", [.. Enum.GetValues<DeliveryKind>().Select(WatchdogDisplay.DeliveryKindKey)] },
        { "CertificateValidation", [.. Enum.GetValues<CertificateValidationMode>().Select(WatchdogDisplay.CertificateValidationKey)] },
        { "Tab", [.. Enum.GetValues<WatchdogSubTab>().Select(WatchdogDisplay.SubTabKey)] },
        { "Role", [.. Enum.GetValues<WatchdogRole>().Select(WatchdogDisplay.RoleKey)] },
        { "ExpiryKind", [.. Enum.GetValues<ExpiryKind>().Select(WatchdogDisplay.ExpiryKindKey)] },
        { "AttributionSource", [.. Enum.GetValues<AttributionSourceKind>().Select(WatchdogDisplay.AttributionSourceKey)] },
        { "KeytabResult", [.. KeytabStatusResults.All.Select(WatchdogDisplay.KeytabResultKey)] },
        { "CredentialKey", [.. HostCredentialKeys.All.Select(WatchdogDisplay.CredentialKeyKey)] },
        {
            "CollectorReason",
            [.. WatchdogDisplay.CollectorReasonCodes.Select(AttributionReasons.CollectorVariant)
                .SelectMany(c => new[] { WatchdogDisplay.ReasonKey(c), WatchdogDisplay.RemedyKey(c) })]
        },
    };

    [Theory]
    [MemberData(nameof(Families))]
    public void KeyFamily_ExistsInBothLanguages(string family, string[] keys)
    {
        var en = Load(CultureInfo.InvariantCulture);
        var pl = Load(CultureInfo.GetCultureInfo("pl"));

        Assert.NotEmpty(keys);
        Assert.Equal([], keys.Where(k => !en.ContainsKey(k)).Select(k => $"{family}: en {k}"));
        Assert.Equal([], keys.Where(k => !pl.ContainsKey(k)).Select(k => $"{family}: pl {k}"));
        Assert.Equal([], keys.Where(k => en.TryGetValue(k, out var v) && string.IsNullOrWhiteSpace(v)).Select(k => $"{family}: empty {k}"));
    }

    [Fact]
    public void DisplayLists_CoverEveryCodeOfTheContracts()
    {
        Assert.Equal([], Constants(typeof(EventTags)).Except(WatchdogDisplay.Tags, StringComparer.Ordinal));
        Assert.Equal([], Constants(typeof(AttributionReasons)).Except(WatchdogDisplay.ReasonCodes, StringComparer.Ordinal));
        Assert.Equal([], Constants(typeof(DeliveryHints)).Except(WatchdogDisplay.Hints, StringComparer.Ordinal));
        Assert.Equal([], EventKindCatalog.All.Select(i => i.Kind).Except(Enum.GetValues<WatchEventKind>()));
    }

    [Fact]
    public void Polish_IsATranslation_NotTheEnglishText()
    {
        var en = Load(CultureInfo.InvariantCulture);
        var pl = Load(CultureInfo.GetCultureInfo("pl"));

        var untranslated = en.Keys
            .Where(k => k.StartsWith("Watchdog.", StringComparison.Ordinal) && !SameInBothLanguages.Contains(k))
            .Where(k => string.Equals(en[k], pl[k], StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(en.Keys.Count(k => k.StartsWith("Watchdog.", StringComparison.Ordinal)) > 600);
        Assert.Equal([], untranslated);
    }

    [Fact]
    public void StageBTexts_FollowTheDesign()
    {
        var pl = new ResxLocalizer(CultureInfo.GetCultureInfo("pl-PL"));

        Assert.Equal("Konto usługi", pl[L.WatchdogLinux.CardServiceAccount]);
        Assert.Equal("Kolektor WEF", pl[L.WatchdogLinux.CardCollector]);
        Assert.Equal("Zawartość GPO", pl[L.WatchdogLinux.CardGpoContent]);
        Assert.Equal("Host", pl[L.WatchdogLinux.CardHost]);
        Assert.Equal("Ufam temu certyfikatowi", pl[L.WatchdogLinux.CertificateTrust]);
        Assert.Equal("Usuń przypięcie", pl[L.WatchdogLinux.CertificateRemovePin]);
        Assert.Equal("Porównaj z wynikiem sudo admng-watchdog cert-fingerprint na serwerze", pl[L.WatchdogLinux.CertificateCompare]);
        Assert.Equal("OpenWEC (WEF)", pl.AttributionSourceName(AttributionSourceKind.OpenWec));
        Assert.Equal("Sprawdź, czy DC przekazuje zdarzenia (GPO subskrypcji, WinRM, zapora 5985) – Stan → Kolektor WEF.",
            pl.RemedyText(AttributionReasons.CollectorVariant(AttributionReasons.DcUnreachable)));
        Assert.Equal("Zmiana plików SYSVOL bez zmiany wersji GPO – wykonawca nieznany; sprawdź, kto ma zapis do SYSVOL.",
            pl.RemedyText(AttributionReasons.SysvolNotAudited));
        Assert.Equal("przez ADWS – adres z logowania tej samej osoby", pl.SourceOriginText("adws"));
        Assert.Equal("nie udało się odczytać", pl[L.WatchdogLinux.ValueUnreadable]);
        Assert.StartsWith("DC nie przekazuje zdarzeń – sprawdź GPO subskrypcji", pl.HealthRemedy("wec.dc01.contoso.com.notForwarding"), StringComparison.Ordinal);
        Assert.Equal("Zmieniono ustawienia GPO", pl.KindName(WatchEventKind.GroupPolicySettingsChanged));
        Assert.Equal("TPM2 + klucz hosta", pl.CredentialKeyName(HostCredentialKeys.Tpm2Host));
        Assert.Equal("nowyWariant", pl.CredentialKeyName("nowyWariant"));
        Assert.Equal("nowyWynik", pl.KeytabResultName("nowyWynik"));
    }

    [Theory]
    [InlineData("Watchdog.Kind.AccountLockedOut", "Zablokowano konto")]
    [InlineData("Watchdog.Health.eventlog", "Dziennik zabezpieczeń {0}")]
    [InlineData("Watchdog.Secret.Set", "ustawione")]
    [InlineData("Watchdog.DeliveryKind.Alert", "Powiadomienie")]
    [InlineData("Watchdog.Digest.Queued", "Raport dzienny został przekazany do wysłania.")]
    public void Polish_ReadsNaturally(string key, string expected)
    {
        var localizer = new ResxLocalizer(CultureInfo.GetCultureInfo("pl-PL"));
        Assert.Equal(expected, localizer[key]);
    }

    /// <summary>
    /// The button sits in the program's own Watchdog tab, so it names what it opens, not the program (RN-D14, RN-Q7 of
    /// docs/dev/rename-sternik-ad.md) – and not "the tree": a deleted object opens the AD Recycle Bin (its hint). No text
    /// names the program by an old name: <see cref="AdMng.Presentation.Tests.Localization.ProductNameTests"/>.
    /// </summary>
    [Fact]
    public void OpenInAdMng_NamesTheObject_NotTheProgram()
    {
        var en = Load(CultureInfo.InvariantCulture);
        var pl = Load(CultureInfo.GetCultureInfo("pl"));

        Assert.Equal("Pokaż obiekt", pl[L.WatchdogUi.OpenInAdMng]);
        Assert.Equal("Show object", en[L.WatchdogUi.OpenInAdMng]);
        Assert.Contains("Kosz AD", pl[L.WatchdogUi.OpenInAdMngHint], StringComparison.Ordinal);
        Assert.Contains("AD Recycle Bin", en[L.WatchdogUi.OpenInAdMngHint], StringComparison.Ordinal);
    }

    [Fact]
    public void Texts_FallBackToTheCode_ForCodesOfANewerService()
    {
        var localizer = new ResxLocalizer(CultureInfo.GetCultureInfo("pl-PL"));

        Assert.Equal("brand.newHint", localizer.HintText("brand.newHint"));
        Assert.Equal("newReason", localizer.SuggestionText("newReason"));
        Assert.Equal("future.check", localizer.HealthText("future.check"));
        Assert.Null(localizer.HealthRemedy("future.check"));
        Assert.Equal("nowyTag", localizer.TagName("nowyTag"));
        Assert.Equal("ldap", localizer.SourceOriginText("ldap"));
        Assert.Equal(string.Empty, localizer.SourceOriginText(null));
        Assert.Equal("Zablokowano konto", localizer.KindName(WatchEventKind.AccountLockedOut));
        Assert.Equal("998", localizer.KindName((WatchEventKind)998));
    }

    private static IEnumerable<string> Constants(Type type) =>
        type.GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.IsLiteral && f.FieldType == typeof(string)).Select(f => (string)f.GetRawConstantValue()!);

    private static Dictionary<string, string> Load(CultureInfo culture)
    {
        var set = Resources.GetResourceSet(culture, createIfNotExists: true, tryParents: false)
            ?? throw new InvalidOperationException($"No resources for {culture.Name}.");
        return set.Cast<DictionaryEntry>().ToDictionary(e => (string)e.Key, e => (string?)e.Value ?? string.Empty, StringComparer.Ordinal);
    }
}
