using AdMng.Core.Model;

namespace AdMng.Core.Extraction;

/// <summary>
/// What a value extraction reads: the source, the object types and conditions, and the columns. The filter and the DNs hold
/// values typed or picked by the operator, so <see cref="ToString"/> names the types and counts only.
/// </summary>
public sealed record ExtractionRequest
{
    public required ExtractionSource Source { get; init; }

    public ExtractionObjectTypes Types { get; init; } = ExtractionObjectTypes.Users;

    /// <summary>Enabled accounts only (users and computers; groups and contacts have no account state and stay).</summary>
    public bool EnabledOnly { get; init; } = true;

    /// <summary>
    /// The server part of the other conditions (saved view, quick filters, saved filters, the advanced view rule of a
    /// container), ANDed with the types and the source. Built with <see cref="Ldap.LdapFilter"/> or
    /// <see cref="Filters.FilterCompiler"/>; null for none.
    /// </summary>
    public string? ExtraFilter { get; init; }

    /// <summary>
    /// A check the server cannot evaluate (saved filters on constructed attributes); an object that fails it is left out.
    /// </summary>
    public Func<DirectoryObject, bool>? ClientCheck { get; init; }

    /// <summary>The attributes <see cref="ClientCheck"/> reads (objectClass is read with them).</summary>
    public IReadOnlyList<string> ClientCheckAttributes { get; init; } = [];

    /// <summary>The columns, in their order.</summary>
    public required IReadOnlyList<ExtractionColumn> Columns { get; init; }

    /// <summary>Server page size of the paged searches.</summary>
    public int PageSize { get; init; } = 500;

    public override string ToString() => $"ExtractionRequest({Types}, {Columns.Count} columns)";
}
