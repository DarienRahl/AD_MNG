namespace AdMng.Core.Templates;

/// <summary>A text that a template renders as it is.</summary>
public static class TemplateLiteral
{
    /// <summary>
    /// <paramref name="text"/> as a template literal: <c>{</c> and <c>}</c> are doubled (see <see cref="ITemplateEngine"/>), so
    /// a value typed by the operator is never read as a token. Used where an operation renders templates
    /// (<see cref="Batch.AddValuesOperation"/>, <see cref="Batch.RenameOperation"/>).
    /// </summary>
    public static string Escape(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Replace("{", "{{", StringComparison.Ordinal).Replace("}", "}}", StringComparison.Ordinal);
    }

    /// <summary>
    /// The text that a template literal renders: the reverse of <see cref="Escape"/>, for a check that compares the values of an
    /// operation without planning it. A template with a token is returned with its single braces.
    /// </summary>
    public static string Unescape(string template)
    {
        ArgumentNullException.ThrowIfNull(template);
        return template.Replace("{{", "{", StringComparison.Ordinal).Replace("}}", "}", StringComparison.Ordinal);
    }
}
