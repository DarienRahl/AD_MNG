using System.Reflection;
using System.Runtime.InteropServices;
using AdMng.Core.Pki.Ca;
using Microsoft.CSharp.RuntimeBinder;

namespace AdMng.CertificateAuthority.Tests;

/// <summary>HRESULT classification and translation of the CA client (docs/dev/p-certificate-services.md 3.3, 3.5).</summary>
public sealed class CaErrorsTests
{
    [Theory]
    [InlineData(unchecked((int)0x80094009), CaErrorKind.RestrictedOfficer)]
    [InlineData(unchecked((int)0x80070005), CaErrorKind.AccessDenied)]
    [InlineData(unchecked((int)0x80094011), CaErrorKind.AccessDenied)]
    [InlineData(unchecked((int)0x80094008), CaErrorKind.AccessDenied)]
    [InlineData(unchecked((int)0x80070721), CaErrorKind.AccessDenied)]
    [InlineData(unchecked((int)0x8009030C), CaErrorKind.AccessDenied)]
    [InlineData(unchecked((int)0x800706BA), CaErrorKind.Unreachable)]
    [InlineData(unchecked((int)0x800706BE), CaErrorKind.Unreachable)]
    [InlineData(unchecked((int)0x800706BF), CaErrorKind.Unreachable)]
    [InlineData(unchecked((int)0x800706D9), CaErrorKind.Unreachable)]
    [InlineData(unchecked((int)0x80010108), CaErrorKind.Unreachable)]
    [InlineData(unchecked((int)0x80080005), CaErrorKind.Unreachable)]
    [InlineData(unchecked((int)0x80094006), CaErrorKind.Unreachable)]
    [InlineData(unchecked((int)0x8001011F), CaErrorKind.Timeout)]
    [InlineData(unchecked((int)0x8007071A), CaErrorKind.Timeout)]
    [InlineData(unchecked((int)0x80040154), CaErrorKind.NotSupported)]
    [InlineData(unchecked((int)0x800401F3), CaErrorKind.NotSupported)]
    [InlineData(unchecked((int)0x80094002), CaErrorKind.NotFound)]
    [InlineData(unchecked((int)0x80070002), CaErrorKind.NotFound)]
    [InlineData(unchecked((int)0x80092004), CaErrorKind.NotFound)]
    [InlineData(unchecked((int)0x80094012), CaErrorKind.TemplateNotAvailable)]
    [InlineData(unchecked((int)0x80094800), CaErrorKind.TemplateNotAvailable)]
    [InlineData(unchecked((int)0x80094801), CaErrorKind.TemplateNotAvailable)]
    [InlineData(unchecked((int)0x80094813), CaErrorKind.TemplateNotAvailable)]
    [InlineData(unchecked((int)0x80094014), CaErrorKind.DeniedByPolicy)]
    [InlineData(unchecked((int)0x80094016), CaErrorKind.DeniedByPolicy)]
    [InlineData(unchecked((int)0x8009480A), CaErrorKind.DeniedByPolicy)]
    [InlineData(unchecked((int)0x80094811), CaErrorKind.DeniedByPolicy)]
    [InlineData(unchecked((int)0x80094003), CaErrorKind.CaError)]
    [InlineData(unchecked((int)0x80070057), CaErrorKind.CaError)]
    [InlineData(0, CaErrorKind.CaError)]
    public void Classify_MapsTheHresult(int hresult, CaErrorKind expected) => Assert.Equal(expected, CaErrors.Classify(hresult));

    [Fact]
    public void TheNamedCodesOfTheContract_AreClassifiedAsTheDesignSays()
    {
        Assert.Equal(CaErrorKind.RestrictedOfficer, CaErrors.Classify(CaStatusCodes.RestrictedOfficer));
        Assert.Equal(CaErrorKind.TemplateNotAvailable, CaErrors.Classify(CaStatusCodes.UnsupportedCertificateType));
        Assert.Equal(CaErrorKind.TemplateNotAvailable, CaErrors.Classify(CaStatusCodes.TemplateDenied));
        Assert.Equal(CaErrorKind.CaError, CaErrors.Classify(CaStatusCodes.BadRequestStatus));
        Assert.Equal(CaErrorKind.AccessDenied, CaErrors.Classify(CaStatusCodes.AccessDenied));
        Assert.Equal(CaErrorKind.Unreachable, CaErrors.Classify(CaStatusCodes.RpcServerUnavailable));
    }

    [Fact]
    public void Translate_KeepsTheCode_WithAValueFreeMessage_AndNoInnerException()
    {
        var com = new COMException(@"CCertRequest::Submit: ca01.contoso.test\Contoso Issuing CA – Łucja Żółć", unchecked((int)0x80094012));

        var translated = CaErrors.Translate(com);

        Assert.Equal(CaErrorKind.TemplateNotAvailable, translated.Kind);
        Assert.Equal(unchecked((int)0x80094012), translated.StatusCode);
        Assert.Equal(CertificateAuthorityException.DefaultMessage(CaErrorKind.TemplateNotAvailable), translated.Message);
        Assert.Null(translated.InnerException);
        Assert.DoesNotContain("contoso", translated.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Łucja", translated.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Translate_AnAccessDenialOfAnOfficerAction_IsNotOfficer_AndOfAnotherCall_AccessDenied()
    {
        var denied = new COMException(null, CaStatusCodes.AccessDenied);

        Assert.Equal(CaErrorKind.NotOfficer, CaErrors.Translate(denied, CaCall.Approve).Kind);
        Assert.Equal(CaErrorKind.NotOfficer, CaErrors.Translate(denied, CaCall.Deny).Kind);
        Assert.Equal(CaErrorKind.NotOfficer, CaErrors.Translate(denied, CaCall.Revoke).Kind);
        Assert.Equal(CaErrorKind.NotOfficer, CaErrors.Translate(denied, CaCall.Unrevoke).Kind);
        Assert.Equal(CaErrorKind.AccessDenied, CaErrors.Translate(denied, CaCall.PublishCrl).Kind);
        Assert.Equal(CaErrorKind.AccessDenied, CaErrors.Translate(denied, CaCall.View).Kind);
        Assert.Equal(CaErrorKind.AccessDenied, CaErrors.Translate(denied).Kind);
        // Role separation is no question of the officer role.
        Assert.Equal(CaErrorKind.AccessDenied, CaErrors.Translate(new COMException(null, unchecked((int)0x80094008)), CaCall.Approve).Kind);
    }

    [Fact]
    public void Translate_RestrictedOfficer_OfAnOfficerAction_IsNotOfficer_AndOfASubmit_TheAgentRestrictions()
    {
        // 0x80094009 of approve, deny, revoke or unrevoke: the certificate manager restrictions refuse this requester.
        var restricted = new COMException(null, CaStatusCodes.RestrictedOfficer);

        foreach (var call in new[] { CaCall.Approve, CaCall.Deny, CaCall.Revoke, CaCall.Unrevoke })
        {
            var translated = CaErrors.Translate(restricted, call);
            Assert.Equal(CaErrorKind.NotOfficer, translated.Kind);
            Assert.Equal(CaStatusCodes.RestrictedOfficer, translated.StatusCode);
        }

        Assert.Equal(CaErrorKind.RestrictedOfficer, CaErrors.Translate(restricted, CaCall.Submit).Kind);
        Assert.Equal(CaErrorKind.RestrictedOfficer, CaErrors.Translate(restricted, CaCall.PublishCrl).Kind);
        Assert.Equal(CaErrorKind.RestrictedOfficer, CaErrors.Translate(restricted).Kind);
        Assert.DoesNotContain("enrollment agent", CertificateAuthorityException.DefaultMessage(CaErrorKind.NotOfficer), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Translate_LooksThroughWrappers_AndPassesItsOwnExceptionsUnchanged()
    {
        var own = new CertificateAuthorityException(CaErrorKind.Timeout) { NotSent = true };

        Assert.Same(own, CaErrors.Translate(own));
        Assert.Same(own, CaErrors.Translate(new AggregateException(own)));
        Assert.Equal(CaErrorKind.Unreachable, CaErrors.Translate(new TargetInvocationException(new COMException(null, CaStatusCodes.RpcServerUnavailable))).Kind);
        Assert.Equal(CaErrorKind.Cancelled, CaErrors.Translate(new OperationCanceledException()).Kind);
        Assert.Equal(CaErrorKind.NotSupported, CaErrors.Translate(new PlatformNotSupportedException()).Kind);
        Assert.Equal(CaErrorKind.CaError, CaErrors.Translate(new RuntimeBinderException("'FakeCertRequest' does not contain 'Submit'")).Kind);
        Assert.Null(CaErrors.Translate(new RuntimeBinderException("x")).StatusCode);
        Assert.Equal(CaErrorKind.CaError, CaErrors.Translate(new FormatException("x")).Kind);
    }

    [Theory]
    [InlineData(unchecked((int)0x80094009), true)]
    [InlineData(unchecked((int)0x8009480A), true)]
    [InlineData(unchecked((int)0x80093100), true)]
    [InlineData(unchecked((int)0x80091000), true)]
    [InlineData(unchecked((int)0x80094FFF), true)]
    [InlineData(unchecked((int)0x80090FFF), false)]
    [InlineData(unchecked((int)0x80095000), false)]
    [InlineData(unchecked((int)0x8009030C), false)]
    [InlineData(unchecked((int)0x800706BA), false)]
    [InlineData(unchecked((int)0x80070005), false)]
    public void IsRequestRefusal_IsTheCasAndTheCryptoRange(int hresult, bool expected) => Assert.Equal(expected, CaErrors.IsRequestRefusal(hresult));
}
