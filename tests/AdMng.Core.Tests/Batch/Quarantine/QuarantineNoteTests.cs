using AdMng.Core.Batch.Quarantine;

namespace AdMng.Core.Tests.Batch.Quarantine;

public class QuarantineNoteTests
{
    private static readonly DateOnly Date = new(2026, 12, 28);

    private const string Domain = "DC=contoso,DC=test";

    [Fact]
    public void Compose_WritesTextMarkerAndOrigin()
    {
        var note = QuarantineNote.Compose(null, "Wyłączone: konto nieaktywne", Date, "OU=Biuro,OU=Firma");

        Assert.Equal("Wyłączone: konto nieaktywne [Sternik AD quarantine 2026-12-28; from OU=Biuro,OU=Firma]", note);
    }

    [Fact]
    public void Compose_AppendsWithoutRemovingOrShorteningTheExistingText()
    {
        const string existing = "  Księgowość – umowa do 2027 | pokój 12  ";

        var note = QuarantineNote.Compose(existing, "Nieaktywne", Date, "OU=Biuro");

        Assert.Equal(existing + " | Nieaktywne [Sternik AD quarantine 2026-12-28; from OU=Biuro]", note);
    }

    [Theory]
    [InlineData(null, "", "[Sternik AD quarantine 2026-12-28]")]
    [InlineData("", "  ", "[Sternik AD quarantine 2026-12-28]")]
    [InlineData("Opis", "", "Opis | [Sternik AD quarantine 2026-12-28]")]
    public void Compose_WithoutTextOrOrigin(string? existing, string text, string expected) =>
        Assert.Equal(expected, QuarantineNote.Compose(existing, text, Date, null));

    [Fact]
    public void Compose_RefusesAnInvalidText() =>
        Assert.Throws<ArgumentException>(() => QuarantineNote.Compose(null, "dwa\nwiersze", Date, null));

    [Fact]
    public void IsValidText_OneShortLineWithoutTheMarker()
    {
        Assert.True(QuarantineNote.IsValidText(string.Empty));
        Assert.True(QuarantineNote.IsValidText(new string('ł', QuarantineNote.MaxTextLength)));
        Assert.False(QuarantineNote.IsValidText(null));
        Assert.False(QuarantineNote.IsValidText(new string('ł', QuarantineNote.MaxTextLength + 1)));
        Assert.False(QuarantineNote.IsValidText("a\r\nb"));
        Assert.False(QuarantineNote.IsValidText("a\tb"));
        Assert.False(QuarantineNote.IsValidText("a\u2028b"));
        Assert.False(QuarantineNote.IsValidText("x [Sternik AD quarantine 2020-01-01]"));
    }

    [Fact]
    public void NewestDate_ReadsTheNewestWellFormedMarker()
    {
        var description =
            "A [Sternik AD quarantine 2025-03-01; from OU=X] | B [Sternik AD quarantine 2026-12-28] | C [Sternik AD quarantine 2026-01-02; from OU=Y]";

        Assert.Equal(Date, QuarantineNote.NewestDate([description]));
        Assert.True(QuarantineNote.HasDate([description], new DateOnly(2025, 3, 1)));
        Assert.False(QuarantineNote.HasDate([description], new DateOnly(2025, 3, 2)));
    }

    [Theory]
    [InlineData("zwykły opis")]
    [InlineData("[Sternik AD quarantine 2026-13-01]")]
    [InlineData("[Sternik AD quarantine 2026-12-28")]
    [InlineData("[Sternik AD quarantine 2026-12-28 ]")]
    [InlineData("[Sternik AD quarantine wkrótce]")]
    [InlineData("[sternik ad quarantine 2026-12-28]")]
    [InlineData("")]
    public void NewestDate_IgnoresWhatIsNotAMarker(string description) =>
        Assert.Null(QuarantineNote.NewestDate([description]));

    [Theory]
    [InlineData("CN=Jan,OU=Biuro,OU=Firma," + Domain, "OU=Biuro,OU=Firma")]
    [InlineData("CN=Jan,OU=Oddział\\, Łódź," + Domain, "OU=Oddział\\, Łódź")]
    [InlineData("CN=Jan," + Domain, null)]
    [InlineData("CN=Jan,OU=Biuro,DC=inna,DC=test", null)]
    [InlineData("nie DN", null)]
    public void OriginOf_IsTheContainerWithoutTheDomain(string dn, string? expected) =>
        Assert.Equal(expected, QuarantineNote.OriginOf(dn, Domain));
}
