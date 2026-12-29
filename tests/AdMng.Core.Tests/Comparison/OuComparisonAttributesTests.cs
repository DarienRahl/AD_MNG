using AdMng.Core.ActiveDirectory;
using AdMng.Core.Comparison;
using AdMng.Core.Schema;
using AdMng.Testing;

namespace AdMng.Core.Tests.Comparison;

public sealed class OuComparisonAttributesTests
{
    private static string[] Of(OuComparisonAttributeGroup group) => [.. OuComparisonAttributes.All.Where(a => a.Group == group).Select(a => a.Name)];

    [Fact]
    public void The_checklist_has_four_groups_and_the_profile_is_off_at_first()
    {
        Assert.Equal(["userAccountControl", "accountExpires", "userWorkstations", "groupType"], Of(OuComparisonAttributeGroup.AccountOptions));
        Assert.Equal(["memberOf", "primaryGroupID", "member"], Of(OuComparisonAttributeGroup.Memberships));
        Assert.Equal(
            ["description", "displayName", "title", "department", "company", "physicalDeliveryOfficeName", "manager", "managedBy"],
            Of(OuComparisonAttributeGroup.Organization));
        Assert.Equal(["scriptPath", "profilePath", "homeDirectory", "homeDrive"], Of(OuComparisonAttributeGroup.Profile));
        Assert.Equal(
            OuComparisonAttributes.All.Where(a => a.Group != OuComparisonAttributeGroup.Profile).Select(a => a.Name),
            OuComparisonAttributes.Defaults);
        Assert.All(OuComparisonAttributes.All, a => Assert.Equal(a.Group != OuComparisonAttributeGroup.Profile, a.IsDefault));
    }

    [Fact]
    public void No_attribute_of_the_checklist_is_secret_or_unknown_to_the_schema()
    {
        var schema = FakeSchema.Create();

        Assert.All(OuComparisonAttributes.All, a =>
        {
            Assert.False(SecretAttributes.IsSecret(a.Name, schema));
            Assert.NotNull(schema.FindAttribute(a.Name));
        });
    }

    [Fact]
    public void A_remembered_choice_drops_unknown_names_and_repeats()
    {
        Assert.Equal(
            [Attr.UserAccountControl, Attr.Title, Attr.HomeDrive],
            OuComparisonAttributes.Normalize(["homedrive", "unicodePwd", "title", null, "USERACCOUNTCONTROL", "title"]));
        Assert.Empty(OuComparisonAttributes.Normalize([]));
        Assert.True(OuComparisonAttributes.IsKnown("MEMBEROF"));
        Assert.False(OuComparisonAttributes.IsKnown("mail"));
        Assert.False(OuComparisonAttributes.IsKnown(null));
    }
}
