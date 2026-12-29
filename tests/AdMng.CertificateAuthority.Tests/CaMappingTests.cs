using AdMng.Core.Pki.Ca;

namespace AdMng.CertificateAuthority.Tests;

/// <summary>The column, disposition and time mapping of the CA client (docs/dev/p-certificate-services.md 3.5). Pure.</summary>
public sealed class CaMappingTests
{
    [Theory]
    [InlineData(0, CaSubmitDisposition.Incomplete)]
    [InlineData(1, CaSubmitDisposition.Error)]
    [InlineData(2, CaSubmitDisposition.Denied)]
    [InlineData(3, CaSubmitDisposition.Issued)]
    [InlineData(4, CaSubmitDisposition.IssuedOutOfBand)]
    [InlineData(5, CaSubmitDisposition.UnderSubmission)]
    [InlineData(6, CaSubmitDisposition.Revoked)]
    [InlineData(7, CaSubmitDisposition.Error)]
    [InlineData(-1, CaSubmitDisposition.Error)]
    public void SubmitDisposition_MapsCrDisp(int value, CaSubmitDisposition expected) => Assert.Equal(expected, CaMapping.SubmitDisposition(value));

    [Fact]
    public void Roles_KeepTheAccessBits_AndDropTheRest()
    {
        Assert.Equal(CaRoles.Administrator | CaRoles.Officer | CaRoles.Auditor | CaRoles.Operator | CaRoles.Read | CaRoles.Enroll, CaMapping.Roles(0x30F));
        Assert.Equal(CaRoles.Read, CaMapping.Roles(0x100 | 0x40000));
        Assert.Equal(CaRoles.None, CaMapping.Roles(0));
    }

    [Fact]
    public void SubmitFlags_AreBase64WithTheFormat()
    {
        Assert.Equal(0x301, CaMapping.SubmitFlags(CaRequestFormat.Pkcs7));
        Assert.Equal(0x101, CaMapping.SubmitFlags(CaRequestFormat.Pkcs10));
        Assert.Equal(0x401, CaMapping.SubmitFlags(CaRequestFormat.Cmc));
    }

    [Fact]
    public void AttributeString_JoinsNameValueLines_AndRefusesInjection()
    {
        Assert.Equal(string.Empty, CaMapping.AttributeString([]));
        Assert.Equal(
            "CertificateTemplate:PodpisDokumentów",
            CaMapping.AttributeString([new CaRequestAttribute("CertificateTemplate", "PodpisDokumentów")]));
        Assert.Throws<ArgumentException>(() => CaMapping.AttributeString([new CaRequestAttribute("A:B", "x")]));
        Assert.Throws<ArgumentException>(() => CaMapping.AttributeString([new CaRequestAttribute("A", "x\r\nB:y")]));
        Assert.Throws<ArgumentException>(() => CaMapping.AttributeString([new CaRequestAttribute(" ", "x")]));
    }

    [Fact]
    public void Serials_GoToTheCaLowerCase_AndComeBackUpperCase_WithoutSpaces()
    {
        Assert.Equal("61000000ab", CaMapping.SerialToCa("61 00 00 00 AB"));
        Assert.Equal("61000000AB", CaMapping.HexFromCa("61000000ab"));
        Assert.Equal("ABCDEF0123", CaMapping.HexFromCa("ab cd ef 01 23"));
        Assert.Null(CaMapping.HexFromCa("zz"));
        Assert.Null(CaMapping.HexFromCa(42));
        Assert.Null(CaMapping.HexFromCa(" "));
        Assert.Throws<ArgumentException>(() => CaMapping.SerialToCa("61-00"));
    }

    [Fact]
    public void Times_AreUtc_AndTheOleZeroIsNoTime()
    {
        Assert.Equal(new DateTime(1899, 12, 30), CaMapping.ToCaTime(null));
        Assert.Equal(new DateTime(2026, 12, 20, 12, 30, 0), CaMapping.ToCaTime(new DateTimeOffset(2026, 12, 20, 14, 30, 0, TimeSpan.FromHours(2))));
        Assert.Equal(DateTimeKind.Unspecified, CaMapping.ToCaTime(DateTimeOffset.UtcNow).Kind);

        Assert.Equal(new DateTimeOffset(2026, 12, 1, 8, 30, 0, TimeSpan.Zero), CaMapping.FromCaTime(new DateTime(2026, 12, 1, 8, 30, 0)));
        Assert.Equal(new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero), CaMapping.FromCaTime(new DateTime(2026, 12, 1).ToOADate()));
        Assert.Null(CaMapping.FromCaTime(new DateTime(1899, 12, 30)));
        Assert.Null(CaMapping.FromCaTime(0.0));
        Assert.Null(CaMapping.FromCaTime(null));
        Assert.Null(CaMapping.FromCaTime(DBNull.Value));
        Assert.Null(CaMapping.FromCaTime("2026-12-01"));
    }

    [Fact]
    public void Base64_ReadsWrappedText_AndKeepsAnOddLength()
    {
        byte[] der = [.. Enumerable.Range(0, 99).Select(i => (byte)i)];

        Assert.Equal(der, CaMapping.Base64(Convert.ToBase64String(der, Base64FormattingOptions.InsertLineBreaks)));
        Assert.Equal(der, CaMapping.Base64(der));
        Assert.Null(CaMapping.Base64("not base64!"));
        Assert.Null(CaMapping.Base64(string.Empty));
        Assert.Null(CaMapping.Base64(null));
    }

    [Fact]
    public void RevocationReason_TakesTheRfcReasons_AndNothingElse()
    {
        Assert.Equal(0, CaMapping.RevocationReason(CaRevocationReason.Unspecified));
        Assert.Equal(4, CaMapping.RevocationReason(CaRevocationReason.Superseded));
        Assert.Equal(6, CaMapping.RevocationReason(CaRevocationReason.CertificateHold));
        Assert.Equal(10, CaMapping.RevocationReason(CaRevocationReason.AaCompromise));
        Assert.Throws<ArgumentOutOfRangeException>(() => CaMapping.RevocationReason((CaRevocationReason)7));
        Assert.Throws<ArgumentOutOfRangeException>(() => CaMapping.RevocationReason((CaRevocationReason)(-1)));
    }

    [Fact]
    public void Columns_AreTheViewColumns_AndTheRawCertificateOnlyOnRequest()
    {
        Assert.Equal(CaColumns.ViewColumns, CaMapping.Columns(new CaViewQuery(CaView.Issued)));
        Assert.Equal([.. CaColumns.ViewColumns, CaColumns.RawCertificate], CaMapping.Columns(new CaViewQuery(null) { IncludeCertificate = true }));
        Assert.Equal(0x1, CaMapping.ValueFlags(CaColumns.RawCertificate));
        Assert.Equal(0x2, CaMapping.ValueFlags(CaColumns.NotAfter));
    }

    [Theory]
    [InlineData(CaView.Issued, 20)]
    [InlineData(CaView.Pending, 9)]
    [InlineData(CaView.Revoked, 21)]
    public void Restrictions_OfASingleDispositionView_AreEqual(CaView view, int disposition)
    {
        var restriction = Assert.Single(CaMapping.Restrictions(new CaViewQuery(view)));

        Assert.Equal(new CaRestriction(CaColumns.Disposition, 0x1, disposition), restriction);
    }

    [Fact]
    public void Restrictions_OfTheFailedView_AreARange_AndNoViewHasNone()
    {
        Assert.Equal(
            [new CaRestriction(CaColumns.Disposition, 0x8, 30), new CaRestriction(CaColumns.Disposition, 0x4, 31)],
            CaMapping.Restrictions(new CaViewQuery(CaView.Failed)));
        Assert.Empty(CaMapping.Restrictions(new CaViewQuery(null)));
    }

    [Fact]
    public void Row_NeedsAnIdAndADisposition_AndKeepsTheRevocationOnlyForARevokedRow()
    {
        var revokedAt = new DateTime(2026, 12, 15, 11, 0, 0);
        var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            [CaColumns.RequestId] = 7,
            [CaColumns.Disposition] = 21,
            [CaColumns.RevokedWhen] = revokedAt,
            [CaColumns.RevokedEffectiveWhen] = revokedAt,
            [CaColumns.RevokedReason] = 6,
            [CaColumns.StatusCode] = unchecked((int)0x80094009),
            [CaColumns.SerialNumber] = "61aa",
            [CaColumns.CertificateHash] = DBNull.Value,
            [CaColumns.CommonName] = string.Empty,
        };

        var revoked = CaMapping.Row(values)!;
        values[CaColumns.Disposition] = 20;
        var issued = CaMapping.Row(values)!;

        Assert.Equal(CaRevocationReason.CertificateHold, revoked.RevokedReason);
        Assert.Equal(new DateTimeOffset(revokedAt, TimeSpan.Zero), revoked.RevokedWhen);
        Assert.Equal(CaStatusCodes.RestrictedOfficer, revoked.StatusCode);
        Assert.Equal("61AA", revoked.SerialNumber);
        Assert.Null(revoked.CertificateHash);
        Assert.Null(revoked.CommonName);
        Assert.Null(issued.RevokedReason);
        Assert.Null(issued.RevokedWhen);
        Assert.Null(issued.RevokedEffectiveWhen);
        Assert.Null(CaMapping.Row(new Dictionary<string, object?> { [CaColumns.RequestId] = 7 }));
        Assert.Null(CaMapping.Row(new Dictionary<string, object?> { [CaColumns.Disposition] = 20 }));
    }
}
