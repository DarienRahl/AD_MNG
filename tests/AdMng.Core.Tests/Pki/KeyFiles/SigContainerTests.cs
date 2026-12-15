using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Testing.Pki;

namespace AdMng.Core.Tests.Pki.KeyFiles;

/// <summary>
/// The <c>.sig</c> writer and reader of docs/dev/p-certificate-services.md 3.2: the layout (<c>N</c>, <c>F</c>, the certificate
/// PEM, the <c>openssl enc</c> part), the strict and the tolerant reader, the caps and the wrong password. The <c>openssl</c>
/// interop is in <c>AdMng.Pki.Tests</c>.
/// </summary>
public sealed class SigContainerTests : IDisposable
{
    private readonly byte[] _certificate;
    private readonly HeldPrivateKey _key;
    private readonly KeyFilePassword _password = KeyFilePassword.FromTyped(PkiSamples.SamplePassword);

    public SigContainerTests()
    {
        (_certificate, _key) = KeyFileSamples.IssueSigningCertificate(KeyFileSamples.Lucja);
    }

    public void Dispose()
    {
        _key.Dispose();
        _password.Clear();
    }

    [Fact]
    public void Write_HasTheThreePartsOfTheFormat()
    {
        var content = SigContainer.Write(_certificate, _key.Pkcs8, _password, forcePasswordChange: false);

        var pem = Encoding.ASCII.GetBytes(new string(PemEncoding.Write("CERTIFICATE", _certificate)) + "\n");
        var header = Encoding.ASCII.GetBytes(pem.Length.ToString(CultureInfo.InvariantCulture) + "__01__\n");
        Assert.Equal(header, content[..header.Length]);
        Assert.Equal(pem, content[header.Length..(header.Length + pem.Length)]);
        var encrypted = content[(header.Length + pem.Length)..];
        Assert.Equal("Salted__"u8.ToArray(), encrypted[..8]);
        Assert.Equal(0, (encrypted.Length - 16) % 16);
        Assert.DoesNotContain((byte)'\r', content[..(header.Length + pem.Length)]);
        Assert.All(Encoding.ASCII.GetString(pem).Split('\n')[1..^3], line => Assert.Equal(64, line.Length));
    }

    [Fact]
    public void Write_EncryptsTheKeyAsUnencryptedPkcs8Pem()
    {
        var content = SigContainer.Write(_certificate, _key.Pkcs8, _password, forcePasswordChange: false);
        var file = SigContainer.Read(content);

        using var passwordBytes = _password.ToUtf8();
        using var plaintext = OpenSslEnc.Decrypt(content[^file.EncryptedLength..], passwordBytes.Span);

        Assert.NotNull(plaintext);
        Assert.Equal(new string(PemEncoding.Write("PRIVATE KEY", _key.Pkcs8)) + "\n", Encoding.ASCII.GetString(plaintext.Span));
    }

    [Fact]
    public void Write_TheFlagOfTheSwitch()
    {
        var forced = SigContainer.Write(_certificate, _key.Pkcs8, _password, forcePasswordChange: true);

        var file = SigContainer.Read(forced);
        Assert.Equal(SigContainer.FlagForcePasswordChange, file.Flag);
        Assert.True(file.ForcesPasswordChange);
        Assert.False(SigContainer.Read(SigContainer.Write(_certificate, _key.Pkcs8, _password, forcePasswordChange: false)).ForcesPasswordChange);
    }

    [Fact]
    public void Write_SaltsEveryFile()
    {
        var first = SigContainer.Write(_certificate, _key.Pkcs8, _password, forcePasswordChange: false);
        var second = SigContainer.Write(_certificate, _key.Pkcs8, _password, forcePasswordChange: false);

        var encrypted = SigContainer.Read(first).EncryptedLength;
        Assert.Equal(first[..^encrypted], second[..^encrypted]);
        Assert.NotEqual(first[^encrypted..], second[^encrypted..]);
    }

    [Fact]
    public void Write_WithAFixedSalt_IsDeterministic()
    {
        var salt = Convert.FromHexString("0011223344556677");

        var first = SigContainer.Write(_certificate, _key.Pkcs8, _password, forcePasswordChange: false, salt);
        var second = SigContainer.Write(_certificate, _key.Pkcs8, _password, forcePasswordChange: false, salt);

        Assert.Equal(first, second);
        Assert.Equal(salt, first[^SigContainer.Read(first).EncryptedLength..][8..16]);
    }

    [Fact]
    public void Write_RefusesWhatTheFormatCannotCarry()
    {
        Assert.Throws<ArgumentException>(() => SigContainer.Write([], _key.Pkcs8, _password, forcePasswordChange: false));
        Assert.Throws<ArgumentException>(() => SigContainer.Write(_certificate, [], _password, forcePasswordChange: false));
        Assert.Throws<ArgumentException>(() => SigContainer.Write(_certificate, _key.Pkcs8, _password, forcePasswordChange: false, new byte[4]));
        Assert.Throws<ArgumentNullException>(() => SigContainer.Write(_certificate, _key.Pkcs8, null!, forcePasswordChange: false));
    }

    [Fact]
    public void Write_ToleratesNoClearedPassword()
    {
        var cleared = KeyFilePassword.FromTyped(PkiSamples.SamplePassword);
        cleared.Clear();

        Assert.Throws<ObjectDisposedException>(() => SigContainer.Write(_certificate, _key.Pkcs8, cleared, forcePasswordChange: false));
    }

    [Fact]
    public void Read_AFileTheProgramWrote_IsValid()
    {
        var content = SigContainer.Write(_certificate, _key.Pkcs8, _password, forcePasswordChange: false);

        var file = SigContainer.Read(content);

        Assert.Equal(SigReadStatus.Valid, file.Status);
        Assert.Equal(SigContainer.FlagNoForcedChange, file.Flag);
        Assert.Equal(_certificate, file.CertificateDer);
        Assert.NotNull(file.Certificate);
        Assert.Equal(KeyFileSamples.Lucja.ObjectSid, file.Certificate.SidExtension);
        var newline = Array.IndexOf(content, (byte)'\n');
        Assert.Equal(content.Length - newline - 1 - file.DeclaredLength!.Value, file.EncryptedLength);
    }

    [Theory]
    [InlineData("42")]
    [InlineData("99")]
    public void Read_KeepsAnotherTwoDigitFlagAsText(string flag)
    {
        var content = WithHeader(Valid(), h => h.Replace("__01__", "__" + flag + "__", StringComparison.Ordinal));

        var file = SigContainer.Read(content);

        Assert.Equal(SigReadStatus.Valid, file.Status);
        Assert.Equal(flag, file.Flag);
        Assert.False(file.ForcesPasswordChange);
    }

    [Theory]
    [InlineData("0{0}__01__\n")]
    [InlineData("{0}__01__\r\n")]
    [InlineData("{0}__1__\n")]
    [InlineData("{0}__0a__\n")]
    [InlineData("{0}_01_\n")]
    [InlineData(" {0}__01__\n")]
    [InlineData("+{0}__01__\n")]
    public void Read_AFirstLineThatDoesNotMatch_FindsTheCertificateTolerantly(string format)
    {
        var (_, pem, encrypted) = Parts(Valid());
        var header = string.Format(CultureInfo.InvariantCulture, format, pem.Length);

        var file = SigContainer.Read([.. Encoding.ASCII.GetBytes(header), .. pem, .. encrypted]);

        Assert.Equal(SigReadStatus.UnknownHeader, file.Status);
        Assert.Equal(_certificate, file.CertificateDer);
        Assert.Null(file.Flag);
        Assert.Null(file.DeclaredLength);
        Assert.Equal(encrypted.Length, file.EncryptedLength);
    }

    [Fact]
    public void Read_SevenDigits_AreNoHeader()
    {
        var (_, pem, encrypted) = Parts(Valid());

        var file = SigContainer.Read([.. "1234567__01__\n"u8.ToArray(), .. pem, .. encrypted]);

        Assert.Equal(SigReadStatus.UnknownHeader, file.Status);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    [InlineData(100_000)]
    public void Read_AWrongN_IsUnreadable(int delta)
    {
        var (_, pem, encrypted) = Parts(Valid());
        var header = Encoding.ASCII.GetBytes((pem.Length + delta).ToString(CultureInfo.InvariantCulture) + "__01__\n");

        var file = SigContainer.Read([.. header, .. pem, .. encrypted]);

        Assert.Equal(SigReadStatus.Unreadable, file.Status);
        Assert.Equal(pem.Length + delta, file.DeclaredLength);
        Assert.Null(file.CertificateDer);
    }

    [Fact]
    public void Read_TwoCertificatesInPartTwo_AreUnreadable()
    {
        var (_, pem, encrypted) = Parts(Valid());
        byte[] twice = [.. pem, .. Encoding.ASCII.GetBytes(new string(PemEncoding.Write("CERTIFICATE", PkiSamples.IssuingCaDer)) + "\n")];

        var file = SigContainer.Read([.. Header(twice.Length), .. twice, .. encrypted]);

        Assert.Equal(SigReadStatus.Unreadable, file.Status);
    }

    [Theory]
    [InlineData("PRIVATE KEY")]
    [InlineData("X509 CRL")]
    public void Read_AnotherPemInPartTwo_IsUnreadable(string label)
    {
        var (_, _, encrypted) = Parts(Valid());
        var pem = Encoding.ASCII.GetBytes(new string(PemEncoding.Write(label, _certificate)) + "\n");

        Assert.Equal(SigReadStatus.Unreadable, SigContainer.Read([.. Header(pem.Length), .. pem, .. encrypted]).Status);
    }

    [Fact]
    public void Read_TextBeforeTheCertificateInPartTwo_IsUnreadable()
    {
        var (_, pem, encrypted) = Parts(Valid());
        byte[] prefixed = [.. "Bag Attributes\n"u8.ToArray(), .. pem];

        Assert.Equal(SigReadStatus.Unreadable, SigContainer.Read([.. Header(prefixed.Length), .. prefixed, .. encrypted]).Status);
    }

    [Fact]
    public void Read_ACertificateThatDoesNotParse_IsUnreadable()
    {
        var (_, _, encrypted) = Parts(Valid());
        var pem = Encoding.ASCII.GetBytes(new string(PemEncoding.Write("CERTIFICATE", PkiSamples.MalformedDer)) + "\n");

        Assert.Equal(SigReadStatus.Unreadable, SigContainer.Read([.. Header(pem.Length), .. pem, .. encrypted]).Status);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(16)]
    [InlineData(17)]
    [InlineData(31)]
    public void Read_ABrokenPartThree_IsUnreadable(int length)
    {
        var (header, pem, encrypted) = Parts(Valid());

        Assert.Equal(SigReadStatus.Unreadable, SigContainer.Read([.. header, .. pem, .. encrypted[..length]]).Status);
    }

    [Fact]
    public void Read_PartThreeWithoutTheMagic_IsUnreadable()
    {
        var (header, pem, encrypted) = Parts(Valid());
        encrypted[0] = (byte)'s';

        Assert.Equal(SigReadStatus.Unreadable, SigContainer.Read([.. header, .. pem, .. encrypted]).Status);
    }

    [Fact]
    public void Read_AHandMadeFile_HasAnUnknownHeader()
    {
        var pem = Encoding.ASCII.GetBytes(new string(PemEncoding.Write("CERTIFICATE", _certificate)).Replace("\n", "\r\n", StringComparison.Ordinal));
        byte[] content = [.. "plik testowy – Łucja\r\n"u8.ToArray(), .. pem, .. "\r\n"u8.ToArray(), .. RandomNumberGenerator.GetBytes(48)];

        var file = SigContainer.Read(content);

        Assert.Equal(SigReadStatus.UnknownHeader, file.Status);
        Assert.Equal(_certificate, file.CertificateDer);
        Assert.Equal(0, file.EncryptedLength);
    }

    [Fact]
    public void Read_TheTolerantScan_SkipsOtherPemBlocksAndStopsAt64KiB()
    {
        var key = Encoding.ASCII.GetBytes(new string(PemEncoding.Write("PUBLIC KEY", RandomNumberGenerator.GetBytes(64))) + "\n");
        var pem = Encoding.ASCII.GetBytes(new string(PemEncoding.Write("CERTIFICATE", _certificate)) + "\n");

        var found = SigContainer.Read([.. key, .. pem]);
        var near = SigContainer.Read([.. Enumerable.Repeat((byte)'\n', 1000), .. pem]);
        var tooFar = SigContainer.Read([.. Enumerable.Repeat((byte)'\n', SigContainer.TolerantScanLength - 10), .. pem]);

        Assert.Equal(SigReadStatus.UnknownHeader, found.Status);
        Assert.Equal(_certificate, found.CertificateDer);
        Assert.Equal(SigReadStatus.UnknownHeader, near.Status);
        Assert.Equal(SigReadStatus.Unreadable, tooFar.Status);
    }

    [Fact]
    public void Read_CapsTheFileSize()
    {
        var content = Valid();
        Array.Resize(ref content, SigContainer.MaxFileSize + 1);

        Assert.Equal(SigReadStatus.Unreadable, SigContainer.Read(content).Status);
        Assert.Equal(SigReadStatus.Unreadable, SigContainer.Read([]).Status);
        Assert.Equal(SigReadStatus.Unreadable, SigContainer.Read("no certificate here"u8).Status);
    }

    [Fact]
    public void Read_NeverThrows()
    {
        var valid = Valid();
        var random = new Random(20261215);
        for (var i = 0; i < 300; i++)
        {
            var mutated = (byte[])valid.Clone();
            for (var j = 0; j < 1 + (i % 8); j++)
            {
                mutated[random.Next(mutated.Length)] = (byte)random.Next(256);
            }

            var length = i % 3 == 0 ? random.Next(mutated.Length) : mutated.Length;
            _ = SigContainer.Read(mutated.AsSpan(0, length));
            _ = SigContainer.Read(RandomNumberGenerator.GetBytes(random.Next(1, 4096)));
        }
    }

    [Fact]
    public void Decrypt_WithThePassword_GivesTheKey()
    {
        var content = SigContainer.Write(_certificate, _key.Pkcs8, _password, forcePasswordChange: true);

        using var key = SigContainer.Decrypt(content, _password);

        Assert.NotNull(key);
        Assert.True(key.Span.SequenceEqual(_key.Pkcs8));
    }

    [Fact]
    public void Decrypt_WithAWrongPassword_IsNull()
    {
        var content = SigContainer.Write(_certificate, _key.Pkcs8, _password, forcePasswordChange: false);
        using var wrong = KeyFilePassword.FromTyped("Inne-Hasło-12".Replace('ł', 'l'));

        Assert.Null(SigContainer.Decrypt(content, wrong));
    }

    [Fact]
    public void Decrypt_APlaintextThatIsNoKeyPem_IsNull()
    {
        // The right password over something else: what a wrong password whose padding happened to check looks like.
        var (header, pem, _) = Parts(Valid());
        using var passwordBytes = _password.ToUtf8();
        var other = OpenSslEnc.Encrypt("-----BEGIN CERTIFICATE-----\nAAAA\n-----END CERTIFICATE-----\n"u8, passwordBytes.Span, new byte[8]);
        var broken = OpenSslEnc.Encrypt("-----BEGIN PRIVATE KEY-----\n!!!!\n-----END PRIVATE KEY-----\n"u8, passwordBytes.Span, new byte[8]);

        Assert.Null(SigContainer.Decrypt([.. header, .. pem, .. other], _password));
        Assert.Null(SigContainer.Decrypt([.. header, .. pem, .. broken], _password));
    }

    [Fact]
    public void Decrypt_OfAFileThatIsNotValid_IsNull()
    {
        var (_, pem, encrypted) = Parts(Valid());

        Assert.Null(SigContainer.Decrypt([.. "x\n"u8.ToArray(), .. pem, .. encrypted], _password));
        Assert.Null(SigContainer.Decrypt([], _password));
    }

    [Fact]
    public void SigFile_ToString_IsValueFree()
    {
        var text = SigContainer.Read(Valid()).ToString();

        Assert.DoesNotContain("Łucja", text, StringComparison.Ordinal);
        Assert.DoesNotContain("CN=", text, StringComparison.Ordinal);
        Assert.StartsWith("SigFile(Valid", text, StringComparison.Ordinal);
    }

    private byte[] Valid() => SigContainer.Write(_certificate, _key.Pkcs8, _password, forcePasswordChange: false);

    private static byte[] Header(int length) => Encoding.ASCII.GetBytes(length.ToString(CultureInfo.InvariantCulture) + "__01__\n");

    private static (byte[] Header, byte[] Pem, byte[] Encrypted) Parts(byte[] content)
    {
        var newline = Array.IndexOf(content, (byte)'\n') + 1;
        var length = int.Parse(Encoding.ASCII.GetString(content, 0, newline).Split("__")[0], CultureInfo.InvariantCulture);
        return (content[..newline], content[newline..(newline + length)], content[(newline + length)..]);
    }

    private static byte[] WithHeader(byte[] content, Func<string, string> change)
    {
        var (header, pem, encrypted) = Parts(content);
        return [.. Encoding.ASCII.GetBytes(change(Encoding.ASCII.GetString(header))), .. pem, .. encrypted];
    }
}
