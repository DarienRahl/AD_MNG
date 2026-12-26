using AdMng.Core.PrivilegedAccess;
using AdMng.Testing;
using AclGuids = AdMng.Testing.FakeDirectoryBuilder.AclGuids;

namespace AdMng.Core.Tests.SecurityView;

/// <summary>The names the Security view shows for object types: property sets and the display names of control access rights.</summary>
public class AclObjectTypeNameTests
{
    private static readonly Guid Membership = new("bc0ac240-79a9-11d0-9020-00c04fc2d4cf");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TheDisplayNames_AreReadWithTheRights()
    {
        var builder = new FakeDirectoryBuilder();
        builder.AddAclDefinitions();

        var types = await AclObjectTypes.ReadAsync(builder.Session, 500, Ct);

        Assert.Equal("Reset Password", types.DisplayName(AclGuids.ForceChangePassword));
        Assert.Equal("Replicating Directory Changes All", types.DisplayName(AclGuids.GetChangesAll));
        Assert.Equal("Group Membership", types.DisplayName(Membership));
        Assert.Equal("Membership", types.PropertySetName(Membership));
        Assert.Equal("User-Force-Change-Password", types.RightName(AclGuids.ForceChangePassword));
        Assert.Null(types.PropertySetName(AclGuids.ForceChangePassword));
        Assert.Null(types.DisplayName(Guid.NewGuid()));
    }

    [Fact]
    public void WithoutDisplayNames_ThereAreNone()
    {
        var types = new AclObjectTypes(null, [(Membership, "Membership", 0x30)]);

        Assert.Null(types.DisplayName(Membership));
        Assert.Equal("Membership", types.PropertySetName(Membership));
        Assert.Equal("Membership", types.Describe(Membership));
    }
}
