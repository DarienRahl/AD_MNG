using AdMng.Core.PrivilegedAccess;

namespace AdMng.Core.Tests.Batch.Quarantine;

public class PrivilegedMemberFiltersTests
{
    private const string Group = "CN=Domain Admins,CN=Users,DC=contoso,DC=test";

    [Fact]
    public void ProtectedGroups_AreAskedBySid()
    {
        var filter = PrivilegedMemberFilters.ProtectedGroupsFilter("S-1-5-21-1-2-3");

        Assert.StartsWith("(&(objectCategory=group)", filter, StringComparison.Ordinal);
        Assert.Contains("(objectSid=S-1-5-32-544)", filter, StringComparison.Ordinal);
        Assert.Contains("(objectSid=S-1-5-21-1-2-3-512)", filter, StringComparison.Ordinal);
        Assert.DoesNotContain("S-1-5-21-", PrivilegedMemberFilters.ProtectedGroupsFilter(null), StringComparison.Ordinal);
    }

    [Fact]
    public void PrivilegedFilter_PrimaryGroupsOnlyWhenAskedFor()
    {
        var chain = $"(memberOf:1.2.840.113556.1.4.1941:={Group})";

        Assert.Equal($"(|(adminCount=1){chain})", PrivilegedMemberFilters.PrivilegedFilter([Group]));
        Assert.Equal(
            $"(|(adminCount=1){chain}(primaryGroupID=512)(primaryGroupID=1105))",
            PrivilegedMemberFilters.PrivilegedFilter([Group], [512, 1105, 512]));
    }

    [Fact]
    public void NestedGroups_AreGroupsInTheChain() =>
        Assert.Equal(
            $"(&(objectCategory=group)(memberOf:1.2.840.113556.1.4.1941:={Group}))",
            PrivilegedMemberFilters.NestedGroupsFilter([Group]));
}
