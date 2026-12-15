using AdMng.Core.Pki.Ca;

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

    /// <summary>The signing template's <c>cn</c>, or null.</summary>
    public static string? ConfiguredTemplate => Environment.GetEnvironmentVariable(Template) is { Length: > 0 } value ? value : null;

    /// <summary>The agent certificate's thumbprint, or null.</summary>
    public static string? ConfiguredAgent => Environment.GetEnvironmentVariable(AgentThumbprint) is { Length: > 0 } value ? value : null;

    /// <summary>Skips the test without a configured CA (or off Windows, where there is no CA client); the target otherwise.</summary>
    public static CaTarget RequireCa()
    {
        Assert.SkipUnless(ConfiguredCa is not null, $"{Config} is not set: no CA to test against.");
        Assert.SkipUnless(OperatingSystem.IsWindows(), "The CA client runs on Windows only.");
        var config = ConfiguredCa!;
        var separator = config.IndexOf('\\', StringComparison.Ordinal);
        Assert.True(separator > 0 && separator < config.Length - 1, $"{Config} must be <host>\\<CA name>.");
        return new CaTarget(config[..separator], config[(separator + 1)..]);
    }

    /// <summary>Skips the test on a standalone CA or without the template (and the agent certificate, when asked).</summary>
    public static (CaTarget Target, string Template) RequireEnterprise(bool agent = false)
    {
        var target = RequireCa();
        Assert.SkipWhen(IsStandalone, "A standalone CA has no templates and no enrollment agents.");
        Assert.SkipUnless(ConfiguredTemplate is not null, $"{Template} is not set.");
        Assert.SkipUnless(!agent || ConfiguredAgent is not null, $"{AgentThumbprint} is not set.");
        return (target, ConfiguredTemplate!);
    }
}
