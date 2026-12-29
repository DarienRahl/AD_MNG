using System.Globalization;
using System.Security.Cryptography.X509Certificates;

namespace AdMng.Core.Pki.Requests;

/// <summary>A field of a server certificate's subject.</summary>
public enum ServerSubjectField
{
    CommonName,
    Organization,
    OrganizationalUnit,
    Locality,
    State,
    Country,
}

/// <summary>Why a subject field is refused.</summary>
public enum ServerSubjectProblemKind
{
    /// <summary>Longer than X.520 allows (64 for CN, O and OU, 128 for L and S).</summary>
    TooLong,

    /// <summary>A control character.</summary>
    ControlCharacters,

    /// <summary>The country is not two ASCII letters.</summary>
    CountryNotTwoLetters,
}

/// <summary>A problem of one subject field. <see cref="ToString"/> prints the field and kind only.</summary>
/// <param name="Field">The field.</param>
/// <param name="Kind">The problem.</param>
public sealed record ServerSubjectProblem(ServerSubjectField Field, ServerSubjectProblemKind Kind)
{
    /// <summary>The field and kind only.</summary>
    public override string ToString() => $"{nameof(ServerSubjectProblem)}({Field}, {Kind})";
}

/// <summary>
/// The subject the operator types for a server certificate (docs/dev/p2b-certificate-issuance.md 5): CN (default: the first
/// DNS name, else the first address), O, OU, L, S and C. Empty fields are left out. <see cref="ToString"/> prints which fields
/// are set.
/// </summary>
public sealed record ServerSubject
{
    /// <summary>No field typed: the CN comes from the names.</summary>
    public static ServerSubject Empty { get; } = new();

    public string? CommonName { get; init; }

    public string? Organization { get; init; }

    public string? OrganizationalUnit { get; init; }

    public string? Locality { get; init; }

    public string? State { get; init; }

    /// <summary>The two-letter country code.</summary>
    public string? Country { get; init; }

    /// <summary>The common name: the typed one, else the first DNS name, else the first address, else null.</summary>
    public string? EffectiveCommonName(IReadOnlyList<ServerName> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        return Value(CommonName)
            ?? names.FirstOrDefault(n => n.Kind == ServerNameKind.Dns)?.Value
            ?? names.FirstOrDefault()?.Value;
    }

    /// <summary>The problems of the fields (the CN is the effective one). Empty: the subject can be built.</summary>
    public IReadOnlyList<ServerSubjectProblem> Check(IReadOnlyList<ServerName> names)
    {
        var problems = new List<ServerSubjectProblem>();
        void Field(ServerSubjectField field, string? value, int maximum)
        {
            if (value is null)
            {
                return;
            }

            if (value.Any(char.IsControl))
            {
                problems.Add(new ServerSubjectProblem(field, ServerSubjectProblemKind.ControlCharacters));
            }
            else if (value.Length > maximum)
            {
                problems.Add(new ServerSubjectProblem(field, ServerSubjectProblemKind.TooLong));
            }
        }

        Field(ServerSubjectField.CommonName, EffectiveCommonName(names), 64);
        Field(ServerSubjectField.Organization, Value(Organization), 64);
        Field(ServerSubjectField.OrganizationalUnit, Value(OrganizationalUnit), 64);
        Field(ServerSubjectField.Locality, Value(Locality), 128);
        Field(ServerSubjectField.State, Value(State), 128);
        if (Value(Country) is { } country && (country.Length != 2 || !country.All(char.IsAsciiLetter)))
        {
            problems.Add(new ServerSubjectProblem(ServerSubjectField.Country, ServerSubjectProblemKind.CountryNotTwoLetters));
        }

        return problems;
    }

    /// <summary>
    /// The subject name, shown as <c>CN=…, O=…, OU=…, L=…, S=…, C=…</c>, each value encoded as it is (no textual escaping to
    /// get wrong). Call it only when <see cref="Check"/> found nothing.
    /// </summary>
    public X500DistinguishedName Build(IReadOnlyList<ServerName> names)
    {
        var builder = new X500DistinguishedNameBuilder();
        if (EffectiveCommonName(names) is { } commonName)
        {
            builder.AddCommonName(commonName);
        }

        if (Value(Organization) is { } organization)
        {
            builder.AddOrganizationName(organization);
        }

        if (Value(OrganizationalUnit) is { } unit)
        {
            builder.AddOrganizationalUnitName(unit);
        }

        if (Value(Locality) is { } locality)
        {
            builder.AddLocalityName(locality);
        }

        if (Value(State) is { } state)
        {
            builder.AddStateOrProvinceName(state);
        }

        if (Value(Country) is { } country)
        {
            builder.AddCountryOrRegion(country.ToUpperInvariant());
        }

        return builder.Build();
    }

    /// <summary>Which fields are set only.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"{nameof(ServerSubject)}(CN {Value(CommonName) is not null}, O {Value(Organization) is not null}, C {Value(Country) is not null})");

    private static string? Value(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
