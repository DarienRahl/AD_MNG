using System.Globalization;
using AdMng.Core.Delegation;
using AdMng.Core.Security;
using AdMng.Presentation.Computers;
using AdMng.Presentation.Localization;

namespace AdMng.Presentation.Tests.Delegation;

/// <summary>The preview texts of the entries the tasks write (<see cref="AceText"/> names their classes and attributes).</summary>
public class DelegationTextTests
{
    private const string Sid = "S-1-5-21-3623811015-3361044348-30300820-1201";

    private static IEnumerable<string> Describe(string culture, params DelegationTask[] tasks)
    {
        var localizer = new ResxLocalizer(CultureInfo.GetCultureInfo(culture));
        return tasks.SelectMany(t => DelegationTaskCatalog.Entries(t, Sid)).Select(a => AceText.Describe(a, localizer));
    }

    [Fact]
    public void EveryTask_NamesTheClassesAndTheAttributes_InEnglish()
    {
        Assert.Equal(
            [
                "Allow – create “User” objects, delete “User” objects (also for child objects)",
                "Allow – full control (descendant “User” objects only)",
                "Allow – reset password (descendant “User” objects only)",
                "Allow – read “Password last set (pwdLastSet)”, write “Password last set (pwdLastSet)” (descendant “User” objects only)",
                "Allow – read all properties (descendant “User” objects only)",
                "Allow – create “Group” objects, delete “Group” objects (also for child objects)",
                "Allow – full control (descendant “Group” objects only)",
                "Allow – read “Members (member)”, write “Members (member)” (descendant “Group” objects only)",
                "Allow – create “Computer” objects (also for child objects)",
                "Allow – read gPLink, write gPLink (also for child objects)",
                "Allow – read gPOptions, write gPOptions (also for child objects)",
            ],
            Describe("en-US", DelegationTaskCatalog.All.ToArray()).Select(t => t.Replace("“gPLink”", "gPLink", StringComparison.Ordinal).Replace("“gPOptions”", "gPOptions", StringComparison.Ordinal)));
    }

    [Fact]
    public void TheTexts_AreLocalizedInPolish()
    {
        var texts = Describe("pl-PL", DelegationTask.ResetPasswords, DelegationTask.JoinComputers).ToList();

        Assert.Equal("Zezwalaj – resetowanie hasła (tylko obiekty podrzędne klasy „Użytkownik”)", texts[0]);
        Assert.StartsWith("Zezwalaj – odczyt „", texts[1], StringComparison.Ordinal);
        Assert.Contains("(pwdLastSet)”", texts[1], StringComparison.Ordinal);
        Assert.Equal("Zezwalaj – tworzenie obiektów klasy „Komputer” (także dla obiektów podrzędnych)", texts[2]);
    }

    [Fact]
    public void AnEntryForTheObjectAndOneClass_SaysSo_AndAnUnknownClassKeepsItsGuid()
    {
        var localizer = new ResxLocalizer(CultureInfo.GetCultureInfo("en-US"));
        var unknown = new Guid("11111111-2222-3333-4444-555555555555");
        var both = new AceSpec
        {
            Qualifier = AceQualifier.Deny,
            Flags = 0x02,
            Mask = 0x10,
            TrusteeSid = Sid,
            InheritedObjectType = unknown,
        };

        Assert.Equal($"Deny – read all properties (this object and descendant {unknown:D} objects)", AceText.Describe(both, localizer));
    }

    [Theory]
    [InlineData(0x00, "", "")]
    [InlineData(0x02, " (also for child objects)", " (this object and descendant “User” objects)")]
    [InlineData(0x0A, " (child objects only)", " (descendant “User” objects only)")] // inherit only: not the object itself
    [InlineData(0x06, " (also for direct child objects)", " (this object and direct child “User” objects)")]
    [InlineData(0x0E, " (direct child objects only)", " (direct child “User” objects only)")]
    [InlineData(0x08, " (applies to no object)", " (applies to no object)")] // inherit only, inherited by nothing
    public void TheInheritance_SaysWhatAnEntryAppliesTo(byte flags, string all, string ofUsers)
    {
        var localizer = new ResxLocalizer(CultureInfo.GetCultureInfo("en-US"));
        var entry = new AceSpec { Qualifier = AceQualifier.Allow, Flags = flags, Mask = 0x10, TrusteeSid = Sid };

        Assert.Equal("Allow – read all properties" + all, AceText.Describe(entry, localizer));
        Assert.Equal("Allow – read all properties" + ofUsers, AceText.Describe(entry with { InheritedObjectType = SchemaIds.User }, localizer));
    }

    [Fact]
    public void Entries_OfOtherObjectTypes_ReadAsBefore()
    {
        var localizer = new ResxLocalizer(CultureInfo.GetCultureInfo("en-US"));
        var unknown = new Guid("bf967950-0de6-11d0-a285-00aa003049e2");

        Assert.Equal(
            $"Allow – create child objects (also for child objects)",
            AceText.Describe(new AceSpec { Qualifier = AceQualifier.Allow, Flags = 0x02, Mask = 0x01, TrusteeSid = Sid, ObjectType = unknown }, localizer));
        Assert.Equal(
            $"Allow – read {unknown:D}",
            AceText.Describe(AceSpec.Allow(Sid, 0x10, unknown), localizer));
    }
}
