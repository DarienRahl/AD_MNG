using AdMng.Core.Pki.KeyFiles;
using AdMng.Testing.Pki;

namespace AdMng.Core.Tests.Pki.KeyFiles;

/// <summary>
/// The file names of docs/dev/p-certificate-services.md 3.3 (a 1:1 port of the owner's scripts' rules): the folding, the base
/// name with every fallback, the <c>.bak_</c> and temporary names, and the Windows path checks.
/// </summary>
public sealed class KeyFileNamesTests
{
    [Theory]
    [InlineData("Łucja Żółć-Nowak", "lucja.zolc-nowak")]
    [InlineData("ĄĆĘŁŃÓŚŹŻ ąćęłńóśźż", "acelnoszz.acelnoszz")]
    [InlineData("Jan de la Cruz", "jan.de.la.cruz")]
    [InlineData("Weiß", "wei")]
    [InlineData("O'Brien", "obrien")]
    [InlineData("José Müller-Lüdenscheidt", "jose.muller-ludenscheidt")]
    [InlineData("Dvořák", "dvorak")]
    [InlineData("Zoë_Smith", "zoe_smith")]
    [InlineData("  Anna \t Maria  ", "anna.maria")]
    [InlineData("Anna\u00A0Maria", "anna.maria")]
    [InlineData("a..b", "a.b")]
    [InlineData("a . ' . b", "a.b")]
    [InlineData("..Gęś..", "ges")]
    [InlineData("Øresund", "resund")]
    [InlineData("ßß", "")]
    [InlineData("", "")]
    public void Fold_GivesWhatTheScriptsWrite(string text, string expected)
    {
        Assert.Equal(expected, KeyFileNames.Fold(text));
    }

    [Fact]
    public void Fold_OfNull_IsEmpty()
    {
        Assert.Equal(string.Empty, KeyFileNames.Fold(null));
    }

    [Fact]
    public void BaseName_OfTheSamples()
    {
        Assert.Equal("lzolc-nowak", KeyFileNames.BaseName(KeyFileSamples.Lucja));
        Assert.Equal("jde.la.cruz", KeyFileNames.BaseName(KeyFileSamples.Jan));
        Assert.Equal("g.brzeczyszczykiewicz", KeyFileNames.BaseName(KeyFileSamples.Disabled));
    }

    [Fact]
    public void BaseName_FallsBackInTheScriptsOrder()
    {
        var person = new KeyFilePerson("CN=x,DC=contoso,DC=test", "ßß")
        {
            GivenName = "Ångström",
            Surname = "Śledź",
            DisplayName = "Zenon Ćwik",
            Mail = "zenon.cwik@contoso.test",
        };

        Assert.Equal("asledz", KeyFileNames.BaseName(person));
        Assert.Equal("sledz", KeyFileNames.BaseName(person with { GivenName = "ß" }));
        Assert.Equal("sledz", KeyFileNames.BaseName(person with { GivenName = null }));
        Assert.Equal("zenon.cwik", KeyFileNames.BaseName(person with { Surname = "  " }));
        Assert.Equal("z.cwik", KeyFileNames.BaseName(person with { Surname = null, SamAccountName = "z.ćwik" }));
        Assert.Equal("zenon.cwik", KeyFileNames.BaseName(person with { Surname = null, DisplayName = null }));
        Assert.Equal("ßß", KeyFileNames.BaseName(person with { Surname = null, DisplayName = "ß", Mail = null }));
        Assert.Equal("ßß", KeyFileNames.BaseName(person with { Surname = null, DisplayName = null, Mail = "@contoso.test" }));
    }

    [Fact]
    public void Layout_IsTheRawLoginAndTheBaseName()
    {
        var layout = KeyFileNames.Layout(KeyFileSamples.Lucja);

        Assert.Equal("lucja.zolc", layout.FolderName);
        Assert.Equal("lzolc-nowak", layout.BaseName);
        Assert.Equal("lzolc-nowak.pfx", layout.PfxFileName);
        Assert.Equal("lzolc-nowak.sig", layout.SigFileName);
        Assert.Equal("KeyFileLayout", layout.ToString());
    }

    [Fact]
    public void BackupFileName_UsesTheClockTimeOfTheOffset()
    {
        var local = new DateTimeOffset(2026, 10, 13, 14, 5, 9, TimeSpan.FromHours(2));

        Assert.Equal("lzolc-nowak.bak_20261013_140509.pfx", KeyFileNames.BackupFileName("lzolc-nowak.pfx", local));
        Assert.Equal("jde.la.cruz.bak_20261013_140509.sig", KeyFileNames.BackupFileName("jde.la.cruz.sig", local));
        Assert.Equal("bez-rozszerzenia.bak_20261013_140509", KeyFileNames.BackupFileName("bez-rozszerzenia", local));
    }

    [Theory]
    [InlineData("lzolc-nowak.bak_20261013_140509.pfx", true)]
    [InlineData("lzolc-nowak.bak_20261013_140509.sig", true)]
    [InlineData("LZOLC-NOWAK.BAK_20261013_140509.SIG", true)]
    [InlineData("lzolc-nowak.bak_cokolwiek.sig", true)]
    [InlineData("lzolc-nowak_20261013_140509.sig", true)]
    [InlineData("lzolc-nowak_20261013_140509.SIG", true)]
    [InlineData("lzolc-nowak_20261013_140509.pfx", false)]
    [InlineData("_20261013_140509.sig", false)]
    [InlineData("lzolc-nowak_2026101_1405099.sig", false)]
    [InlineData("lzolc-nowak.sig", false)]
    [InlineData("lzolc-nowak.pfx", false)]
    [InlineData("bak.sig", false)]
    public void IsBackup_KnowsBothKindsOfOlderCopies(string name, bool expected)
    {
        Assert.Equal(expected, KeyFileNames.IsBackup(name));
    }

    [Fact]
    public void TemporaryFileName_IsRecognized()
    {
        var temporary = KeyFileNames.TemporaryFileName("lzolc-nowak.sig");

        Assert.NotEqual("lzolc-nowak.sig", temporary);
        Assert.StartsWith("lzolc-nowak.sig", temporary, StringComparison.Ordinal);
        Assert.True(KeyFileNames.IsTemporary(temporary));
        Assert.True(KeyFileNames.IsTemporary(temporary.ToUpperInvariant()));
        Assert.False(KeyFileNames.IsTemporary("lzolc-nowak.sig"));
        Assert.False(KeyFileNames.IsBackup(temporary));
        Assert.NotEqual(".sig", Path.GetExtension(temporary));
        Assert.NotEqual(".pfx", Path.GetExtension(KeyFileNames.TemporaryFileName("lzolc-nowak.pfx")));
    }

    [Theory]
    [InlineData("lzolc-nowak.pfx", KeyFilePathProblem.None)]
    [InlineData("lucja.zolc", KeyFilePathProblem.None)]
    [InlineData("CONSOLE", KeyFilePathProblem.None)]
    [InlineData("com10", KeyFilePathProblem.None)]
    [InlineData("nul_x.pfx", KeyFilePathProblem.None)]
    [InlineData("CON", KeyFilePathProblem.ReservedName)]
    [InlineData("con", KeyFilePathProblem.ReservedName)]
    [InlineData("Nul.pfx", KeyFilePathProblem.ReservedName)]
    [InlineData("AUX .sig", KeyFilePathProblem.ReservedName)]
    [InlineData("prn.bak_20261013_140509.pfx", KeyFilePathProblem.ReservedName)]
    [InlineData("COM1", KeyFilePathProblem.ReservedName)]
    [InlineData("lpt9.sig", KeyFilePathProblem.ReservedName)]
    [InlineData("COM\u00B9", KeyFilePathProblem.ReservedName)]
    [InlineData("kowalski.", KeyFilePathProblem.TrailingDotOrSpace)]
    [InlineData("kowalski ", KeyFilePathProblem.TrailingDotOrSpace)]
    [InlineData(".", KeyFilePathProblem.TrailingDotOrSpace)]
    [InlineData("..", KeyFilePathProblem.TrailingDotOrSpace)]
    [InlineData("a:b", KeyFilePathProblem.InvalidCharacters)]
    [InlineData("a/b", KeyFilePathProblem.InvalidCharacters)]
    [InlineData("a\\b", KeyFilePathProblem.InvalidCharacters)]
    [InlineData("a*b", KeyFilePathProblem.InvalidCharacters)]
    [InlineData("a?b", KeyFilePathProblem.InvalidCharacters)]
    [InlineData("a\"b", KeyFilePathProblem.InvalidCharacters)]
    [InlineData("a<b>", KeyFilePathProblem.InvalidCharacters)]
    [InlineData("a|b", KeyFilePathProblem.InvalidCharacters)]
    [InlineData("a\tb", KeyFilePathProblem.InvalidCharacters)]
    [InlineData("", KeyFilePathProblem.Empty)]
    [InlineData("   ", KeyFilePathProblem.Empty)]
    public void CheckName_HasTheWindowsRules(string name, KeyFilePathProblem expected)
    {
        Assert.Equal(expected, KeyFileNames.CheckName(name));
    }

    [Theory]
    [InlineData(@"C:\Klucze\lucja.zolc\lzolc-nowak.pfx", KeyFilePathProblem.None)]
    [InlineData(@"c:/Klucze/lucja.zolc/lzolc-nowak.pfx", KeyFilePathProblem.None)]
    [InlineData(@"\\srv-pliki.contoso.test\Klucze$\lucja.zolc\lzolc-nowak.sig", KeyFilePathProblem.None)]
    [InlineData(@"\\?\C:\Klucze\lucja.zolc\lzolc-nowak.sig", KeyFilePathProblem.None)]
    [InlineData(@"\\?\UNC\srv-pliki\Klucze\lucja.zolc\lzolc-nowak.sig", KeyFilePathProblem.None)]
    [InlineData("/srv/klucze/lucja.zolc/lzolc-nowak.sig", KeyFilePathProblem.None)]
    [InlineData(@"Klucze\lucja.zolc\lzolc-nowak.sig", KeyFilePathProblem.None)]
    [InlineData(@"C:\Klucze\\lucja.zolc\lzolc-nowak.sig", KeyFilePathProblem.None)]
    [InlineData(@"C:\Klucze\CON\lzolc-nowak.pfx", KeyFilePathProblem.ReservedName)]
    [InlineData(@"C:\Klucze\lucja.zolc.\lzolc-nowak.pfx", KeyFilePathProblem.TrailingDotOrSpace)]
    [InlineData(@"C:\Klucze\lucja:zolc\lzolc-nowak.pfx", KeyFilePathProblem.InvalidCharacters)]
    [InlineData(@"C:\Klucze\lucja.zolc\lzolc-nowak.pfx|", KeyFilePathProblem.InvalidCharacters)]
    [InlineData("", KeyFilePathProblem.Empty)]
    public void CheckPath_ChecksEveryComponentBelowTheRoot(string path, KeyFilePathProblem expected)
    {
        Assert.Equal(expected, KeyFileNames.CheckPath(path));
    }

    [Fact]
    public void CheckPath_HasTheWindowsLengthLimit()
    {
        var folder = @"C:\Klucze\" + new string('k', 200) + @"\lucja.zolc\";
        var fits = folder + new string('a', KeyFileNames.MaxPathLength - folder.Length - 4) + ".sig";

        Assert.Equal(KeyFileNames.MaxPathLength, fits.Length);
        Assert.Equal(KeyFilePathProblem.None, KeyFileNames.CheckPath(fits));
        Assert.Equal(KeyFilePathProblem.TooLong, KeyFileNames.CheckPath(fits.Insert(folder.Length, "a")));
    }
}
