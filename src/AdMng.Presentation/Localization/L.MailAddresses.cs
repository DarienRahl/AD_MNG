using AdMng.Core.MailAddresses;

namespace AdMng.Presentation.Localization;

public static partial class L
{
    /// <summary>
    /// The mail addresses window (docs/dev/p3-mail-addresses.md 9). The findings of its plans are <c>Issue.&lt;code&gt;</c> for
    /// <see cref="MailIssueCodes"/>.
    /// </summary>
    public static class MailAddresses
    {
        /// <summary><em>Adresy e-mail</em>: the window.</summary>
        public const string Title = "MailAddresses.Title";

        public const string Reading = "MailAddresses.Reading";

        /// <summary><em>Odczytywanie odbiorców: {0}…</em> – {0} the number read so far.</summary>
        public const string ReadingCount = "MailAddresses.ReadingCount";

        /// <summary><em>Odczytywanie odbiorców: {0}…</em> – {0} "12 z 40".</summary>
        public const string ReadingProgress = "MailAddresses.ReadingProgress";

        public const string ReadStopped = "MailAddresses.ReadStopped";

        /// <summary>The lead of why the recipients could not be read.</summary>
        public const string ReadFailed = "MailAddresses.ReadFailed";

        public const string ReadAgain = "MailAddresses.ReadAgain";

        /// <summary><em>Odbiorcy: {0}.</em></summary>
        public const string Recipients = "MailAddresses.Recipients";

        /// <summary><em>Odznaczone: {0}.</em></summary>
        public const string LeftOut = "MailAddresses.LeftOut";

        /// <summary><em>Pominięte (inny typ lub brak obiektu): {0}.</em></summary>
        public const string NotIncluded = "MailAddresses.NotIncluded";

        public const string WithoutAddress = "MailAddresses.WithoutAddress";
        public const string WithoutPrimary = "MailAddresses.WithoutPrimary";
        public const string SeveralPrimaries = "MailAddresses.SeveralPrimaries";
        public const string MailDiffers = "MailAddresses.MailDiffers";

        // What a row's addresses are inconsistent in (MailFindings).
        public const string FindingNoAddress = "MailAddresses.Finding.NoAddress";
        public const string FindingNoPrimary = "MailAddresses.Finding.NoPrimary";
        public const string FindingSeveralPrimaries = "MailAddresses.Finding.SeveralPrimaries";
        public const string FindingMailDiffers = "MailAddresses.Finding.MailDiffers";

        // The actions (MailAction).
        public const string ActionAddAlias = "MailAddresses.Action.AddAlias";
        public const string ActionSetPrimary = "MailAddresses.Action.SetPrimary";
        public const string ActionRemoveDomain = "MailAddresses.Action.RemoveDomain";
        public const string ActionAlignMail = "MailAddresses.Action.AlignMail";
        public const string ActionHide = "MailAddresses.Action.Hide";
        public const string ActionShow = "MailAddresses.Action.Show";

        /// <summary><em>{0} ({1})</em> – a domain and the number of recipients with an address in it.</summary>
        public const string DomainChoice = "MailAddresses.DomainChoice";

        public const string DomainRequired = "MailAddresses.DomainRequired";

        /// <summary>– {0} the typed text.</summary>
        public const string DomainInvalid = "MailAddresses.DomainInvalid";

        public const string ScopeConnecting = "MailAddresses.Scope.Connecting";
        public const string ScopeDomain = "MailAddresses.Scope.Domain";
        public const string ScopeForestSingleDomain = "MailAddresses.Scope.ForestSingleDomain";

        /// <summary>– {0} the domain controller.</summary>
        public const string ScopeForest = "MailAddresses.Scope.Forest";

        /// <summary>What Exchange and a hybrid may do with the addresses written here.</summary>
        public const string ExchangeNote = "MailAddresses.ExchangeNote";

        /// <summary><em>Odbiorcy objęci zasadą adresów e-mail: {0}.</em></summary>
        public const string UnderPolicy = "MailAddresses.UnderPolicy";

        /// <summary><em>Odbiorcy z błędami zostaną bez zmian: {0}.</em></summary>
        public const string ErrorsNote = "MailAddresses.ErrorsNote";

        public const string Checking = "MailAddresses.Checking";

        /// <summary>– {0} "12 z 40".</summary>
        public const string CheckingProgress = "MailAddresses.CheckingProgress";

        public const string CheckStopped = "MailAddresses.CheckStopped";

        /// <summary>The lead of why the changes could not be checked.</summary>
        public const string CheckFailed = "MailAddresses.CheckFailed";

        public const string NothingToChange = "MailAddresses.NothingToChange";

        // The commands of the shell (object.mailAddresses, object.memberMailAddresses) and what their menus say.
        public const string Command = "MailAddresses.Command";
        public const string MembersCommand = "MailAddresses.MembersCommand";
        public const string MembersMenuCommand = "MailAddresses.MembersMenuCommand";

        /// <summary>– {0} the number of rows of a virtual list that were still loading.</summary>
        public const string SkippedLoading = "MailAddresses.SkippedLoading";

        // The window (MailAddressesWindow).
        public const string ViewSectionAction = "MailAddresses.View.SectionAction";
        public const string ViewSectionRecipients = "MailAddresses.View.SectionRecipients";
        public const string ViewAction = "MailAddresses.View.Action";
        public const string ViewDomain = "MailAddresses.View.Domain";
        public const string ViewLocalPart = "MailAddresses.View.LocalPart";

        /// <summary>Read as a composite format string (the braces of the pattern are doubled in the resources).</summary>
        public const string ViewLocalPartHint = "MailAddresses.View.LocalPartHint";

        public const string ViewKeepOld = "MailAddresses.View.KeepOld";
        public const string ViewNoRecipients = "MailAddresses.View.NoRecipients";

        // The columns of the recipients and what the last one says.
        public const string ColumnInclude = "MailAddresses.Column.Include";
        public const string ColumnPrimary = "MailAddresses.Column.Primary";
        public const string ColumnMail = "MailAddresses.Column.Mail";
        public const string ColumnAliases = "MailAddresses.Column.Aliases";
        public const string ColumnKind = "MailAddresses.Column.Kind";
        public const string ColumnFindings = "MailAddresses.Column.Findings";
        public const string ColumnExchange = "MailAddresses.Column.Exchange";
        public const string MarkHidden = "MailAddresses.Mark.Hidden";
        public const string MarkPolicy = "MailAddresses.Mark.Policy";

        // The titles of the change ({0} the domain).
        public const string TitleAddAlias = "MailAddresses.ChangeTitle.AddAlias";
        public const string TitleSetPrimary = "MailAddresses.ChangeTitle.SetPrimary";
        public const string TitleRemoveDomain = "MailAddresses.ChangeTitle.RemoveDomain";
        public const string TitleAlignMail = "MailAddresses.ChangeTitle.AlignMail";
        public const string TitleHide = "MailAddresses.ChangeTitle.Hide";
        public const string TitleShow = "MailAddresses.ChangeTitle.Show";
    }
}
