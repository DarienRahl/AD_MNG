namespace AdMng.Core.MailAddresses;

/// <summary>
/// A new address as the operator describes it: <em>local part</em> <c>@</c> <em>domain</em> (docs/dev/p3-mail-addresses.md 3).
/// It holds a domain, so <see cref="ToString"/> counts characters only.
/// </summary>
/// <param name="LocalPartTemplate">
/// A template in the batch editor's syntax (<see cref="Templates.ITemplateEngine"/>) for the local part, e.g.
/// <c>{givenName|nodiacritics|lower}.{sn|nodiacritics|lower}</c>. Empty: the local part of the current primary address is
/// kept (or that of <c>mail</c> without a primary).
/// </param>
/// <param name="Domain">The domain of the address, e.g. <c>contoso.test</c> (a leading <c>@</c> is ignored).</param>
public sealed record MailAddressPattern(string LocalPartTemplate, string Domain)
{
    /// <summary>The template is empty: the local part is the current one.</summary>
    public bool KeepsLocalPart => string.IsNullOrWhiteSpace(LocalPartTemplate);

    /// <summary>The kind of local part; no template and no domain.</summary>
    public override string ToString() => KeepsLocalPart
        ? "MailAddressPattern(local part kept)"
        : $"MailAddressPattern(template of {LocalPartTemplate.Length} characters)";
}
