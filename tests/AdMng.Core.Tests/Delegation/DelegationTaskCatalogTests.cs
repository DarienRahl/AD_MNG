using AdMng.Core.Delegation;
using AdMng.Core.Security;

namespace AdMng.Core.Tests.Delegation;

/// <summary>The entries of each task (docs/dev/p6-delegation.md 3), exactly.</summary>
public class DelegationTaskCatalogTests
{
    private const string Sid = "S-1-5-21-1-2-3-1105";
    private const byte Subtree = 0x02;
    private const byte Descendants = 0x0A;

    private static readonly Guid User = new("bf967aba-0de6-11d0-a285-00aa003049e2");
    private static readonly Guid Group = new("bf967a9c-0de6-11d0-a285-00aa003049e2");
    private static readonly Guid Computer = new("bf967a86-0de6-11d0-a285-00aa003049e2");
    private static readonly Guid Member = new("bf9679c0-0de6-11d0-a285-00aa003049e2");
    private static readonly Guid PwdLastSet = new("bf967a0a-0de6-11d0-a285-00aa003049e2");
    private static readonly Guid GpLink = new("f30e3bbe-9ff0-11d1-b603-0000f80367c1");
    private static readonly Guid GpOptions = new("f30e3bbf-9ff0-11d1-b603-0000f80367c1");
    private static readonly Guid ResetPassword = new("00299570-246d-11d0-a768-00aa006e0529");

    public static TheoryData<DelegationTask, string[]> Expected => new()
    {
        { DelegationTask.ManageUsers, [Line(Subtree, 0x3, User, null), Line(Descendants, 0xF01FF, null, User)] },
        { DelegationTask.ResetPasswords, [Line(Descendants, 0x100, ResetPassword, User), Line(Descendants, 0x30, PwdLastSet, User)] },
        { DelegationTask.ReadUsers, [Line(Descendants, 0x10, null, User)] },
        { DelegationTask.ManageGroups, [Line(Subtree, 0x3, Group, null), Line(Descendants, 0xF01FF, null, Group)] },
        { DelegationTask.ModifyMembership, [Line(Descendants, 0x30, Member, Group)] },
        { DelegationTask.JoinComputers, [Line(Subtree, 0x1, Computer, null)] },
        { DelegationTask.LinkPolicies, [Line(Subtree, 0x30, GpLink, null), Line(Subtree, 0x30, GpOptions, null)] },
    };

    [Theory]
    [MemberData(nameof(Expected))]
    public void EveryTask_HasTheEntriesOfAduc(DelegationTask task, string[] expected)
    {
        var entries = DelegationTaskCatalog.Entries(task, Sid, "CONTOSO\\Pomoc");

        Assert.Equal(expected, entries.Select(Render));
        Assert.All(entries, e =>
        {
            Assert.Equal(AceQualifier.Allow, e.Qualifier);
            Assert.Equal(Sid, e.TrusteeSid);
            Assert.Equal("CONTOSO\\Pomoc", e.TrusteeName);
            e.Validate();
        });
    }

    [Fact]
    public void Catalog_ListsSevenTasks()
    {
        Assert.Equal(7, DelegationTaskCatalog.All.Count);
        Assert.Equal(Expected.Count, DelegationTaskCatalog.All.Count);
    }

    [Fact]
    public void Entries_OfSeveralTasksAndPrincipals_AreInCatalogOrder_EachOnce()
    {
        var entries = DelegationTaskCatalog.Entries(
            [DelegationTask.ReadUsers, DelegationTask.ManageUsers, DelegationTask.ReadUsers],
            [(Sid, "a"), ("S-1-5-21-1-2-3-1106", "b"), (Sid, "a again")]);

        Assert.Equal(6, entries.Count);
        Assert.Equal([Sid, Sid, Sid], entries.Take(3).Select(e => e.TrusteeSid));
        Assert.Equal([0x3, 0xF01FF, 0x10], entries.Take(3).Select(e => e.Mask));
    }

    private static string Line(byte flags, int mask, Guid? objectType, Guid? inherited) => $"{flags:X2} {mask:X} {objectType} {inherited}";

    private static string Render(AceSpec e) => Line(e.Flags, e.Mask, e.ObjectType, e.InheritedObjectType);
}
