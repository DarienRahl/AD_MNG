using AdMng.Core.Ldap;

namespace AdMng.Core.Tests.Ldap;

public sealed class GroupMemberFilterTests
{
    private const string Group = "CN=Zespół (A*),OU=Grupy,DC=contoso,DC=test";

    private const string Escaped = @"CN=Zespół \28A\2a\29,OU=Grupy,DC=contoso,DC=test";

    [Fact]
    public void Nested_members_and_the_primary_group()
    {
        Assert.Equal($"(|(memberOf:1.2.840.113556.1.4.1941:={Escaped})(primaryGroupID=1105))", GroupMemberFilter.Build(Group, 1105));
    }

    [Fact]
    public void Direct_members_only()
    {
        Assert.Equal($"(|(memberOf={Escaped})(primaryGroupID=1105))", GroupMemberFilter.Build(Group, 1105, nested: false));
        Assert.Equal($"(memberOf={Escaped})", GroupMemberFilter.Build(Group, null, nested: false));
    }

    [Fact]
    public void Without_the_RID_no_primary_group()
    {
        Assert.Equal($"(memberOf:1.2.840.113556.1.4.1941:={Escaped})", GroupMemberFilter.Build(Group, null));
    }
}
