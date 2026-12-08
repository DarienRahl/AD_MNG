using System.Globalization;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using AdMng.Presentation.Shell;
using AdMng.Presentation.Tests.TestDoubles;

namespace AdMng.Presentation.Tests.Shell;

/// <summary>
/// The text of the About box (docs/dev/microsoft-store.md D12): the name and version, then the edition the program runs as –
/// the zip archive (no package identity) or the Microsoft Store package (MSIX) – in both languages. The family name of the
/// package is for the problem report, not for the About box.
/// </summary>
public sealed class AboutTextTests
{
    private static readonly ILocalizer English = new ResxLocalizer(CultureInfo.GetCultureInfo("en-US"));
    private static readonly ILocalizer Polish = new ResxLocalizer(CultureInfo.GetCultureInfo("pl-PL"));

    [Fact]
    public void TheZipEdition_IsNamedUnderTheVersion()
    {
        var lines = Lines(AboutText.Build(English, "1.0.0 (abc1234)", new FakeAppDistribution()));

        Assert.Equal("Sternik AD 1.0.0 (abc1234)", lines[0]);
        Assert.Equal("Edition: zip archive", lines[1]);
        Assert.Equal(string.Empty, lines[2]);
        Assert.StartsWith("Modern management of Active Directory users", lines[3], StringComparison.Ordinal);
    }

    [Fact]
    public void TheStoreEdition_IsNamedUnderTheVersion_WithoutTheFamilyName()
    {
        var packaged = new FakeAppDistribution("AdMng.CiTest_k1agkkzm36n6t", AppPackageOrigin.DeveloperSigned);

        var text = AboutText.Build(English, "1.0.0", packaged);

        Assert.Equal(["Sternik AD 1.0.0", "Edition: Microsoft Store (MSIX)"], Lines(text)[..2]);
        Assert.DoesNotContain("CiTest", text, StringComparison.Ordinal);
        Assert.DoesNotContain("zip", text, StringComparison.Ordinal);
    }

    /// <summary>A zip <c>AdMng.exe</c> that a packaged program started runs with that package's identity – it is still the zip edition.</summary>
    [Fact]
    public void AZipProgramWithAnInheritedPackageIdentity_IsTheZipEdition()
    {
        var text = AboutText.Build(English, "1.0.0", new FakeAppDistribution(inheritedPackageFamilyName: "Microsoft.PowerShell_8wekyb3d8bbwe"));

        Assert.Equal("Edition: zip archive", Lines(text)[1]);
        Assert.DoesNotContain("PowerShell", text, StringComparison.Ordinal);
    }

    [Fact]
    public void InPolish_TheEditionIsTranslated()
    {
        Assert.Equal("Edycja: archiwum zip", Lines(AboutText.Build(Polish, "1.0.0", new FakeAppDistribution()))[1]);
        Assert.Equal("Edycja: Microsoft Store (MSIX)",
            Lines(AboutText.Build(Polish, "1.0.0", new FakeAppDistribution("AdMng.CiTest_k1agkkzm36n6t", AppPackageOrigin.Store)))[1]);
        Assert.StartsWith("Nowoczesne zarządzanie", Lines(AboutText.Build(Polish, "1.0.0", new FakeAppDistribution()))[3], StringComparison.Ordinal);
    }

    /// <summary>
    /// The description is the text's last line: the About box names the program only as Sternik AD, with no line about an
    /// earlier name (the owner's decision of 2026-12-08 for 1.0.0; docs/dev/rename-sternik-ad.md, RN-D9).
    /// </summary>
    [Theory]
    [InlineData("en-US", "Modern management of Active Directory users")]
    [InlineData("pl-PL", "Nowoczesne zarządzanie użytkownikami")]
    public void TheDescription_IsTheLastLine(string culture, string description)
    {
        var lines = Lines(AboutText.Build(new ResxLocalizer(CultureInfo.GetCultureInfo(culture)), "1.0.0", new FakeAppDistribution()));

        Assert.Equal(4, lines.Length);
        Assert.StartsWith(description, lines[^1], StringComparison.Ordinal);
    }

    private static string[] Lines(string text) => text.ReplaceLineEndings("\n").Split('\n');
}
