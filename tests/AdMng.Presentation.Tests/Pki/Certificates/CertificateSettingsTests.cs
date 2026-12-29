using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Pki.Certificates;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Settings.Catalog;
using AdMng.Presentation.Tests.Dialogs;

namespace AdMng.Presentation.Tests.Pki.Certificates;

/// <summary>
/// The five settings of the issuance (docs/dev/p-certificate-services.md 3.4, 3.12): their defaults, the clamping of
/// <c>Normalize</c>, the round trip through the settings file (the password length is stored without the word "password"), their
/// cards in the <i>Certyfikaty</i> section – the folder and the agent certificate never exported or reset – and the section of the
/// settings window.
/// </summary>
public sealed class CertificateSettingsTests
{
    private static readonly CultureInfo Polish = CultureInfo.GetCultureInfo("pl-PL");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void TheDefaults_AreNoFolderTemplateOrAgent_TwelveCharacters_AndNoForcedChange()
    {
        var pki = new AppSettings().Pki;

        Assert.Null(pki.KeyFileRoot);
        Assert.Null(pki.SigningTemplate);
        Assert.Null(pki.EnrollmentAgentThumbprint);
        Assert.Equal(12, pki.KeyFilePassphraseLength);
        Assert.False(pki.SigForceChangeAtFirstUse);
    }

    [Theory]
    [InlineData(5, 12)]
    [InlineData(11, 12)]
    [InlineData(12, 12)]
    [InlineData(40, 40)]
    [InlineData(64, 64)]
    [InlineData(500, 64)]
    public void Normalize_ClampsThePasswordLength_ToTwelveToSixtyFour(int stored, int expected)
    {
        var pki = new PkiSettings { KeyFilePassphraseLength = stored, KeyFileRoot = "   ", SigningTemplate = " Podpis-Dokumentów ", EnrollmentAgentThumbprint = "" };

        pki.Normalize();

        Assert.Equal(expected, pki.KeyFilePassphraseLength);
        Assert.Null(pki.KeyFileRoot);
        Assert.Equal("Podpis-Dokumentów", pki.SigningTemplate);
        Assert.Null(pki.EnrollmentAgentThumbprint);
        Assert.Equal(KeyFilePassword.MinimumLength, 12);
        Assert.Equal(KeyFilePassword.MaximumLength, 64);
    }

    [Fact]
    public void TheSettingsFile_RoundTripsTheFiveSettings_AndNeverSaysPassword()
    {
        var settings = new AppSettings();
        settings.Pki.KeyFileRoot = @"\\serwer\podpisy\Łódź";
        settings.Pki.SigningTemplate = "Podpis-Dokumentów";
        settings.Pki.EnrollmentAgentThumbprint = new string('A', 40);
        settings.Pki.KeyFilePassphraseLength = 20;
        settings.Pki.SigForceChangeAtFirstUse = true;

        var json = JsonSettingsStore.Serialize(settings);
        var reread = JsonSerializer.Deserialize<AppSettings>(json, JsonSettingsStore.SerializerOptions)!;
        reread.Normalize();

        Assert.Equal(@"\\serwer\podpisy\Łódź", reread.Pki.KeyFileRoot);
        Assert.Equal("Podpis-Dokumentów", reread.Pki.SigningTemplate);
        Assert.Equal(new string('A', 40), reread.Pki.EnrollmentAgentThumbprint);
        Assert.Equal(20, reread.Pki.KeyFilePassphraseLength);
        Assert.True(reread.Pki.SigForceChangeAtFirstUse);
        var pki = JsonNode.Parse(json)!["pki"]!.AsObject();
        Assert.Equal(20, (int?)pki["keyFilePassphraseLength"]);
        Assert.True((bool?)pki["sigForceChangeAtFirstUse"]);
        Assert.DoesNotContain("password", pki.ToJsonString(), StringComparison.OrdinalIgnoreCase);

        // An older file without the new settings gets the defaults; a hand-edited length is clamped.
        var old = JsonSerializer.Deserialize<AppSettings>("""{"pki":{"showInTree":false,"keyFilePassphraseLength":3}}""", JsonSettingsStore.SerializerOptions)!;
        old.Normalize();
        Assert.False(old.Pki.ShowInTree);
        Assert.Equal(12, old.Pki.KeyFilePassphraseLength);
        Assert.Null(old.Pki.KeyFileRoot);
    }

    [Fact]
    public void TheCards_StandInTheCertificatesSection_AndTheComputersAndOperatorsOwnNeverTravel()
    {
        string[] ids = ["pki.keyFileRoot", "pki.signingTemplate", "pki.enrollmentAgent", "pki.keyFilePasswordLength", "pki.sigForcePasswordChange"];
        Assert.All(ids, id =>
        {
            var card = SettingsCatalog.Descriptor(id);
            Assert.Equal(SettingsCatalog.GroupPolicyCategory, card.CategoryId);
            Assert.Equal(L.Pki.SettingsSection, card.SectionKey);
        });

        var root = SettingsCatalog.Descriptor("pki.keyFileRoot");
        var agent = SettingsCatalog.Descriptor("pki.enrollmentAgent");
        Assert.All([root, agent], card =>
        {
            Assert.Equal(SettingKind.State, card.Kind);
            Assert.Equal(ExportGroup.None, card.ExportGroup);
            Assert.False(card.IsResettable);
        });
        Assert.Equal(["pki.enrollmentAgentThumbprint"], agent.Paths);
        Assert.Equal(SettingKind.Configuration, SettingsCatalog.Descriptor("pki.signingTemplate").Kind);
        Assert.Equal(ExportGroup.Preferences, SettingsCatalog.Descriptor("pki.signingTemplate").ExportGroup);
        Assert.Equal(SettingKind.Preference, SettingsCatalog.Descriptor("pki.keyFilePasswordLength").Kind);
        Assert.Equal(["pki.keyFilePassphraseLength"], SettingsCatalog.Descriptor("pki.keyFilePasswordLength").Paths);
        Assert.Equal(SettingKind.Preference, SettingsCatalog.Descriptor("pki.sigForcePasswordChange").Kind);
        Assert.Equal(["pki.sigForceChangeAtFirstUse"], SettingsCatalog.Descriptor("pki.sigForcePasswordChange").Paths);

        // An exported settings file carries the template, the length and the flag – never the folder or the thumbprint.
        var settings = new AppSettings();
        settings.Pki.KeyFileRoot = @"D:\Podpisy";
        settings.Pki.EnrollmentAgentThumbprint = new string('B', 40);
        settings.Pki.SigningTemplate = "Podpis-Dokumentów";
        var exported = SettingsTransfer.Export(settings, SettingsTransfer.Groups(mailSender: true, connections: true), "1.1.0");
        Assert.DoesNotContain("Podpisy", exported, StringComparison.Ordinal);
        Assert.DoesNotContain(new string('B', 40), exported, StringComparison.Ordinal);
        Assert.Contains("Podpis-Dokumentów", exported, StringComparison.Ordinal);
        Assert.Contains("keyFilePassphraseLength", exported, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheSection_LoadsAndSavesTheFiveSettings_AndSaysWhenTheLengthIsOutOfRange()
    {
        var h = await B2Harness.CreateAsync(Polish);
        await h.Settings.UpdateAsync(s =>
        {
            s.Pki.KeyFileRoot = @"\\serwer\podpisy";
            s.Pki.EnrollmentAgentThumbprint = new string('C', 40);
        }, Ct);
        using var settings = new SettingsViewModel(h.Services, h.Theme, certificates: new CertificateFeatures { SigFiles = true });
        var pki = settings.Pki;

        Assert.Equal(@"\\serwer\podpisy", pki.KeyFileRoot);
        Assert.Equal(string.Empty, pki.SigningTemplate);
        Assert.Equal(12, pki.KeyFilePasswordLength);
        Assert.Equal("Odcisk palca " + new string('C', 40), pki.AgentText);
        Assert.False(string.IsNullOrWhiteSpace(pki.CertificatesHint));

        pki.KeyFilePasswordLength = 11;
        Assert.Equal("Długość generowanych haseł plików kluczy: wartość musi mieścić się w zakresie od 12 do 64.", pki.Error);
        Assert.False(settings.SaveCommand.CanExecute(null));

        pki.KeyFilePasswordLength = 16;
        pki.SigForcePasswordChange = true;
        pki.SigningTemplate = "Podpis-Dokumentów";
        Assert.True(pki.ForgetAgentCommand.CanExecute(null));
        pki.ForgetAgentCommand.Execute(null);
        Assert.Equal("Wybierany automatycznie po Twoim adresie e-mail, w przeciwnym razie z listy", pki.AgentText);
        Assert.False(pki.ForgetAgentCommand.CanExecute(null));
        Assert.Null(pki.Error);
        await settings.SaveCommand.ExecuteAsync(null);

        var stored = h.Settings.Current.Pki;
        Assert.Equal(16, stored.KeyFilePassphraseLength);
        Assert.True(stored.SigForceChangeAtFirstUse);
        Assert.Equal("Podpis-Dokumentów", stored.SigningTemplate);
        Assert.Null(stored.EnrollmentAgentThumbprint);
        Assert.Equal(@"\\serwer\podpisy", stored.KeyFileRoot);
        Assert.Equal("PkiSettingsViewModel(30 d, CA 180 d)", pki.ToString());
    }
}
