using AdMng.Core.Messaging;
using AdMng.Watchdog.Testing.Certificates;

namespace AdMng.Mail.Tests;

internal static class MailTestData
{
    public const string PolishSubject = "Hasło do konta łukasz.wiśniewski wygaśnie 5 listopada 2026 – zażółć gęślą jaźń";

    public const string PolishBody = "Dzień dobry Łukasz,\n\nhasło do Twojego konta wygaśnie 5 listopada 2026 (pozostało dni: 10).\nZAŻÓŁĆ GĘŚLĄ JAŹŃ\n";

    public static OutgoingUserMessage Message(string to = "lukasz.wisniewski@contoso.test", string? cc = null, string subject = PolishSubject) => new()
    {
        Id = Guid.NewGuid(),
        From = new MessageAddress("noreply@contoso.test", "Dział IT"),
        To = [new MessageAddress(to, "Łukasz Wiśniewski")],
        Cc = cc is null ? [] : [new MessageAddress(cc, "Pomoc techniczna")],
        ReplyTo = new MessageAddress("helpdesk@contoso.test", "Pomoc techniczna"),
        Subject = subject,
        TextBody = PolishBody,
        HtmlBody = "<!DOCTYPE html><html lang=\"pl\"><body><p>Dzień dobry Łukasz,</p><p>ZAŻÓŁĆ GĘŚLĄ JAŹŃ</p></body></html>",
        Language = MessageLanguage.Polish,
    };

    /// <summary>
    /// STARTTLS required, the pinned test certificate of 127.0.0.1, no authentication, the product's timeout (60 s). No test
    /// here is about the timeout. With 10 s the first TLS connection of the process failed on the Windows runner (four test
    /// projects side by side on four processors, run 46613558397) in the read of the reply to the EHLO after STARTTLS - the
    /// read that also waits for the server to finish its TLS 1.3 handshake (on Windows Schannel's work in LSASS).
    /// </summary>
    public static DirectSmtpOptions Options(int port, SmtpTlsMode tls = SmtpTlsMode.StartTlsRequired, SmtpAuthentication auth = SmtpAuthentication.None) => new()
    {
        Host = "127.0.0.1",
        Port = port,
        Tls = tls,
        Certificate = SmtpCertificateCheck.PinnedSha256,
        PinnedSha256 = TestCertificates.Sha256(TestCertificates.Localhost),
        Authentication = auth,
        UserName = auth == SmtpAuthentication.Basic ? "helpdesk" : null,
        LocalDomain = "admng.contoso.test",
        Timeout = TimeSpan.FromSeconds(60),
    };
}
