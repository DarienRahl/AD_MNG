using AdMng.Core.Batch.Copying;

namespace AdMng.Core.Tests.Batch.Copying;

/// <summary>The logon name in the profile paths of a copy (docs/dev/p3-copy-user.md 3).</summary>
public sealed class UserCopyPathsTests
{
    [Theory]
    [InlineData(@"\\fs01\home$\jan.kowalski", @"\\fs01\home$\zofia.zak", false)]
    [InlineData(@"\\fs01\home$\JAN.KOWALSKI\", @"\\fs01\home$\zofia.zak\", false)]
    [InlineData(@"\\fs01\profiles\%username%", @"\\fs01\profiles\zofia.zak", false)]
    [InlineData(@"\\fs01\profiles\%UserName%.V6", @"\\fs01\profiles\zofia.zak.V6", false)]
    [InlineData(@"\\fs01\jan.kowalski$", @"\\fs01\zofia.zak$", false)]
    [InlineData(@"jan.kowalski.bat", "zofia.zak.bat", false)]
    [InlineData(@"logony\jan.kowalski.V6", @"logony\zofia.zak.V6", false)]
    [InlineData(@"logon.bat", "logon.bat", false)]
    [InlineData(@"H:", "H:", false)]
    [InlineData(@"D:/home/jan.kowalski/dane", @"D:/home/zofia.zak/dane", false)]
    [InlineData(@"\\jan.kowalski\share\jan.kowalski", @"\\jan.kowalski\share\zofia.zak", true)]
    [InlineData(@"\\fs01\home$\jan.kowalski_stare", @"\\fs01\home$\jan.kowalski_stare", true)]
    [InlineData(@"\\fs01\jan.kowalski.archiwum", @"\\fs01\jan.kowalski.archiwum", true)]
    [InlineData(@"\\fs01\%username%-jan.kowalski", @"\\fs01\zofia.zak-jan.kowalski", true)]
    public void TheNewNameReplacesTheTokenAndWholeSegmentsOfTheTemplate(string path, string expected, bool remains)
    {
        var result = UserCopyPaths.Substitute(path, "jan.kowalski", "zofia.zak");

        Assert.Equal(expected, result.Value);
        Assert.Equal(remains, result.TemplateNameRemains);
    }

    [Fact]
    public void WithoutANewName_NothingChanges()
    {
        var result = UserCopyPaths.Substitute(@"\\fs01\%username%\jan", "jan", string.Empty);

        Assert.Equal(@"\\fs01\%username%\jan", result.Value);
        Assert.True(result.TemplateNameRemains);
        Assert.DoesNotContain("fs01", result.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ATemplateWithoutAName_OnlyTakesTheToken()
    {
        var result = UserCopyPaths.Substitute(@"\\fs01\%USERNAME%", string.Empty, "ewa");

        Assert.Equal(new UserCopyPath(@"\\fs01\ewa", false), result);
    }
}
