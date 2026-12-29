using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Ldap;

namespace AdMng.Testing;

/// <summary>AD's handling of a written <c>primaryGroupID</c> (opt-in).</summary>
public sealed partial class FakeDirectorySession
{
    /// <summary>
    /// Opt-in (off by default): writing <c>primaryGroupID</c> behaves like AD – the account must already be a member of the
    /// new group (else unwillingToPerform), it leaves that group's <c>member</c> (the membership is now the primary group)
    /// and is listed in the old primary group's <c>member</c> instead.
    /// </summary>
    public bool PrimaryGroupRules { get; set; }

    /// <summary>Checks a primary group change and returns the membership swap to apply after the modify, or null.</summary>
    private Action? CheckPrimaryGroupChange(Entry entry, Dictionary<string, List<object>> work, IReadOnlySet<string> touched)
    {
        if (!PrimaryGroupRules || !touched.Contains(Attr.PrimaryGroupId))
        {
            return null;
        }

        var before = entry.First(Attr.PrimaryGroupId);
        var after = work.TryGetValue(Attr.PrimaryGroupId, out var values) ? values.OfType<string>().FirstOrDefault() : null;
        if (after is null || after == before)
        {
            return null;
        }

        var next = GroupByRid(after);
        if (next is null || !IsListed(next, entry.Dn))
        {
            throw Error(53, "The account is not a member of the new primary group.", entry.Dn.ToString());
        }

        var previous = before is null ? null : GroupByRid(before);
        var account = entry.Dn;
        return () =>
        {
            next.Attributes[Attr.Member] = [.. next.Attributes[Attr.Member].Where(m => !IsDn(m, account))];
            Touch(next, [Attr.Member]);
            if (previous is not null && !IsListed(previous, account))
            {
                previous.Attributes[Attr.Member] = previous.Attributes.TryGetValue(Attr.Member, out var members)
                    ? [.. members, account.ToString()]
                    : [account.ToString()];
                Touch(previous, [Attr.Member]);
            }
        };
    }

    private Entry? GroupByRid(string rid) => _entries.Values.FirstOrDefault(e => !e.IsDeleted && e.HasClass(ObjectClasses.Group)
        && RidOf(e)?.ToString(CultureInfo.InvariantCulture) == rid);

    private static bool IsListed(Entry group, DistinguishedName account) =>
        group.Attributes.TryGetValue(Attr.Member, out var members) && members.Any(m => IsDn(m, account));

    private static bool IsDn(object value, DistinguishedName account) =>
        value is string text && DistinguishedName.TryParse(text, out var dn) && dn == account;
}
