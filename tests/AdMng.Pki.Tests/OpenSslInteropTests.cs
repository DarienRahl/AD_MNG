using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Testing.Pki;

namespace AdMng.Pki.Tests;

/// <summary>
/// The <c>openssl</c> compatibility tests of docs/dev/p-certificate-services.md 3.2 (the CI job <c>key-files</c>): (1) a
/// <c>.sig</c> the program wrote opens with <c>openssl x509</c>, <c>openssl enc -d</c> and <c>openssl pkey</c>; (2) a <c>.sig</c>
/// the owner's commands (<c>Interop/make-sig.sh</c>) build from the program's <c>.pfx</c> is read by the program; (3) a golden
/// vector – a fixed key, password and salt give the same bytes from the program and from <c>openssl enc -S</c>; (4) the
/// program's <c>.pfx</c> opens with <c>openssl pkcs12 -info</c> in both encryptions. Skipped where <c>openssl</c> (or, for (2),
/// <c>bash</c>) is missing, and on Windows (the interop is the Linux CI's; the Windows CI tests the program alone). Throwaway
/// passwords reach <c>openssl</c> only as <c>-pass file:</c> / <c>-passin file:</c>, never on a command line.
/// </summary>
public sealed class OpenSslInteropTests : IDisposable
{
    private readonly DirectoryInfo _work = Directory.CreateTempSubdirectory("admng-openssl-interop-");
    private readonly byte[] _certificate;
    private readonly HeldPrivateKey _key;
    private readonly KeyFilePassword _password = KeyFilePassword.Generate(12);
    private readonly CancellationToken _cancellation = TestContext.Current.CancellationToken;

    public OpenSslInteropTests()
    {
        (_certificate, _key) = KeyFileSamples.IssueSigningCertificate(KeyFileSamples.Lucja, 0x6C01);
    }

    public void Dispose()
    {
        _key.Dispose();
        _password.Clear();
        _work.Delete(recursive: true);
    }

    [Fact]
    public async Task Test1_ASigTheProgramWrote_OpensWithOpenSsl()
    {
        var openssl = RequireTool("openssl");
        var request = new KeyFileWriteRequest(Path.Combine(_work.FullName, "lucja.zolc"), KeyFileNames.Layout(KeyFileSamples.Lucja), _certificate);
        var outcome = await new KeyFileWriter(new LocalKeyFileStore()).WriteAsync(request, _key, _password, _cancellation);
        Assert.True(outcome.Succeeded);
        var sig = await File.ReadAllBytesAsync(outcome.WrittenFiles.Single(f => f.EndsWith(".sig", StringComparison.Ordinal)), _cancellation);

        var newline = Array.IndexOf(sig, (byte)'\n');
        var header = Encoding.ASCII.GetString(sig, 0, newline);
        Assert.Matches("^[1-9][0-9]{0,5}__01__$", header);
        var length = int.Parse(header.Split("__")[0], CultureInfo.InvariantCulture);
        await WriteAsync("cert.pem", sig[(newline + 1)..(newline + 1 + length)]);
        await WriteAsync("key.enc", sig[(newline + 1 + length)..]);
        await WritePasswordAsync();

        var reprinted = await RunAsync(openssl, "x509", "-in", "cert.pem");
        var der = await RunAsync(openssl, "x509", "-in", "cert.pem", "-outform", "DER");
        await RunAsync(openssl, "enc", "-d", "-aes-256-cbc", "-md", "sha256", "-in", "key.enc", "-out", "key.pem", "-pass", "file:password.txt");
        var keyPublic = await RunAsync(openssl, "pkey", "-in", "key.pem", "-pubout");
        var certificatePublic = await RunAsync(openssl, "x509", "-in", "cert.pem", "-pubkey", "-noout");

        Assert.Equal(length, reprinted.Length);
        Assert.Equal(sig[(newline + 1)..(newline + 1 + length)], reprinted);
        Assert.Equal(_certificate, der);
        Assert.StartsWith("-----BEGIN PUBLIC KEY-----", Encoding.ASCII.GetString(keyPublic), StringComparison.Ordinal);
        Assert.Equal(certificatePublic, keyPublic);
    }

    [Theory]
    [InlineData(KeyFilePfxEncryption.Aes256Sha256, "01")]
    [InlineData(KeyFilePfxEncryption.TripleDesSha1, "00")]
    public async Task Test2_ASigTheOwnersCommandsBuildFromTheProgramsPfx_IsReadByTheProgram(KeyFilePfxEncryption encryption, string flag)
    {
        RequireTool("openssl");
        var bash = RequireTool("bash");
        await WriteAsync("lzolc-nowak.pfx", KeyFilePkcs12.Build(_certificate, KeyFileSamples.SigningChain, _key, _password, Pkcs12Parameters.For(encryption), "EOBO - Łucja Żółć-Nowak"));
        await WritePasswordAsync();

        await RunAsync(bash, Path.Combine(AppContext.BaseDirectory, "Interop", "make-sig.sh"), "lzolc-nowak.pfx", "password.txt", flag, "lzolc-nowak.sig");
        var content = await File.ReadAllBytesAsync(Path.Combine(_work.FullName, "lzolc-nowak.sig"), _cancellation);

        var file = SigContainer.Read(content);
        Assert.Equal(SigReadStatus.Valid, file.Status);
        Assert.Equal(flag, file.Flag);
        Assert.Equal(_certificate, file.CertificateDer);
        Assert.Equal(Encoding.ASCII.GetByteCount(new string(PemEncoding.Write("CERTIFICATE", _certificate)) + "\n"), file.DeclaredLength);
        using var decrypted = SigContainer.Decrypt(content, _password);
        Assert.NotNull(decrypted);
        var (modulus, exponent) = PrivateParameters(_key.Pkcs8);
        var (readModulus, readExponent) = PrivateParameters(decrypted.Span);
        Assert.Equal(modulus, readModulus);
        Assert.Equal(exponent, readExponent);
    }

    [Fact]
    public async Task Test3_AGoldenVector_IsWhatOpenSslWrites()
    {
        var openssl = RequireTool("openssl");
        var salt = Convert.FromHexString("8A1F00C35E7B2D96");
        var program = SigContainer.Write(_certificate, _key.Pkcs8, _password, forcePasswordChange: false, salt);
        await WriteAsync("cert.der", _certificate);
        await WriteAsync("key.der", _key.Pkcs8.ToArray());
        await WritePasswordAsync();

        var certificatePem = await RunAsync(openssl, "x509", "-inform", "DER", "-in", "cert.der");
        await WriteAsync("key.pem", await RunAsync(openssl, "pkey", "-inform", "DER", "-in", "key.der"));
        var encrypted = await RunAsync(openssl, "enc", "-aes-256-cbc", "-md", "sha256", "-S", Convert.ToHexString(salt), "-in", "key.pem", "-pass", "file:password.txt");

        // OpenSSL 3.0 omits "Salted__" ‖ salt when the salt is given with -S; 1.1.1 writes it. The format always has it.
        byte[] part3 = encrypted.AsSpan().StartsWith("Salted__"u8) ? encrypted : [.. "Salted__"u8.ToArray(), .. salt, .. encrypted];
        byte[] expected = [.. Encoding.ASCII.GetBytes(certificatePem.Length.ToString(CultureInfo.InvariantCulture) + "__01__\n"), .. certificatePem, .. part3];
        Assert.Equal(expected, program);
    }

    [Theory]
    [InlineData(KeyFilePfxEncryption.Aes256Sha256, "MAC: sha256, Iteration 2048", "PBES2, PBKDF2, AES-256-CBC, Iteration 2048, PRF hmacWithSHA256")]
    [InlineData(KeyFilePfxEncryption.TripleDesSha1, "MAC: sha1, Iteration 2000", "pbeWithSHA1And3-KeyTripleDES-CBC, Iteration 2000")]
    public async Task Test4_TheProgramsPfx_OpensWithOpenSslPkcs12(KeyFilePfxEncryption encryption, string mac, string pbe)
    {
        var openssl = RequireTool("openssl");
        await WriteAsync("lzolc-nowak.pfx", KeyFilePkcs12.Build(_certificate, KeyFileSamples.SigningChain, _key, _password, Pkcs12Parameters.For(encryption), "EOBO - Łucja Żółć-Nowak"));
        await WritePasswordAsync();

        var info = await RunWithErrorAsync(openssl, "pkcs12", "-info", "-noout", "-in", "lzolc-nowak.pfx", "-passin", "file:password.txt");
        var leaf = await RunAsync(openssl, "pkcs12", "-in", "lzolc-nowak.pfx", "-clcerts", "-nokeys", "-passin", "file:password.txt");
        await WriteAsync("leaf.pem", leaf);
        var der = await RunAsync(openssl, "x509", "-in", "leaf.pem", "-outform", "DER");

        Assert.Contains(mac, info, StringComparison.Ordinal);
        Assert.Contains("PKCS7 Encrypted data: " + pbe, info, StringComparison.Ordinal);
        Assert.Contains("Shrouded Keybag: " + pbe, info, StringComparison.Ordinal);
        Assert.Equal(_certificate, der);
    }

    /// <summary>The tool on the PATH, or the test is skipped.</summary>
    private static string RequireTool(string name)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The openssl interop of 3.2 runs in the Linux CI (job key-files).");
        var path = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(folder => Path.Combine(folder, name))
            .FirstOrDefault(File.Exists);
        Assert.SkipWhen(path is null, name + " is not installed.");
        return path!;
    }

    private Task WriteAsync(string name, byte[] content) => File.WriteAllBytesAsync(Path.Combine(_work.FullName, name), content, _cancellation);

    /// <summary>The throwaway password in a file only the test's user may read (openssl reads it with <c>file:</c>).</summary>
    private async Task WritePasswordAsync()
    {
        var path = Path.Combine(_work.FullName, "password.txt");
        using var bytes = _password.ToUtf8();
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        await using (var stream = new FileStream(path, options))
        {
            await stream.WriteAsync(bytes.Span.ToArray(), _cancellation);
        }
    }

    private async Task<byte[]> RunAsync(string file, params string[] arguments) => (await RunCoreAsync(file, arguments)).Output;

    private async Task<string> RunWithErrorAsync(string file, params string[] arguments)
    {
        var (output, error) = await RunCoreAsync(file, arguments);
        return Encoding.UTF8.GetString(output) + error;
    }

    private async Task<(byte[] Output, string Error)> RunCoreAsync(string file, string[] arguments)
    {
        var start = new ProcessStartInfo(file)
        {
            WorkingDirectory = _work.FullName,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start) ?? throw new InvalidOperationException("The process did not start.");
        using var output = new MemoryStream();
        var copy = process.StandardOutput.BaseStream.CopyToAsync(output, _cancellation);
        var error = process.StandardError.ReadToEndAsync(_cancellation);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_cancellation);
        timeout.CancelAfter(TimeSpan.FromMinutes(1));
        await process.WaitForExitAsync(timeout.Token);
        await copy;
        var errorText = await error;
        Assert.True(process.ExitCode == 0, $"{Path.GetFileName(file)} {arguments.FirstOrDefault()} exited with {process.ExitCode}: {errorText}");
        return (output.ToArray(), errorText);
    }

    private static (byte[] Modulus, byte[] PrivateExponent) PrivateParameters(ReadOnlySpan<byte> pkcs8)
    {
        using var rsa = RSA.Create();
        rsa.ImportPkcs8PrivateKey(pkcs8, out _);
        var parameters = rsa.ExportParameters(includePrivateParameters: true);
        return (parameters.Modulus!, parameters.D!);
    }
}
