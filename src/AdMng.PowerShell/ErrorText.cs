using System.Management.Automation;
using AdMng.PowerShell.Input;

namespace AdMng.PowerShell;

/// <summary>
/// The texts of errors the window writes itself. The place of an error quotes the line of the script it happened in, so it is
/// left out where the script or that line carries a plain-text secret (<see cref="PowerShellHistoryPolicy"/>): the scrollback
/// echoes the line masked, and an error must not show what the echo hid.
/// </summary>
internal static class ErrorText
{
    /// <summary>The text of a terminating error: its message and the place in the script, in the shape the window shows.</summary>
    /// <param name="exception">The error.</param>
    /// <param name="quoteScript">False when the script that ran carries a secret.</param>
    public static string Describe(Exception exception, bool quoteScript)
    {
        ArgumentNullException.ThrowIfNull(exception);
        var record = (exception as IContainsErrorRecord)?.ErrorRecord;
        if (!quoteScript || !MayQuote(record?.InvocationInfo))
        {
            // The message of a parse error quotes the lines itself.
            return exception is ParseException { Errors.Length: > 0 } parse
                ? string.Join("\n", parse.Errors.Select(error => error.Message).Distinct(StringComparer.Ordinal))
                : exception.Message;
        }

        var position = record?.InvocationInfo?.PositionMessage;
        return string.IsNullOrWhiteSpace(position) ? exception.Message : exception.Message + "\n" + position.Trim();
    }

    /// <summary>
    /// Whether the line an error quotes may be shown: it holds no secret. A line that cannot be judged alone (the first line of a
    /// statement that goes on) counts as holding one. The line may be of an earlier run (a function it defined, <c>$Error</c>).
    /// </summary>
    public static bool MayQuote(InvocationInfo? invocation) =>
        invocation?.Line is not { } line || string.IsNullOrWhiteSpace(line) || PowerShellHistoryPolicy.ShouldRemember(line);

    /// <summary>A non-terminating error without its place, on one line as the engine's concise view writes it (<c>Command: message</c>).</summary>
    public static string Message(ErrorRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var message = record.ErrorDetails?.Message is { Length: > 0 } details ? details : record.Exception.Message;
        return record.InvocationInfo?.MyCommand is { CommandType: CommandTypes.Cmdlet or CommandTypes.Function, Name: { Length: > 0 } name }
            ? $"{name}: {message}"
            : message;
    }
}
