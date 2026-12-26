using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;

namespace AdMng.Core.Helpdesk;

/// <summary>
/// The password policy that applies to a user and the fine-grained password policies of the domain. Without a readable PSO
/// the result is unknown: the domain policy is never shown as effective then.
/// </summary>
public static class PasswordPolicyReader
{
    private const string ResultantPsoAttribute = "msDS-ResultantPSO";
    private const string PsoClass = "msDS-PasswordSettings";
    private const string PrecedenceAttribute = "msDS-PasswordSettingsPrecedence";
    private const string AppliesToAttribute = "msDS-PSOAppliesTo";

    // pwdProperties bits (DOMAIN_PASSWORD_COMPLEX, DOMAIN_PASSWORD_STORE_CLEARTEXT).
    private const int PasswordComplex = 0x1;
    private const int StoreClearText = 0x10;

    private static readonly string[] DomainAttributes =
    [
        "minPwdLength", "pwdHistoryLength", "pwdProperties", "minPwdAge", "maxPwdAge", "lockoutThreshold",
        "lockOutObservationWindow", "lockoutDuration",
    ];

    private static readonly string[] PsoAttributes =
    [
        Attr.Name, PrecedenceAttribute, "msDS-MinimumPasswordLength", "msDS-PasswordHistoryLength",
        "msDS-PasswordComplexityEnabled", "msDS-PasswordReversibleEncryptionEnabled", "msDS-MinimumPasswordAge",
        "msDS-MaximumPasswordAge", "msDS-LockoutThreshold", "msDS-LockoutObservationWindow", "msDS-LockoutDuration",
    ];

    /// <summary><c>CN=Password Settings Container,CN=System,&lt;domain&gt;</c>.</summary>
    public static string ContainerDn(SessionInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        return DistinguishedName.Parse(info.DefaultNamingContext).Child("CN", "System").Child("CN", "Password Settings Container").ToString();
    }

    /// <summary>The policy of a user (or inetOrgPerson; fine-grained policies do not apply to computers).</summary>
    /// <exception cref="DirectoryException">The user does not exist or cannot be read.</exception>
    public static async Task<ResultantPasswordPolicy> ReadResultantAsync(
        IDirectoryReader reader,
        string userDn,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentException.ThrowIfNullOrWhiteSpace(userDn);
        var user = await reader.GetAsync(userDn, [ResultantPsoAttribute], cancellationToken).ConfigureAwait(false)
            ?? throw new DirectoryException(DirectoryErrorKind.NoSuchObject, "The user does not exist.") { DistinguishedName = userDn };
        if (user.GetString(ResultantPsoAttribute) is not { Length: > 0 } psoDn)
        {
            var domain = await ReadDomainPolicyAsync(reader, cancellationToken).ConfigureAwait(false);
            return new ResultantPasswordPolicy
            {
                Source = domain is null ? PasswordPolicySource.Unknown : PasswordPolicySource.Domain,
                Policy = domain,
            };
        }

        DirectoryObject? pso = null;
        try
        {
            pso = await reader.GetAsync(psoDn, PsoAttributes, cancellationToken).ConfigureAwait(false);
        }
        catch (DirectoryException ex) when (ex.Kind is DirectoryErrorKind.AccessDenied or DirectoryErrorKind.NoSuchObject)
        {
            // Not readable: the result is unknown.
        }

        var policy = pso is null ? null : PsoPolicy(pso);
        return new ResultantPasswordPolicy
        {
            Source = policy is null ? PasswordPolicySource.Unknown : PasswordPolicySource.FineGrained,
            Policy = policy,
            PsoDn = psoDn,
            PsoName = pso?.GetString(Attr.Name) ?? NameOf(psoDn),
            Precedence = pso?.GetInt32(PrecedenceAttribute),
        };
    }

    /// <summary>The policy of the domain head, null when it is not all readable.</summary>
    public static async Task<PasswordPolicy?> ReadDomainPolicyAsync(IDirectoryReader reader, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var head = await reader.GetAsync(reader.Info.DefaultNamingContext, DomainAttributes, cancellationToken).ConfigureAwait(false);
        if (head?.GetInt32("minPwdLength") is not { } minimumLength
            || head.GetInt32("pwdHistoryLength") is not { } history
            || head.GetInt32("pwdProperties") is not { } properties
            || head.GetInt64("minPwdAge") is not { } minimumAge
            || head.GetInt64("maxPwdAge") is not { } maximumAge
            || head.GetInt32("lockoutThreshold") is not { } threshold
            || head.GetInt64("lockOutObservationWindow") is not { } window
            || head.GetInt64("lockoutDuration") is not { } duration)
        {
            return null;
        }

        return new PasswordPolicy
        {
            MinimumLength = minimumLength,
            HistoryLength = history,
            ComplexityRequired = (properties & PasswordComplex) != 0,
            ReversibleEncryption = (properties & StoreClearText) != 0,
            MinimumAge = AdConvert.FromInterval(minimumAge) ?? TimeSpan.Zero,
            MaximumAge = AdConvert.FromInterval(maximumAge),
            LockoutThreshold = threshold,
            LockoutDuration = AdConvert.FromInterval(duration),
            LockoutObservationWindow = AdConvert.FromInterval(window) ?? TimeSpan.Zero,
        };
    }

    /// <summary>
    /// The fine-grained policies by precedence, then name. By default only Domain Admins may read them: others get an empty
    /// list, or the error of the DC.
    /// </summary>
    public static async Task<IReadOnlyList<FineGrainedPasswordPolicy>> ReadFineGrainedAsync(
        IDirectoryReader reader,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var search = new DirectorySearch
        {
            BaseDn = ContainerDn(reader.Info),
            Scope = SearchScope.OneLevel,
            Filter = LdapFilter.Equal(Attr.ObjectClass, PsoClass),
            Attributes = [.. PsoAttributes, AppliesToAttribute],
        };
        var found = new List<DirectoryObject>();
        await foreach (var pso in reader.SearchAsync(search, cancellationToken).ConfigureAwait(false))
        {
            found.Add(pso);
        }

        var policies = new List<FineGrainedPasswordPolicy>(found.Count);
        foreach (var pso in found)
        {
            policies.Add(new FineGrainedPasswordPolicy
            {
                DistinguishedName = pso.DistinguishedName,
                Name = pso.Name,
                Precedence = pso.GetInt32(PrecedenceAttribute),
                Policy = PsoPolicy(pso),
                AppliesTo = await AppliesToAsync(reader, pso, cancellationToken).ConfigureAwait(false),
            });
        }

        return [.. policies.OrderBy(p => p.Precedence ?? int.MaxValue).ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    private static async Task<IReadOnlyList<string>> AppliesToAsync(IDirectoryReader reader, DirectoryObject pso, CancellationToken cancellationToken)
    {
        if (!pso.TryGet(AppliesToAttribute, out var values) || !values.Name.Contains(';', StringComparison.Ordinal))
        {
            return pso.GetStrings(AppliesToAttribute);
        }

        // More values than one response carries (ranged description): read them all.
        var all = new List<string>();
        await foreach (var value in reader.GetAllValuesAsync(pso.DistinguishedName, AppliesToAttribute, cancellationToken).ConfigureAwait(false))
        {
            all.Add(value);
        }

        return all;
    }

    private static PasswordPolicy? PsoPolicy(DirectoryObject pso)
    {
        if (pso.GetInt32("msDS-MinimumPasswordLength") is not { } minimumLength
            || pso.GetInt32("msDS-PasswordHistoryLength") is not { } history
            || pso.GetBoolean("msDS-PasswordComplexityEnabled") is not { } complexity
            || pso.GetBoolean("msDS-PasswordReversibleEncryptionEnabled") is not { } reversible
            || pso.GetInt64("msDS-MinimumPasswordAge") is not { } minimumAge
            || pso.GetInt64("msDS-MaximumPasswordAge") is not { } maximumAge
            || pso.GetInt32("msDS-LockoutThreshold") is not { } threshold
            || pso.GetInt64("msDS-LockoutObservationWindow") is not { } window
            || pso.GetInt64("msDS-LockoutDuration") is not { } duration)
        {
            return null;
        }

        return new PasswordPolicy
        {
            MinimumLength = minimumLength,
            HistoryLength = history,
            ComplexityRequired = complexity,
            ReversibleEncryption = reversible,
            MinimumAge = AdConvert.FromInterval(minimumAge) ?? TimeSpan.Zero,
            MaximumAge = AdConvert.FromInterval(maximumAge),
            LockoutThreshold = threshold,
            LockoutDuration = AdConvert.FromInterval(duration),
            LockoutObservationWindow = AdConvert.FromInterval(window) ?? TimeSpan.Zero,
        };
    }

    private static string NameOf(string dn) => DistinguishedName.TryParse(dn, out var parsed) && !parsed.IsRoot ? parsed.Name : dn;
}
