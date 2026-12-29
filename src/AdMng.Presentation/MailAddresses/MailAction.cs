namespace AdMng.Presentation.MailAddresses;

/// <summary>What the mail addresses window does to the chosen recipients (docs/dev/p3-mail-addresses.md 9).</summary>
public enum MailAction
{
    /// <summary>Adds <c>smtp:local@domain</c>.</summary>
    AddAlias,

    /// <summary>Makes <c>local@domain</c> the primary SMTP address and <c>mail</c>.</summary>
    SetPrimary,

    /// <summary>Removes the aliases of a domain.</summary>
    RemoveDomain,

    /// <summary>Sets <c>mail</c> to the primary SMTP address.</summary>
    AlignMail,

    /// <summary>Hides from the address lists (<c>msExchHideFromAddressLists</c> = TRUE).</summary>
    Hide,

    /// <summary>Shows in the address lists again (clears <c>msExchHideFromAddressLists</c>).</summary>
    Show,
}

/// <summary>The steps of the mail addresses window.</summary>
public enum MailAddressesStep
{
    /// <summary>The recipients and what to do with them.</summary>
    Details,

    /// <summary>The change plan: preview, execution, results and undo.</summary>
    Preview,
}

/// <summary>A domain to pick: the recipients with an address in it, and those of the forest's suffixes.</summary>
/// <param name="Domain">The domain, what the operator may also type.</param>
/// <param name="Recipients">The recipients with an SMTP address or <c>mail</c> in the domain.</param>
/// <param name="Label">The localized text of the list.</param>
public sealed record MailDomainChoice(string Domain, int Recipients, string Label)
{
    /// <summary>A count; no domain.</summary>
    public override string ToString() => $"MailDomainChoice({Recipients} recipients)";
}
