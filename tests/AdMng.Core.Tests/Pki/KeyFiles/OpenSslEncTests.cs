using System.Security.Cryptography;
using System.Text;
using AdMng.Core.Pki.KeyFiles;

namespace AdMng.Core.Tests.Pki.KeyFiles;

/// <summary>
/// <c>openssl enc -aes-256-cbc -salt -md sha256</c> of docs/dev/p-certificate-services.md 3.2: EVP_BytesToKey with SHA-256 and
/// one iteration, AES-256-CBC with PKCS#7, <c>"Salted__" ‖ salt ‖ ciphertext</c>. The vectors were printed by OpenSSL 3.0
/// (<c>openssl enc -aes-256-cbc -md sha256 -S &lt;salt&gt; -pass file:&lt;file&gt; -P</c>); the live interop is in
/// <c>AdMng.Pki.Tests</c>.
/// </summary>
public sealed class OpenSslEncTests
{
    public static TheoryData<string, string, string, string> OpenSslVectors => new()
    {
        { "Hx7#Kp2@Wm9$", "0102030405060708", "B7B3963A07FAB9A3FFD384898296E7048E486C30AFE2860660791632956C6945", "20470ED167B37F6E8E3A26DE47985F67" },
        { "Zażółć gęślą jaźń 2026!", "A1B2C3D4E5F60718", "3A153E79C324BD970A06172AB93139149B84CFA20EB320FF40DC7B29084A1E76", "AB2116A705615251F00CAF5A3E0F294C" },
    };

    [Theory]
    [MemberData(nameof(OpenSslVectors))]
    public void DeriveKeyAndIv_GivesWhatOpenSslPrints(string password, string salt, string key, string iv)
    {
        Span<byte> derivedKey = stackalloc byte[OpenSslEnc.KeyLength];
        Span<byte> derivedIv = stackalloc byte[OpenSslEnc.IvLength];

        OpenSslEnc.DeriveKeyAndIv(Encoding.UTF8.GetBytes(password), Convert.FromHexString(salt), derivedKey, derivedIv);

        Assert.Equal(key, Convert.ToHexString(derivedKey));
        Assert.Equal(iv, Convert.ToHexString(derivedIv));
    }

    [Fact]
    public void DeriveKeyAndIv_IsEvpBytesToKeyWithOneSha256()
    {
        var password = "Gęś-12345678"u8.ToArray();
        var salt = RandomNumberGenerator.GetBytes(OpenSslEnc.SaltLength);
        var d1 = SHA256.HashData([.. password, .. salt]);
        var d2 = SHA256.HashData([.. d1, .. password, .. salt]);
        var key = new byte[OpenSslEnc.KeyLength];
        var iv = new byte[OpenSslEnc.IvLength];

        OpenSslEnc.DeriveKeyAndIv(password, salt, key, iv);

        Assert.Equal(d1, key);
        Assert.Equal(d2[..16], iv);
    }

    [Fact]
    public void Encrypt_GivesWhatOpenSslWrites()
    {
        // printf 'hello world\n' | openssl enc -aes-256-cbc -md sha256 -S 0102030405060708 -pass file:<Hx7#Kp2@Wm9$>
        // (OpenSSL 3.0 omits "Salted__" ‖ salt when -S is given; the program always writes it, as without -S.)
        var encrypted = OpenSslEnc.Encrypt("hello world\n"u8, "Hx7#Kp2@Wm9$"u8, Convert.FromHexString("0102030405060708"));

        Assert.Equal("53616C7465645F5F" + "0102030405060708" + "D50B192B276C6CD4D402852504FCC2C2", Convert.ToHexString(encrypted));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(15)]
    [InlineData(16)]
    [InlineData(17)]
    [InlineData(1000)]
    public void Encrypt_ThenDecrypt_GivesThePlaintext(int length)
    {
        var plaintext = RandomNumberGenerator.GetBytes(length);
        var salt = RandomNumberGenerator.GetBytes(OpenSslEnc.SaltLength);

        var encrypted = OpenSslEnc.Encrypt(plaintext, "Pr0be-Hasło!"u8, salt);
        using var decrypted = OpenSslEnc.Decrypt(encrypted, "Pr0be-Hasło!"u8);

        Assert.Equal(OpenSslEnc.HeaderLength + ((length / 16) + 1) * 16, encrypted.Length);
        Assert.Equal(salt, encrypted[8..16]);
        Assert.NotNull(decrypted);
        Assert.Equal(plaintext, decrypted.Span.ToArray());
    }

    [Fact]
    public void Decrypt_WithAWrongPassword_IsNullOrNotThePlaintext()
    {
        // A random padding check passes about once in 256 tries (3.2) – the caller checks the plaintext's header too.
        var plaintext = "-----BEGIN PRIVATE KEY-----\n"u8.ToArray();
        var wrongPasswordsThatDecrypted = 0;
        for (var i = 0; i < 64; i++)
        {
            var encrypted = OpenSslEnc.Encrypt(plaintext, "Właściwe-Hasło"u8, RandomNumberGenerator.GetBytes(8));
            using var decrypted = OpenSslEnc.Decrypt(encrypted, "Niewłaściwe-Hasło"u8);
            if (decrypted is not null)
            {
                wrongPasswordsThatDecrypted++;
                Assert.NotEqual(plaintext, decrypted.Span.ToArray());
            }
        }

        Assert.True(wrongPasswordsThatDecrypted < 8);
    }

    [Theory]
    [InlineData("")]
    [InlineData("53616C7465645F5F0102030405060708")]
    [InlineData("53616C7465645F5F0102030405060708D50B192B276C6CD4D402852504FCC2")]
    [InlineData("53616C7465645F5E0102030405060708D50B192B276C6CD4D402852504FCC2C2")]
    public void Decrypt_OfAMalformedInput_IsNull(string hex)
    {
        Assert.Null(OpenSslEnc.Decrypt(Convert.FromHexString(hex), "Hx7#Kp2@Wm9$"u8));
    }

    [Fact]
    public void TheSpans_AreChecked()
    {
        var key = new byte[OpenSslEnc.KeyLength];
        var iv = new byte[OpenSslEnc.IvLength];

        Assert.Throws<ArgumentException>(() => OpenSslEnc.DeriveKeyAndIv("x"u8, new byte[7], key, iv));
        Assert.Throws<ArgumentException>(() => OpenSslEnc.DeriveKeyAndIv("x"u8, new byte[8], new byte[16], iv));
        Assert.Throws<ArgumentException>(() => OpenSslEnc.DeriveKeyAndIv("x"u8, new byte[8], key, new byte[32]));
        Assert.Throws<ArgumentException>(() => OpenSslEnc.Encrypt("x"u8, "x"u8, new byte[9]));
    }
}
