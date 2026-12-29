namespace AdMng.Core.Pki.Requests;

/// <summary>
/// The validation codes of the certificate request plans (docs/dev/p2b-certificate-issuance.md 3–6); the UI shows
/// <c>Issue.&lt;code&gt;</c>. Arguments as documented; never a secret or a name. The CA state and role codes are
/// <see cref="Ca.CaIssueCodes"/>, the password and 3DES codes <see cref="Issuance.KeyFileIssueCodes"/>.
/// </summary>
public static class RequestIssueCodes
{
    public const string TooLarge = "RequestTooLarge";
    public const string Unreadable = "RequestUnreadable";
    public const string NotPkcs10 = "RequestNotPkcs10";
    public const string BadSignature = "RequestBadSignature";
    public const string UnsupportedKey = "RequestUnsupportedKey";
    public const string KeyTooSmall = "RequestKeyTooSmall";
    public const string ClaimsUserIdentity = "RequestClaimsUserIdentity";
    public const string ValuesInAttributes = "RequestValuesInAttributes";
    public const string CertificationAuthority = "RequestCertificationAuthority";
    public const string NoName = "RequestNoName";
    public const string DomainName = "RequestDomainName";

    public const string TemplateNamesFromDirectory = "RequestTemplateNamesFromDirectory";
    public const string TemplateAllowsSignIn = "RequestTemplateAllowsSignIn";
    public const string TemplateCertificationAuthority = "RequestTemplateCertificationAuthority";
    public const string TemplateAuthorizedSignatures = "RequestTemplateAuthorizedSignatures";
    public const string TemplateKeyAlgorithm = "RequestTemplateKeyAlgorithm";

    /// <summary>{0}: the template's minimum key size.</summary>
    public const string TemplateKeyTooSmall = "RequestTemplateKeyTooSmall";

    public const string TemplateOtherTemplateNamed = "RequestTemplateOtherTemplate";
    public const string TemplateApplicationPoliciesOnVersion1 = "RequestTemplateApplicationPoliciesVersion1";
    public const string TemplateNotServer = "RequestTemplateNotServer";
    public const string TemplateManagerApproval = "RequestTemplateManagerApproval";
    public const string TemplateKeyNotExportable = "RequestTemplateKeyNotExportable";

    /// <summary>The chosen CA does not publish the template.</summary>
    public const string TemplateNotPublished = "RequestTemplateNotPublished";

    /// <summary>Server kind: names refused ({0}: how many).</summary>
    public const string NamesInvalid = "RequestNamesInvalid";

    /// <summary>Server kind: no DNS name or address.</summary>
    public const string NoServerName = "RequestNoServerName";

    /// <summary>Server kind: a subject field ({0}: <c>CN</c>, <c>O</c>, <c>OU</c>, <c>L</c>, <c>S</c> or <c>C</c>).</summary>
    public const string SubjectInvalid = "RequestSubjectInvalid";

    /// <summary>Server kind: no <c>.pfx</c> file chosen.</summary>
    public const string NoPfxFile = "RequestNoPfxFile";

    /// <summary>Server kind: the <c>.pfx</c> path is relative or names no file.</summary>
    public const string PfxPathNotFull = "RequestPfxPathNotFull";

    /// <summary>Server kind: the file name cannot be used ({0}: the <c>KeyFilePathProblem</c>).</summary>
    public const string PfxPathInvalid = "RequestPfxPathInvalid";

    /// <summary>Server kind: the folder takes no file ({0}: the <c>KeyFileErrorKind</c>).</summary>
    public const string PfxFolderNotWritable = "RequestPfxFolderNotWritable";

    /// <summary>Warning: an existing file is renamed to <c>.bak_&lt;time&gt;</c>.</summary>
    public const string PfxRenamed = "RequestPfxRenamed";

    /// <summary>Warning: the request will wait for a certificate manager.</summary>
    public const string WillWaitForApproval = "RequestWillWaitForApproval";

    /// <summary>Warning: a wildcard name.</summary>
    public const string WildcardName = "RequestWildcardName";

    /// <summary>Warning: the wildcard also stands for a domain controller's name.</summary>
    public const string WildcardCoversDomainController = "RequestWildcardCoversDomainController";

    /// <summary>Warning: no subject alternative name.</summary>
    public const string NoAlternativeName = "RequestNoAlternativeName";

    /// <summary>Warning: e-mail or URI names.</summary>
    public const string EmailOrUriNames = "RequestEmailOrUriNames";

    /// <summary>Warning: the template has ESC findings.</summary>
    public const string TemplateFinding = "RequestTemplateFinding";

    /// <summary>Warning: AD does not hold the whole chain of the CA.</summary>
    public const string ChainIncomplete = "RequestChainIncomplete";

    /// <summary>Every code, for the localization tests.</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        TooLarge, Unreadable, NotPkcs10, BadSignature, UnsupportedKey, KeyTooSmall, ClaimsUserIdentity, ValuesInAttributes,
        CertificationAuthority, NoName, DomainName, TemplateNamesFromDirectory, TemplateAllowsSignIn,
        TemplateCertificationAuthority, TemplateAuthorizedSignatures, TemplateKeyAlgorithm, TemplateKeyTooSmall,
        TemplateOtherTemplateNamed, TemplateApplicationPoliciesOnVersion1, TemplateNotServer, TemplateManagerApproval,
        TemplateKeyNotExportable, TemplateNotPublished, NamesInvalid, NoServerName, SubjectInvalid, NoPfxFile, PfxPathNotFull,
        PfxPathInvalid, PfxFolderNotWritable, PfxRenamed, WillWaitForApproval, WildcardName, WildcardCoversDomainController, NoAlternativeName,
        EmailOrUriNames, TemplateFinding, ChainIncomplete,
    ];

    /// <summary>The code of a refusal.</summary>
    public static string Of(RequestRefusal refusal) => refusal switch
    {
        RequestRefusal.TooLarge => TooLarge,
        RequestRefusal.Unreadable => Unreadable,
        RequestRefusal.NotPkcs10 => NotPkcs10,
        RequestRefusal.BadSignature => BadSignature,
        RequestRefusal.UnsupportedKey => UnsupportedKey,
        RequestRefusal.KeyTooSmall => KeyTooSmall,
        RequestRefusal.ClaimsUserIdentity => ClaimsUserIdentity,
        RequestRefusal.ValuesInAttributes => ValuesInAttributes,
        RequestRefusal.CertificationAuthority => CertificationAuthority,
        RequestRefusal.NoName => NoName,
        RequestRefusal.DomainName => DomainName,
        _ => throw new ArgumentOutOfRangeException(nameof(refusal)),
    };

    /// <summary>The code of a template blocker.</summary>
    public static string Of(RequestTemplateBlocker blocker) => blocker switch
    {
        RequestTemplateBlocker.NamesFromDirectory => TemplateNamesFromDirectory,
        RequestTemplateBlocker.AllowsSignIn => TemplateAllowsSignIn,
        RequestTemplateBlocker.CertificationAuthority => TemplateCertificationAuthority,
        RequestTemplateBlocker.AuthorizedSignatures => TemplateAuthorizedSignatures,
        RequestTemplateBlocker.KeyAlgorithm => TemplateKeyAlgorithm,
        RequestTemplateBlocker.KeyTooSmall => TemplateKeyTooSmall,
        RequestTemplateBlocker.OtherTemplateNamed => TemplateOtherTemplateNamed,
        RequestTemplateBlocker.ApplicationPoliciesOnVersion1 => TemplateApplicationPoliciesOnVersion1,
        RequestTemplateBlocker.NotServerTemplate => TemplateNotServer,
        RequestTemplateBlocker.ManagerApproval => TemplateManagerApproval,
        RequestTemplateBlocker.KeyNotExportable => TemplateKeyNotExportable,
        _ => throw new ArgumentOutOfRangeException(nameof(blocker)),
    };
}
