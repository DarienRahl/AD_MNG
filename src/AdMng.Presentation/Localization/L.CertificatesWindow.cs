using AdMng.Presentation.Pki.Certificates;

namespace AdMng.Presentation.Localization;

public static partial class L
{
    /// <summary>
    /// The <i>Certyfikaty</i> window of P2a + P4a (docs/dev/p-certificate-services.md 3.4): its title, the names of its pages, the
    /// commands that open it (the palette, the <i>Narzędzia</i> menu and <i>Wystaw certyfikaty…</i> of users, groups and OUs), the
    /// reminder its close question gives, and the texts of the five settings of the <i>Certyfikaty</i> section. Dynamic families
    /// (<see cref="AllKeys"/>): <c>CertWindow.Page.&lt;PkiPageKind&gt;</c> and <c>CertWindow.Command.&lt;PkiPageKind&gt;</c> of the pages
    /// the window adds (<see cref="NewPages"/>; the four P1 pages keep the commands of <see cref="Pki"/> and
    /// <see cref="PkiTemplates"/>) and <c>CertWindow.Description.&lt;PkiPageKind&gt;</c> of every page; the texts of the page
    /// <i>Start</i>.
    /// </summary>
    public static class CertificatesWindow
    {
        /// <summary>The window's title.</summary>
        public const string Title = "CertWindow.Title";

        /// <summary><i>Wystaw certyfikaty…</i> of users, groups, OUs and a multi-selection (<c>object.issueCertificates</c>).</summary>
        public const string IssueForObjectsCommand = "CertWindow.Command.IssueForObjects";

        /// <summary>Why <i>Wystaw certyfikaty…</i> is disabled (no user, group or OU selected).</summary>
        public const string IssueForObjectsDisabled = "CertWindow.Command.IssueForObjectsDisabled";

        /// <summary>Why the window's commands are disabled in a host without the window (between the waves, view-model hosts).</summary>
        public const string Unavailable = "CertWindow.Unavailable";

        /// <summary>The close question of the <i>Certyfikaty</i> window (a reminder: nothing is lost).</summary>
        public const string CloseTitle = "CertWindow.Close.Title";

        /// <summary>The reminder of the window's close question (closing keeps the rows, passwords and keys of the connection).</summary>
        public const string CloseReminder = "CertWindow.Close.Reminder";

        /// <summary>The question that ends the window's reminder.</summary>
        public const string CloseConfirm = "CertWindow.Close.Confirm";

        /// <summary>The settings card of a folder that was not chosen yet (the wizard asks at the first run).</summary>
        public const string SettingsKeyFileRootNone = "CertWindow.Settings.KeyFileRootNone";

        /// <summary>The settings card of a template that was not used yet.</summary>
        public const string SettingsSigningTemplateNone = "CertWindow.Settings.SigningTemplateNone";

        /// <summary>The settings card of an agent certificate that was not chosen yet (chosen automatically when possible).</summary>
        public const string SettingsAgentNone = "CertWindow.Settings.AgentNone";

        /// <summary>{0} = the thumbprint of the remembered agent certificate.</summary>
        public const string SettingsAgentThumbprint = "CertWindow.Settings.AgentThumbprint";

        /// <summary><i>Zapomnij</i>: forgets the remembered agent certificate (the next run chooses again).</summary>
        public const string SettingsForgetAgent = "CertWindow.Settings.ForgetAgent";

        /// <summary>What the five settings mean (the section's hint).</summary>
        public const string SettingsHint = "CertWindow.Settings.Hint";

        /// <summary>{0} = the domain of the window's connection.</summary>
        public const string TitleDomain = "CertWindow.TitleDomain";

        /// <summary>The sentence of a page that was stopped; {0} = what was read, {1} = the label of its refresh.</summary>
        public const string PageStopped = "CertWindow.Status.PageStopped";

        /// <summary><i>Start</i>: the heading of the certification authorities.</summary>
        public const string StartAuthorities = "CertWindow.Start.Authorities";

        /// <summary><i>Start</i>: the forest has no enterprise CA.</summary>
        public const string StartNoAuthorities = "CertWindow.Start.NoAuthorities";

        /// <summary>{0} = the operator's roles on a CA, joined.</summary>
        public const string StartRoles = "CertWindow.Start.Roles";

        /// <summary>The operator has no role on a CA.</summary>
        public const string StartNoRoles = "CertWindow.Start.NoRoles";

        /// <summary>{0} = why the roles could not be read.</summary>
        public const string StartRolesFailed = "CertWindow.Start.RolesFailed";

        /// <summary>{0} = whether the CA can be reached from this window (a <c>CertCa.ClientState.*</c> text).</summary>
        public const string StartReach = "CertWindow.Start.Reach";

        /// <summary>{0} = the pending requests of a CA.</summary>
        public const string StartPending = "CertWindow.Start.Pending";

        /// <summary>{0} = the expiry threshold in days: the heading of the expiring certificates.</summary>
        public const string StartExpiring = "CertWindow.Start.Expiring";

        /// <summary>A source of the expiring certificates that was not read yet.</summary>
        public const string StartNotRead = "CertWindow.Start.NotRead";

        /// <summary><i>Start</i>: the heading of the agent certificates.</summary>
        public const string StartAgent = "CertWindow.Start.Agent";

        /// <summary>No agent certificate in the operator's stores.</summary>
        public const string StartAgentNone = "CertWindow.Start.AgentNone";

        /// <summary>The host cannot read the operator's agent certificates.</summary>
        public const string StartAgentUnavailable = "CertWindow.Start.AgentUnavailable";

        /// <summary>{0} = the agent certificate's name, {1} = its end date, {2} = the days left.</summary>
        public const string StartAgentRow = "CertWindow.Start.AgentRow";

        /// <summary>The agent certificate the wizard chooses by itself.</summary>
        public const string StartAgentChosen = "CertWindow.Start.AgentChosen";

        /// <summary>{0} = the enterprise CAs, {1} = the pending requests (the page's summary).</summary>
        public const string StartSummary = "CertWindow.Start.Summary";

        /// <summary>The pages the window adds to the four P1 documents (they have commands of their own).</summary>
        public static IReadOnlyList<PkiPageKind> NewPages { get; } =
        [
            PkiPageKind.Start, PkiPageKind.InDirectory, PkiPageKind.InFolder, PkiPageKind.CaDatabase, PkiPageKind.Issue,
            PkiPageKind.SigFromPfx, PkiPageKind.Checks, PkiPageKind.Request,
        ];

        /// <summary><c>CertWindow.Page.&lt;PkiPageKind&gt;</c>: the name of a page in the window's page list.</summary>
        public static string PageKey(PkiPageKind kind) => "CertWindow.Page." + kind;

        /// <summary><c>CertWindow.Command.&lt;PkiPageKind&gt;</c>: the palette and menu text of a page of <see cref="NewPages"/>.</summary>
        public static string CommandKey(PkiPageKind kind) => "CertWindow.Command." + kind;

        /// <summary><c>CertWindow.Description.&lt;PkiPageKind&gt;</c>: the one sentence of a page's header (every page).</summary>
        public static string DescriptionKey(PkiPageKind kind) => "CertWindow.Description." + kind;

        /// <summary>Every key of the dynamic families (the localization tests check both languages).</summary>
        public static IEnumerable<string> AllKeys() =>
        [
            .. Enum.GetValues<PkiPageKind>().Select(PageKey),
            .. NewPages.Select(CommandKey),
            .. Enum.GetValues<PkiPageKind>().Select(DescriptionKey),
        ];
    }
}
