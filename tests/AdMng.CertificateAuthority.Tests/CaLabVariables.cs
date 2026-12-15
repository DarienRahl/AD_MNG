namespace AdMng.CertificateAuthority.Tests;

/// <summary>
/// The environment of the CA lab tests (docs/dev/p-certificate-services.md 3.9; names fixed by the contract commit, 3.12). Tests
/// that need a CA are skipped when <see cref="Config"/> is not set.
/// </summary>
internal static class CaLabVariables
{
    /// <summary>The CA's configuration string <c>&lt;host&gt;\&lt;CA name&gt;</c>.</summary>
    public const string Config = "ADMNG_TEST_CA_CONFIG";

    /// <summary><c>1</c>: a standalone CA without templates (the CI runner) – the EOBO and template tests are skipped.</summary>
    public const string Standalone = "ADMNG_TEST_CA_STANDALONE";

    /// <summary>The signing template's <c>cn</c> (an enterprise lab CA).</summary>
    public const string Template = "ADMNG_TEST_CA_TEMPLATE";

    /// <summary>The thumbprint of the test operator's enrollment-agent certificate (<c>CurrentUser\My</c>).</summary>
    public const string AgentThumbprint = "ADMNG_TEST_CA_AGENT_THUMBPRINT";

    /// <summary>The configured CA, or null (the lab tests skip).</summary>
    public static string? ConfiguredCa => Environment.GetEnvironmentVariable(Config) is { Length: > 0 } value ? value : null;

    /// <summary>The CA is standalone.</summary>
    public static bool IsStandalone => Environment.GetEnvironmentVariable(Standalone) == "1";
}
