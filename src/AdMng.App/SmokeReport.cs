using System.IO;
using System.Text;

namespace AdMng.App;

/// <summary>
/// The report file of <c>--smoke-report</c> (docs/dev/microsoft-store.md D8): everything the smoke test prints on its
/// standard output and error also goes into this file, line for line and at once - a packaged run started through
/// <c>IApplicationActivationManager::ActivateApplication</c> has no standard handles, and a run that hangs is ended by
/// <see cref="Environment.Exit(int)"/>, which flushes nothing. An existing file is replaced.
/// </summary>
internal sealed class SmokeReport : IDisposable
{
    private readonly StreamWriter _file;

    private SmokeReport(StreamWriter file) => _file = file;

    /// <summary>Creates (or replaces) the report file.</summary>
    /// <exception cref="IOException">The file cannot be created, for example in a folder that does not exist.</exception>
    /// <exception cref="UnauthorizedAccessException">The file may not be written.</exception>
    public static SmokeReport Open(string path) =>
        new(new StreamWriter(new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite), new UTF8Encoding(false))
        {
            AutoFlush = true,
        });

    /// <summary>A writer that writes to <paramref name="console"/> and to the report file; the writers of one report
    /// write to the file one call at a time.</summary>
    public TextWriter Tee(TextWriter console)
    {
        ArgumentNullException.ThrowIfNull(console);
        return new TeeWriter(console, _file);
    }

    public void Dispose() => _file.Dispose();

    private sealed class TeeWriter(TextWriter console, StreamWriter file) : TextWriter
    {
        public override Encoding Encoding => console.Encoding;

        public override void Write(char value)
        {
            lock (file)
            {
                console.Write(value);
                file.Write(value);
            }
        }

        public override void Write(string? value)
        {
            lock (file)
            {
                console.Write(value);
                file.Write(value);
            }
        }

        public override void Write(char[] buffer, int index, int count)
        {
            lock (file)
            {
                console.Write(buffer, index, count);
                file.Write(buffer, index, count);
            }
        }

        public override void WriteLine(string? value)
        {
            lock (file)
            {
                console.WriteLine(value);
                file.WriteLine(value);
            }
        }

        public override void Flush()
        {
            lock (file)
            {
                console.Flush();
                file.Flush();
            }
        }
    }
}
