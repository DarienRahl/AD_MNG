namespace AdMng.Presentation.Localization;

public static partial class L
{
    /// <summary>The Exchange attributes of a recipient on its property sheet (docs/dev/p3-exchange-attributes.md 3).</summary>
    public static class ExchangeAttributes
    {
        public const string SectionExchange = "ExchangeAttributes.Section.Exchange";
        public const string SectionCustom = "ExchangeAttributes.Section.Custom";

        /// <summary>The warning that an email address policy may overwrite the addresses.</summary>
        public const string PolicyNote = "ExchangeAttributes.PolicyNote";

        public const string NicknameRefused = "ExchangeAttributes.NicknameRefused";
        public const string TargetAddressRefused = "ExchangeAttributes.TargetAddressRefused";

        /// <summary>Why <c>targetAddress</c> of an account with a mailbox is read-only.</summary>
        public const string TargetAddressLocked = "ExchangeAttributes.TargetAddressLocked";
    }
}
