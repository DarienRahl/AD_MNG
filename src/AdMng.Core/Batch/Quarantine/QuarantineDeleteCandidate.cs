using AdMng.Core.Model;

namespace AdMng.Core.Batch.Quarantine;

/// <summary>
/// One object below a quarantined account, which would be deleted with it: its distinguished name, the kind of its
/// <c>objectClass</c> and its protection from deletion. Nothing else of it is kept; <see cref="ToString"/> prints no DN.
/// </summary>
public sealed record QuarantineDeleteChild(string DistinguishedName, ObjectKind Kind, QuarantineProtection Protection)
{
    /// <summary>The kind and the protection only.</summary>
    public override string ToString() => $"{nameof(QuarantineDeleteChild)} {{ Kind = {Kind}, Protection = {Protection} }}";
}

/// <summary>
/// A disabled account of the quarantine whose description holds a note of the wizard, read from the window's DC
/// (docs/dev/p3-inactive-delete.md 3). Whether it may be deleted is <see cref="QuarantineDeleteRules"/>. Memory only;
/// <see cref="ToString"/> prints no names and no DNs.
/// </summary>
public sealed record QuarantineDeleteCandidate
{
    public required QuarantineAccount Account { get; init; }

    /// <summary><c>objectGUID</c>: the second read before the delete finds the same object again.</summary>
    public required Guid ObjectGuid { get; init; }

    /// <summary>The newest date of the wizard's notes in <c>description</c>.</summary>
    public required DateOnly NoteDate { get; init; }

    /// <summary>The objects below the account, on every level.</summary>
    public IReadOnlyList<QuarantineDeleteChild> Children { get; init; } = [];

    /// <summary>The operator's time zone, for the days of a logon, a password change and the creation.</summary>
    public required TimeZoneInfo TimeZone { get; init; }

    public string DistinguishedName => Account.DistinguishedName;

    /// <summary>The candidate with the exact last logon of the domain controllers (null: none of them had one).</summary>
    public QuarantineDeleteCandidate WithExactLastLogon(DateTimeOffset? exactLastLogon) =>
        this with { Account = Account.WithExactLastLogon(exactLastLogon) };

    /// <summary>The kind of the account and how many child objects of which kinds it has.</summary>
    public override string ToString()
    {
        var kinds = string.Join(", ", Children.GroupBy(c => c.Kind).OrderBy(g => g.Key).Select(g => $"{g.Key}: {g.Count()}"));
        return $"{nameof(QuarantineDeleteCandidate)} {{ Kind = {Account.Kind}, Children = {Children.Count} ({kinds}) }}";
    }
}
