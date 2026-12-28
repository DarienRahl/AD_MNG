using AdMng.Core.Extraction;

namespace AdMng.Core.Reports;

/// <summary>Numbers of objects per type (counts only, no directory value).</summary>
public readonly record struct ObjectTally(int Users, int Computers, int Groups, int Contacts)
{
    public int Total => Users + Computers + Groups + Contacts;

    public static ObjectTally operator +(ObjectTally left, ObjectTally right) =>
        new(left.Users + right.Users, left.Computers + right.Computers, left.Groups + right.Groups, left.Contacts + right.Contacts);

    /// <summary>The tally with one more object of the type; another kind changes nothing.</summary>
    internal ObjectTally With(ExtractionObjectTypes type) => type switch
    {
        ExtractionObjectTypes.Users => this with { Users = Users + 1 },
        ExtractionObjectTypes.Computers => this with { Computers = Computers + 1 },
        ExtractionObjectTypes.Groups => this with { Groups = Groups + 1 },
        ExtractionObjectTypes.Contacts => this with { Contacts = Contacts + 1 },
        _ => this,
    };
}

/// <summary>
/// One row of the <em>object counts</em> report: the base, an OU or a container that holds counted objects (or is above
/// such a container). It holds a DN, so <see cref="ToString"/> gives the counts only.
/// </summary>
public sealed record ContainerCount
{
    public required string DistinguishedName { get; init; }

    public bool IsOrganizationalUnit { get; init; }

    /// <summary>Levels below the base of the report (the base: 0).</summary>
    public int Depth { get; init; }

    /// <summary>The objects directly in the container.</summary>
    public ObjectTally Direct { get; init; }

    /// <summary>The objects in the container and in everything below it.</summary>
    public ObjectTally WithSubcontainers { get; init; }

    public override string ToString() =>
        $"ContainerCount(depth {Depth}, {Direct.Total} direct, {WithSubcontainers.Total} with subcontainers)";
}
