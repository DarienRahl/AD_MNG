using System.Text.RegularExpressions;

namespace AdMng.Pki.Tests;

/// <summary>
/// The PKCS#12 reading rule of docs/dev/p-certificate-services.md 3.3 pinned on the source of <c>src/AdMng.Pki</c>: no
/// <c>X509Certificate</c>/<c>X509Certificate2</c> constructor (the PKCS#12 overloads import the key into a Windows key
/// container), no collection <c>Import</c>, no <c>LoadPkcs12*</c> without <c>X509KeyStorageFlags.EphemeralKeySet</c> in the same
/// statement and never <c>PersistKeySet</c>. PKCS#12 is read through <c>Pkcs12Info</c>; DER through
/// <c>X509CertificateLoader.LoadCertificate</c>. And the agent store reads the operator's stores only.
/// </summary>
public sealed partial class PkiSourceTests
{
    [Fact]
    public void AdMngPki_NeverLoadsPkcs12IntoAKeyStore()
    {
        var sources = Directory.EnumerateFiles(Path.Combine(RepositoryRoot(), "src", "AdMng.Pki"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj"))
            .ToList();

        Assert.NotEmpty(sources);
        var violations = sources.SelectMany(f => Violations(File.ReadAllText(f)).Select(v => Path.GetFileName(f) + ": " + v)).ToList();
        Assert.Empty(violations);
    }

    [Fact]
    public void TheAgentStore_OnlyReadsTheStores_AndTheIssuerNeverOpensOne()
    {
        // 3.3: the operator's stores are opened read-only, nothing is added or removed, and an agent's key is never exported.
        var store = SourceWithoutComments("EnrollmentAgentStore.cs");
        var issuer = SourceWithoutComments("CertificateIssuer.cs");

        Assert.Contains("OpenFlags.ReadOnly", store, StringComparison.Ordinal);
        foreach (var forbidden in new[] { "OpenFlags.ReadWrite", "OpenFlags.MaxAllowed", "store.Add", "store.Remove", "Export" })
        {
            Assert.DoesNotContain(forbidden, store, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("X509Store", issuer, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("var c = new X509Certificate2(bytes, password);", true)]
    [InlineData("var c = new X509Certificate2(path);", true)]
    [InlineData("X509Certificate2 c = new(bytes);", true)]
    [InlineData("private readonly X509Certificate2? _c = new (bytes, password)", true)]
    [InlineData("var x = new X509Certificate2Collection()", false)]
    [InlineData("var c = new X509Certificate(bytes);", true)]
    [InlineData("collection.Import(bytes, password, X509KeyStorageFlags.EphemeralKeySet);", true)]
    [InlineData("var c = X509CertificateLoader.LoadPkcs12(bytes, password);", true)]
    [InlineData("var c = X509CertificateLoader.LoadPkcs12FromFile(path, password,\n    X509KeyStorageFlags.EphemeralKeySet);", false)]
    [InlineData("var c = X509CertificateLoader.LoadPkcs12Collection(bytes, password, X509KeyStorageFlags.EphemeralKeySet | X509KeyStorageFlags.PersistKeySet);", true)]
    [InlineData("var c = X509CertificateLoader.LoadCertificate(der);", false)]
    [InlineData("var info = Pkcs12Info.Decode(bytes, out _);", false)]
    [InlineData("/// never <c>new X509Certificate2(bytes, password)</c> or <c>LoadPkcs12</c>", false)]
    [InlineData("// new X509Certificate2(bytes)", false)]
    public void TheScanner_FindsTheForbiddenCalls(string code, bool forbidden)
    {
        Assert.Equal(forbidden, Violations(code).Any());
    }

    /// <summary>The forbidden calls of one source file (comments removed; a statement runs to its <c>;</c>).</summary>
    private static IEnumerable<string> Violations(string code)
    {
        var withoutComments = BlockComment().Replace(LineComment().Replace(code, string.Empty), string.Empty);
        foreach (var statement in withoutComments.Split(';'))
        {
            var text = Whitespace().Replace(statement, " ").Trim();
            if (CertificateConstructor().IsMatch(text))
            {
                yield return "an X509Certificate constructor: " + text;
            }

            if (text.Contains(".Import(", StringComparison.Ordinal))
            {
                yield return "a certificate collection Import: " + text;
            }

            if (text.Contains("PersistKeySet", StringComparison.Ordinal))
            {
                yield return "PersistKeySet: " + text;
            }

            if (text.Contains("LoadPkcs12", StringComparison.Ordinal) && !text.Contains("X509KeyStorageFlags.EphemeralKeySet", StringComparison.Ordinal))
            {
                yield return "LoadPkcs12 without EphemeralKeySet: " + text;
            }
        }
    }

    private static string SourceWithoutComments(string fileName)
    {
        var code = File.ReadAllText(Path.Combine(RepositoryRoot(), "src", "AdMng.Pki", fileName));
        return BlockComment().Replace(LineComment().Replace(code, string.Empty), string.Empty);
    }

    private static string RepositoryRoot()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "AdMng.slnx")))
        {
            root = root.Parent;
        }

        return root?.FullName ?? throw new InvalidOperationException("The repository root (AdMng.slnx) was not found.");
    }

    [GeneratedRegex(@"//[^\n]*")]
    private static partial Regex LineComment();

    [GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex BlockComment();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"\bnew\s+X509Certificate2?\s*\(|\bX509Certificate2?\??\s+\w+\s*=\s*new\s*\(")]
    private static partial Regex CertificateConstructor();
}
