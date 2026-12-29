using System.Formats.Asn1;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using AdMng.Core.Pki.Requests;
using AdMng.Testing.Pki;

namespace AdMng.Core.Tests.Pki.Requests;

/// <summary>The chain from the CA certificates (<see cref="IssuerChain"/>) and the saved files (<see cref="CertificateFileEncoder"/>).</summary>
public sealed class CertificateFilesTests
{
    private static readonly byte[] Leaf = PkiSamples.DcLdapsDer();

    [Fact]
    public void TheChain_GoesFromTheIssuerToTheRoot()
    {
        var chain = IssuerChain.Build(Leaf, [PkiSamples.RootCaDer, PkiSamples.MalformedDer, PkiSamples.IssuingCaDer]);

        Assert.True(chain.IsComplete);
        Assert.Equal([PkiSamples.IssuingCaDer, PkiSamples.RootCaDer], chain.Certificates);
    }

    [Fact]
    public void AMissingIssuer_LeavesTheChainIncomplete()
    {
        var withoutRoot = IssuerChain.Build(Leaf, [PkiSamples.IssuingCaDer]);
        var nothing = IssuerChain.Build(Leaf, [PkiSamples.RootCaDer]);

        Assert.False(withoutRoot.IsComplete);
        Assert.Equal([PkiSamples.IssuingCaDer], withoutRoot.Certificates);
        Assert.Equal((false, 0), (nothing.IsComplete, nothing.Certificates.Count));
        Assert.True(IssuerChain.Build(PkiSamples.RootCaDer, []).IsComplete);
    }

    [Fact]
    public void Pem_HoldsTheCertificateAndItsChain()
    {
        var file = CertificateFileEncoder.Encode(CertificateFileFormat.Pem, Leaf, [PkiSamples.IssuingCaDer]);

        var rest = Encoding.ASCII.GetString(file).AsSpan();
        var certificates = new List<byte[]>();
        while (PemEncoding.TryFind(rest, out var fields))
        {
            Assert.Equal("CERTIFICATE", rest[fields.Label].ToString());
            certificates.Add(Convert.FromBase64String(rest[fields.Base64Data].ToString()));
            rest = rest[fields.Location.End..];
        }

        Assert.Equal([Leaf, PkiSamples.IssuingCaDer], certificates);
    }

    [Fact]
    public void P7b_IsASignedDataOfCertificatesOnly()
    {
        var file = CertificateFileEncoder.Encode(CertificateFileFormat.P7b, Leaf, [PkiSamples.IssuingCaDer, PkiSamples.RootCaDer]);

        var context = new Asn1Tag(TagClass.ContextSpecific, 0, isConstructed: true);
        var contentInfo = new AsnReader(file, AsnEncodingRules.DER).ReadSequence();
        Assert.Equal("1.2.840.113549.1.7.2", contentInfo.ReadObjectIdentifier());
        var signed = contentInfo.ReadSequence(context).ReadSequence();
        Assert.True(signed.TryReadInt32(out var version));
        Assert.Equal(1, version);
        Assert.False(signed.ReadSetOf().HasData);
        Assert.Equal("1.2.840.113549.1.7.1", signed.ReadSequence().ReadObjectIdentifier());
        var certificates = signed.ReadSetOf(context);
        var found = new List<byte[]>();
        while (certificates.HasData)
        {
            found.Add(certificates.ReadEncodedValue().ToArray());
        }

        Assert.False(signed.ReadSetOf().HasData);
        Assert.Equal(3, found.Count);
        Assert.All(new[] { Leaf, PkiSamples.IssuingCaDer, PkiSamples.RootCaDer }, der => Assert.Contains(found, f => f.AsSpan().SequenceEqual(der)));
    }

    [Fact]
    public void Cer_IsTheCertificateOnly_AndTheFormatFollowsTheName()
    {
        Assert.Equal(Leaf, CertificateFileEncoder.Encode(CertificateFileFormat.Cer, Leaf, [PkiSamples.IssuingCaDer]));
        using var loaded = X509CertificateLoader.LoadCertificate(CertificateFileEncoder.Encode(CertificateFileFormat.Cer, Leaf, []));
        Assert.Equal(CertificateFileFormat.P7b, CertificateFileEncoder.FormatOf(@"C:\x\a.P7B"));
        Assert.Equal(CertificateFileFormat.Cer, CertificateFileEncoder.FormatOf("a.cer"));
        Assert.Equal(CertificateFileFormat.Pem, CertificateFileEncoder.FormatOf("a.crt"));
        Assert.Equal(".pem", CertificateFileEncoder.Extension(CertificateFileFormat.Pem));
        Assert.Throws<ArgumentException>(() => CertificateFileEncoder.Encode(CertificateFileFormat.Cer, [], []));
    }
}
