using AdMng.Core.Pki.KeyFiles;
using AdMng.Core.Security;

namespace AdMng.Core.Tests.Pki.KeyFiles;

/// <summary>The QR payload of docs/dev/p-certificate-services.md 3.3 (decision 11): the typed number, GSM 7-bit, <c>SMSTO:</c>.</summary>
public sealed class SmsQrPayloadTests
{
    [Theory]
    [InlineData("+48 600-100-200", "+48600100200")]
    [InlineData("+48 (600) 100.200", "+48600100200")]
    [InlineData("(022) 123 45 67", "0221234567")]
    [InlineData(" 600 100 200 ", "600100200")]
    [InlineData("[+48] 600 100 200", "+48600100200")]
    [InlineData("0048 600 100 200", "0048600100200")]
    [InlineData("112", "112")]
    [InlineData("123456789012345", "123456789012345")]
    public void NormalizeNumber_RemovesTheSeparators(string typed, string expected)
    {
        Assert.Equal(expected, SmsQrPayload.NormalizeNumber(typed));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("+")]
    [InlineData("12")]
    [InlineData("1234567890123456")]
    [InlineData("48+600100200")]
    [InlineData("++48600100200")]
    [InlineData("600 100 2OO")]
    [InlineData("600/100/200")]
    [InlineData("tel:600100200")]
    [InlineData("٦٠٠١٠٠٢٠٠")]
    public void NormalizeNumber_OfNoNumber_IsNull(string? typed)
    {
        Assert.Null(SmsQrPayload.NormalizeNumber(typed));
    }

    [Theory]
    [InlineData("Dzien dobry, haslo do podpisu: Hx7#Kp2@Wm9$", true)]
    [InlineData("Ah! @£$¥ èéùìò Ç Øø Åå Δ_ΦΓΛΩΠΨΣΘΞ ÆæßÉ ¤ ¡ ÄÖÑÜ§ ¿ äöñüà", true)]
    [InlineData("^{}\\[~]|€", true)]
    [InlineData("Dzień dobry", false)]
    [InlineData("hasło", false)]
    [InlineData("`", false)]
    [InlineData("😀", false)]
    [InlineData("", true)]
    public void IsGsm7_KnowsTheDefaultAlphabetAndItsExtension(string text, bool expected)
    {
        Assert.Equal(expected, SmsQrPayload.IsGsm7(text));
    }

    [Fact]
    public void Gsm7Length_CountsTheExtensionTwice()
    {
        Assert.Equal(3, SmsQrPayload.Gsm7Length("a@$"));
        Assert.Equal(4, SmsQrPayload.Gsm7Length("a€b"));
        Assert.Null(SmsQrPayload.Gsm7Length("ą"));
    }

    [Fact]
    public void EveryKeyFilePasswordCharacter_IsOneGsm7Septet()
    {
        Assert.All(PasswordGenerator.KeyFileCharacters, c => Assert.Equal(1, SmsQrPayload.Gsm7Length(c.ToString())));
    }

    [Fact]
    public void Build_IsTheSmstoUri()
    {
        Assert.Equal("SMSTO:+48600100200:Haslo: Hx7#Kp2@Wm9$", SmsQrPayload.Build("+48600100200", "Haslo: Hx7#Kp2@Wm9$"));
        Assert.Equal("SMSTO:600100200:", SmsQrPayload.Build("600100200", string.Empty));
    }

    [Theory]
    [InlineData("+48 600 100 200")]
    [InlineData("12")]
    [InlineData("")]
    public void Build_RefusesANumberThatIsNotNormalized(string number)
    {
        var exception = Assert.Throws<ArgumentException>(() => SmsQrPayload.Build(number, "x"));

        Assert.DoesNotContain("600", exception.Message, StringComparison.Ordinal);
    }
}
