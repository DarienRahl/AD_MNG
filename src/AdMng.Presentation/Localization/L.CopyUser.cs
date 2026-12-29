using AdMng.Core.Batch.Copying;

namespace AdMng.Presentation.Localization;

public static partial class L
{
    /// <summary>
    /// "Copy user" (docs/dev/p3-copy-user.md 7): the window's own texts. The findings are <c>Issue.&lt;code&gt;</c> for
    /// <see cref="UserCopyIssueCodes"/>; <em>Not copied</em> says <see cref="SkipReason"/>.
    /// </summary>
    public static class CopyUser
    {
        /// <summary><em>Kopiuj użytkownika…</em>: the command in the palette.</summary>
        public const string Command = "CopyUser.Command";

        /// <summary><em>Kopiuj…</em>: the same command in the menus (the menu of a user says what it copies).</summary>
        public const string MenuCommand = "CopyUser.MenuCommand";

        /// <summary><em>Kopiuj użytkownika</em> (the window before the template is read).</summary>
        public const string Title = "CopyUser.Title";

        /// <summary><em>Kopiuj użytkownika: {0}</em> – {0} the template's name.</summary>
        public const string WindowTitle = "CopyUser.WindowTitle";

        public const string Reading = "CopyUser.Reading";
        public const string ReadFailed = "CopyUser.ReadFailed";
        public const string ReadStopped = "CopyUser.ReadStopped";

        /// <summary><em>Konta „{0}” nie można skopiować</em> – {0} its name.</summary>
        public const string CannotCopy = "CopyUser.CannotCopy";

        /// <summary><em>Konto „{0}”: kopiowane atrybuty: {1}, grupy: {2}.</em></summary>
        public const string Summary = "CopyUser.Summary";

        public const string Checking = "CopyUser.Checking";
        public const string CheckFailed = "CopyUser.CheckFailed";
        public const string CheckStopped = "CopyUser.CheckStopped";

        /// <summary><em>Nie utworzono konta</em> (the lead of why).</summary>
        public const string NotCreated = "CopyUser.NotCreated";

        public const string NameRequired = "CopyUser.NameRequired";
        public const string PasswordRequired = "CopyUser.PasswordRequired";

        /// <summary><em>Utwórz użytkownika „{0}” (kopia konta „{1}”)</em> – the title of the change.</summary>
        public const string ChangeTitle = "CopyUser.ChangeTitle";

        /// <summary><em>Profil nazewnictwa „{0}” wymaga kolumn arkusza. Użyto profilu „{1}”.</em></summary>
        public const string ProfileNeedsColumns = "CopyUser.ProfileNeedsColumns";

        /// <summary><em>{0}: nowe konto dostaje ten sam folder co wzorzec.</em> – {0} the attribute's name.</summary>
        public const string SameFolder = "CopyUser.SameFolder";

        /// <summary>The close question – {0} the created account's name.</summary>
        public const string DiscardPassword = "CopyUser.DiscardPassword";

        public const string GeneratedNote = "CopyUser.GeneratedNote";

        public const string PrimaryGroupAlways = "CopyUser.PrimaryGroupAlways";

        /// <summary><em>Grupa podstawowa; konto zostanie usunięte z grupy {0}.</em></summary>
        public const string PrimaryGroupSet = "CopyUser.PrimaryGroupSet";

        /// <summary><em>Grupa podstawowa; konto pozostaje w grupie {0}.</em></summary>
        public const string PrimaryGroupSetMember = "CopyUser.PrimaryGroupSetMember";

        /// <summary><em>Niezaznaczona: grupą podstawową pozostaje {0}.</em></summary>
        public const string PrimaryGroupUnchecked = "CopyUser.PrimaryGroupUnchecked";

        public const string PrivilegedGroup = "CopyUser.PrivilegedGroup";

        /// <summary>The key of why a marked attribute is not copied.</summary>
        public static string SkipReason(UserCopySkipReason reason) => "CopyUser.Skip." + reason;
    }
}
