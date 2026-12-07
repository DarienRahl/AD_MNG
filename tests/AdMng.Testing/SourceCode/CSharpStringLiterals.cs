using System.Text;

namespace AdMng.Testing.SourceCode;

/// <summary>
/// The string literals of C# source, for the guards that scan the code of a project for a text no string may hold (the old
/// product names of docs/dev/rename-sternik-ad.md, RN-U3 and RN-U4). A small scanner, not a parser: it knows the forms of
/// strings, comments and character literals the repository uses.
/// </summary>
public static class CSharpStringLiterals
{
    /// <summary>
    /// The string literals of C# <paramref name="code"/> with the line each starts on: regular (escapes kept as written), verbatim
    /// (<c>""</c> read as one quote), interpolated (holes kept as text) and raw; comments and character literals are skipped.
    /// </summary>
    public static IEnumerable<(int Line, string Text)> Read(string code)
    {
        var line = 1;
        var i = 0;
        while (i < code.Length)
        {
            var c = code[i];
            var next = i + 1 < code.Length ? code[i + 1] : '\0';
            if (c == '\n')
            {
                line++;
                i++;
            }
            else if (c == '/' && next == '/')
            {
                while (i < code.Length && code[i] != '\n')
                {
                    i++;
                }
            }
            else if (c == '/' && next == '*')
            {
                var end = code.IndexOf("*/", i + 2, StringComparison.Ordinal);
                end = end < 0 ? code.Length : end + 2;
                line += code.AsSpan(i, end - i).Count('\n');
                i = end;
            }
            else if (c == '\'')
            {
                i++;
                while (i < code.Length && code[i] != '\'')
                {
                    i += code[i] == '\\' ? 2 : 1;
                }

                i++;
            }
            else if (c == '"')
            {
                var start = line;
                var verbatim = i > 0 && (code[i - 1] == '@' || (code[i - 1] == '$' && i > 1 && code[i - 2] == '@'));
                var text = new StringBuilder();
                if (code.AsSpan(i).StartsWith("\"\"\""))
                {
                    var quotes = 0;
                    while (i < code.Length && code[i] == '"')
                    {
                        quotes++;
                        i++;
                    }

                    var close = new string('"', quotes);
                    var end = code.IndexOf(close, i, StringComparison.Ordinal);
                    end = end < 0 ? code.Length : end;
                    text.Append(code, i, end - i);
                    i = end + quotes;
                }
                else
                {
                    i++;
                    while (i < code.Length)
                    {
                        if (code[i] == '"' && verbatim && i + 1 < code.Length && code[i + 1] == '"')
                        {
                            text.Append('"');
                            i += 2;
                        }
                        else if (code[i] == '"')
                        {
                            i++;
                            break;
                        }
                        else if (code[i] == '\\' && !verbatim && i + 1 < code.Length)
                        {
                            text.Append(code, i, 2);
                            i += 2;
                        }
                        else
                        {
                            text.Append(code[i]);
                            i++;
                        }
                    }
                }

                line += text.ToString().Count(ch => ch == '\n');
                yield return (start, text.ToString());
            }
            else
            {
                i++;
            }
        }
    }
}
