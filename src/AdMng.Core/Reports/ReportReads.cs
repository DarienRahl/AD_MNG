using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;

namespace AdMng.Core.Reports;

/// <summary>What the readers of the reports share (docs/dev/p4-reports.md 3 and 4).</summary>
internal static class ReportReads
{
    /// <summary>
    /// The base of a report, which must be the domain of the session or an object below it in the domain partition: not
    /// another domain, an application partition or the configuration partition. Checked before any search.
    /// </summary>
    /// <exception cref="ArgumentException">The base is not of the session's domain.</exception>
    public static DistinguishedName CheckBase(IDirectoryReader reader, string baseDn)
    {
        ArgumentNullException.ThrowIfNull(baseDn);
        var domain = DistinguishedName.Parse(reader.Info.DefaultNamingContext);
        if (!DistinguishedName.TryParse(baseDn, out var parsed)
            || !parsed.DomainComponent.Equals(domain)
            || (DistinguishedName.TryParse(reader.Info.ConfigurationNamingContext, out var configuration)
                && (parsed == configuration || parsed.IsDescendantOf(configuration))))
        {
            throw new ArgumentException("The base is not in the domain of this connection.", nameof(baseDn));
        }

        return parsed;
    }

    /// <summary>True when the server returned only a range of the values (MaxValRange): the rest needs ranged retrieval.</summary>
    public static bool IsPartial(AttributeValues values) =>
        values.Name.Contains(";range=", StringComparison.OrdinalIgnoreCase) && !values.Name.EndsWith("-*", StringComparison.Ordinal);
}
