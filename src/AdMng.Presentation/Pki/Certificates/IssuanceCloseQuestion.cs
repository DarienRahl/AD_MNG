using AdMng.Core.Pki.Issuance;
using AdMng.Presentation.Localization;

namespace AdMng.Presentation.Pki.Certificates;

/// <summary>Who asks the close question of the issuance state (docs/dev/p-certificate-services.md 3.4).</summary>
public enum IssuanceCloseReason
{
    /// <summary>The shell's <i>Rozłącz</i>: the session is cleared after the answer (offers <i>Odrzuć te żądania</i>).</summary>
    Disconnect,

    /// <summary>The connection window closes: the session is cleared after the answer (offers <i>Odrzuć te żądania</i>).</summary>
    CloseConnectionWindow,

    /// <summary>The <i>Certyfikaty</i> window closes: a reminder only – nothing is cleared, the window opened again shows everything.</summary>
    CloseCertificatesWindow,
}

/// <summary>
/// The text of C's close question (3.4, 3.12): what would be lost – passwords neither shown nor copied, the keys of pending
/// requests, of requests the CA issued whose certificates did not come back (they cannot be denied – they are revoked once fetched),
/// and of issued certificates whose files were not written – and what closing does. Pure over the session's state and the
/// localizer; <see cref="IssuanceSession.ConfirmCloseAsync"/> shows it.
/// </summary>
public static class IssuanceCloseQuestion
{
    /// <summary>The title and the message of the question for <paramref name="reason"/>.</summary>
    public static (string Title, string Message) Compose(ILocalizer localizer, IIssuanceSession session, IssuanceCloseReason reason)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(session);
        var lines = new List<string>();
        var passwords = session is IssuanceSession own
            ? own.UnhandedPasswordCount
            : session.Outcomes.Count(o => o.Password is { IsCleared: false } && !session.IsHandedOut(o));
        var pending = session.Pending;
        var waiting = pending.Count(p => !p.IssuedNotRetrieved);
        var issued = pending.Count(p => p.IssuedNotRetrieved);
        var filesNotWritten = session.Outcomes.Count(o => o.Status == IssuanceStatus.FilesNotWritten && o.HeldKey is { IsDisposed: false });
        if (reason == IssuanceCloseReason.CloseCertificatesWindow)
        {
            lines.Add(localizer[L.CertificatesWindow.CloseReminder]);
        }

        if (passwords > 0)
        {
            lines.Add(localizer.Format(L.CertificatesIssue.CloseUnhandedPasswords, passwords));
        }

        if (waiting > 0)
        {
            lines.Add(localizer.Format(L.CertificatesIssue.ClosePending, waiting));
        }

        if (issued > 0)
        {
            lines.Add(localizer.Format(L.CertificatesIssue.CloseIssuedNotRetrieved, issued));
        }

        if (filesNotWritten > 0)
        {
            lines.Add(localizer.Format(L.CertificatesIssue.CloseFilesNotWritten, filesNotWritten));
        }

        var (title, confirm) = reason switch
        {
            IssuanceCloseReason.Disconnect => (localizer[L.Commands.Disconnect], localizer[L.CertificatesIssue.CloseConfirmDisconnect]),
            IssuanceCloseReason.CloseConnectionWindow => (localizer[L.CertificatesIssue.CloseConnectionTitle], localizer[L.CertificatesIssue.CloseConfirmConnection]),
            _ => (localizer[L.CertificatesWindow.CloseTitle], localizer[L.CertificatesWindow.CloseConfirm]),
        };
        lines.Add(confirm);
        return (title, string.Join(Environment.NewLine + Environment.NewLine, lines));
    }
}
