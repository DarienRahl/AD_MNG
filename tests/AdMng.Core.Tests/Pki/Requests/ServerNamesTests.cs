using System.Net;
using System.Security.Cryptography.X509Certificates;
using AdMng.Core.Pki.Requests;
using AdMng.Testing.Pki;

namespace AdMng.Core.Tests.Pki.Requests;

/// <summary>Server names, subject and the program's request (docs/dev/p2b-certificate-issuance.md 5).</summary>
public sealed class ServerNamesTests
{
    [Theory]
    [InlineData("www.contoso.test", "www.contoso.test")]
    [InlineData(" WWW.Contoso.TEST. ", "WWW.Contoso.TEST")]
    [InlineData("intranet", "intranet")]
    [InlineData("*.contoso.test", "*.contoso.test")]
    [InlineData("*.apps.contoso.test", "*.apps.contoso.test")]
    [InlineData("Żółć.contoso.test", "xn--kda4b0koi.contoso.test")]
    [InlineData("*.łódź.test", "*.xn--d-uga0v4h.test")]
    [InlineData("web-01.contoso.test", "web-01.contoso.test")]
    public void ADnsName_IsNormalized(string typed, string expected)
    {
        var check = ServerNames.Check(ServerNameKind.Dns, typed);

        Assert.Equal((ServerNameProblem.None, expected), (check.Problem, check.Name?.Value));
    }

    [Theory]
    [InlineData("", ServerNameProblem.Empty)]
    [InlineData("a..test", ServerNameProblem.BadLabel)]
    [InlineData("-a.test", ServerNameProblem.BadLabel)]
    [InlineData("a_b.test", ServerNameProblem.BadCharacters)]
    [InlineData("a b.test", ServerNameProblem.BadCharacters)]
    [InlineData("user@contoso.test", ServerNameProblem.BadCharacters)]
    [InlineData("*", ServerNameProblem.Wildcard)]
    [InlineData("*.test", ServerNameProblem.Wildcard)]
    [InlineData("w*.contoso.test", ServerNameProblem.Wildcard)]
    [InlineData("www.*.contoso.test", ServerNameProblem.Wildcard)]
    [InlineData("10.0.0.1", ServerNameProblem.IsAddress)]
    public void ABadDnsName_IsRefused(string typed, ServerNameProblem problem)
    {
        var check = ServerNames.Check(ServerNameKind.Dns, typed);

        Assert.Equal(problem, check.Problem);
        Assert.Null(check.Name);
    }

    [Fact]
    public void LengthLimits_AreChecked()
    {
        var label = new string('a', 63);

        Assert.Equal(ServerNameProblem.None, ServerNames.Check(ServerNameKind.Dns, label + ".test").Problem);
        Assert.Equal(ServerNameProblem.BadLabel, ServerNames.Check(ServerNameKind.Dns, label + "a.test").Problem);
        Assert.Equal(ServerNameProblem.TooLong, ServerNames.Check(ServerNameKind.Dns, string.Join('.', label, label, label, label)).Problem);
    }

    [Theory]
    [InlineData("10.20.30.40", "10.20.30.40")]
    [InlineData("127.0.0.1", "127.0.0.1")]
    [InlineData("2001:DB8::0001", "2001:db8::1")]
    public void AnAddress_IsCanonical(string typed, string expected) =>
        Assert.Equal(expected, ServerNames.Check(ServerNameKind.IpAddress, typed).Name?.Value);

    [Theory]
    [InlineData("10.1", ServerNameProblem.NotAnAddress)]
    [InlineData("010.0.0.1", ServerNameProblem.NotAnAddress)]
    [InlineData("10.0.0.256", ServerNameProblem.NotAnAddress)]
    [InlineData("www.contoso.test", ServerNameProblem.NotAnAddress)]
    [InlineData("fe80::1%3", ServerNameProblem.NotAnAddress)]
    [InlineData("[::1]", ServerNameProblem.NotAnAddress)]
    [InlineData("0.0.0.0", ServerNameProblem.ReservedAddress)]
    [InlineData("::", ServerNameProblem.ReservedAddress)]
    [InlineData("224.0.0.1", ServerNameProblem.ReservedAddress)]
    [InlineData("255.255.255.255", ServerNameProblem.ReservedAddress)]
    [InlineData("ff02::1", ServerNameProblem.ReservedAddress)]
    public void ABadAddress_IsRefused(string typed, ServerNameProblem problem) =>
        Assert.Equal(problem, ServerNames.Check(ServerNameKind.IpAddress, typed).Problem);

    [Fact]
    public void TheList_NeedsOneName_NoDuplicates_AndAtMostAHundred()
    {
        var one = new ServerName(ServerNameKind.Dns, "www.contoso.test");

        Assert.Equal([new ServerNameIssue(-1, ServerNameProblem.NoName)], ServerNames.CheckAll([]));
        Assert.Empty(ServerNames.CheckAll([one]));
        Assert.Equal([new ServerNameIssue(1, ServerNameProblem.Duplicate)], ServerNames.CheckAll([one, one with { Value = "WWW.contoso.test" }]));
        Assert.Equal([new ServerNameIssue(0, ServerNameProblem.BadCharacters)],
            ServerNames.CheckAll([new ServerName(ServerNameKind.Dns, "żółć.contoso.test")]));
        var many = Enumerable.Range(0, 101).Select(i => new ServerName(ServerNameKind.Dns, $"h{i}.contoso.test")).ToList();
        Assert.Contains(new ServerNameIssue(-1, ServerNameProblem.TooMany), ServerNames.CheckAll(many));
        Assert.Equal(ServerNameKind.IpAddress, ServerNames.KindOf("10.0.0.1"));
        Assert.Equal(ServerNameKind.Dns, ServerNames.KindOf("web01"));
    }

    [Fact]
    public void TheSubject_TakesTheCnFromTheNames_AndChecksItsFields()
    {
        IReadOnlyList<ServerName> names = [new(ServerNameKind.Dns, "www.contoso.test"), new(ServerNameKind.IpAddress, "10.0.0.1")];
        var subject = new ServerSubject { Organization = " Kontoso ", Country = "pl", Locality = "Łódź" };

        Assert.Empty(subject.Check(names));
        Assert.Equal("CN=www.contoso.test, O=Kontoso, L=Łódź, C=PL", subject.Build(names).Name);
        Assert.Equal("10.0.0.1", ServerSubject.Empty.EffectiveCommonName([names[1]]));
        Assert.Equal(
            [new ServerSubjectProblem(ServerSubjectField.CommonName, ServerSubjectProblemKind.TooLong),
                new ServerSubjectProblem(ServerSubjectField.State, ServerSubjectProblemKind.ControlCharacters),
                new ServerSubjectProblem(ServerSubjectField.Country, ServerSubjectProblemKind.CountryNotTwoLetters)],
            new ServerSubject { CommonName = new string('a', 65), State = "a\tb", Country = "POL" }.Check(names));
    }

    [Fact]
    public void TheProgramsRequest_ReadsBack()
    {
        IReadOnlyList<ServerName> names =
        [
            new(ServerNameKind.Dns, "*.apps.contoso.test"),
            new(ServerNameKind.Dns, "xn--kda4b0koi.contoso.test"),
            new(ServerNameKind.IpAddress, "2001:db8::1"),
        ];
        var subject = new ServerSubject { CommonName = "portal.contoso.test", Organization = "Kontoso, Spółka" };

        var der = ServerRequestBuilder.Build(RequestSamples.Key, subject, names);
        var reading = CertificateRequestReader.Read(der);

        Assert.True(reading.IsAccepted, reading.ToString());
        var request = reading.Request!;
        Assert.Equal(["portal.contoso.test"], request.CommonNames);
        Assert.Equal(names.Select(n => n.Value), request.Names.Select(n => n.Value));
        Assert.Equal((RequestKeyAlgorithm.Rsa, 2048), (request.KeyAlgorithm, request.KeySize));
        Assert.Contains("2.5.29.15", request.OtherExtensions);
        Assert.False(request.Template.IsNamed);
        Assert.Empty(request.Purposes);
        var loaded = System.Security.Cryptography.X509Certificates.CertificateRequest.LoadSigningRequest(
            der, System.Security.Cryptography.HashAlgorithmName.SHA256, CertificateRequestLoadOptions.UnsafeLoadCertificateExtensions,
            System.Security.Cryptography.RSASignaturePadding.Pkcs1);
        var usage = new X509KeyUsageExtension(loaded.CertificateExtensions.Single(e => e.Oid!.Value == "2.5.29.15"), critical: true);
        Assert.Equal(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, usage.KeyUsages);
        Assert.Equal(IPAddress.Parse("2001:db8::1").ToString(), request.Names[2].Value);
    }
}
