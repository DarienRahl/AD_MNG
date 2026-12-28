using AdMng.Core.SavedQueries;

namespace AdMng.Core.Tests.SavedQueries;

public sealed class SavedQueryFoldersTests
{
    private const string Root = SavedQueryFolders.RootId;

    // root: Konta (a) > Wyłączone (b) > Stare (c); root: Grupy (d)
    private static readonly IReadOnlyList<SavedQueryFolder> Tree =
    [
        F("a", "Konta", Root),
        F("b", "Wyłączone", "a"),
        F("c", "Stare", "b"),
        F("d", "Grupy", Root),
    ];

    [Fact]
    public void Children_AreTheDirectSubfoldersInStoredOrder()
    {
        Assert.Equal(["a", "d"], Ids(SavedQueryFolders.Children(Tree, Root)));
        Assert.Equal(["b"], Ids(SavedQueryFolders.Children(Tree, "a")));
        Assert.Empty(SavedQueryFolders.Children(Tree, "c"));
    }

    [Fact]
    public void Subtree_HoldsTheFolderAndEverythingBelow()
    {
        Assert.Equal(["a", "b", "c"], Ids(SavedQueryFolders.Subtree(Tree, "a")));
        Assert.Equal(["a", "d", "b", "c"], Ids(SavedQueryFolders.Subtree(Tree, Root)));
        Assert.Empty(SavedQueryFolders.Subtree(Tree, "nope"));
    }

    [Fact]
    public void PathAndDepth_CountFromTheRoot()
    {
        Assert.Equal(["a", "b", "c"], Ids(SavedQueryFolders.Path(Tree, "c")));
        Assert.Empty(SavedQueryFolders.Path(Tree, Root));
        Assert.Equal(3, SavedQueryFolders.Depth(Tree, "c"));
        Assert.Equal(0, SavedQueryFolders.Depth(Tree, Root));
        Assert.Equal(0, SavedQueryFolders.Depth(Tree, "nope"));
    }

    [Fact]
    public void FunctionsEndOnACycle()
    {
        IReadOnlyList<SavedQueryFolder> cycle = [F("a", "A", "b"), F("b", "B", "a")];

        Assert.Equal(2, SavedQueryFolders.Path(cycle, "a").Count);
        Assert.Equal(2, SavedQueryFolders.Subtree(cycle, "a").Count);
        Assert.False(SavedQueryFolders.CanMove(cycle, "a", "b"));
    }

    [Theory]
    [InlineData("a", "d", true)]
    [InlineData("b", Root, true)]
    [InlineData("a", Root, true)]
    [InlineData("a", "a", false)]
    [InlineData("a", "c", false)]
    [InlineData("a", "nope", false)]
    [InlineData("nope", "d", false)]
    [InlineData(Root, "d", false)]
    public void CanMove_NotIntoItselfOrBelow(string folder, string target, bool expected) =>
        Assert.Equal(expected, SavedQueryFolders.CanMove(Tree, folder, target));

    [Fact]
    public void CanMove_KeepsTheDepthLimitForTheWholeBranch()
    {
        // A chain of 7 levels and a branch of 2 (x > y).
        var folders = Chain(7).Append(F("x", "X", Root)).Append(F("y", "Y", "x")).ToList();

        Assert.True(SavedQueryFolders.CanMove(folders, "x", "f6"));
        Assert.False(SavedQueryFolders.CanMove(folders, "x", "f7"));
        Assert.True(SavedQueryFolders.CanMove(folders, "y", "f7"));
    }

    [Fact]
    public void FindChild_IgnoresCaseAndSurroundingSpace()
    {
        Assert.Equal("b", SavedQueryFolders.FindChild(Tree, "a", " WYŁĄCZONE ")?.Id);
        Assert.Null(SavedQueryFolders.FindChild(Tree, Root, "Wyłączone"));
        Assert.Null(SavedQueryFolders.FindChild(Tree, "a", "Wylaczone"));
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("   ", "")]
    [InlineData("\r\n\t", "")]
    [InlineData("  Zażółć gęślą jaźń  ", "Zażółć gęślą jaźń")]
    [InlineData("Ko\u0001nta\r\n\u0085x", "Kontax")]
    [InlineData("a\uFFFEb\uFFFFc", "abc")]
    public void CleanName_RemovesControlCharactersAndTrims(string? input, string expected) =>
        Assert.Equal(expected, SavedQueryFolders.CleanName(input));

    [Fact]
    public void CleanName_CutsAtTheLimitWithoutSplittingACharacter()
    {
        Assert.Equal(SavedQueryFolders.MaxNameLength, SavedQueryFolders.CleanName(new string('ą', 200)).Length);

        // The pair of a character outside the basic plane straddles the limit.
        var name = new string('x', SavedQueryFolders.MaxNameLength - 1) + "\U0001F4C1";
        Assert.Equal(new string('x', SavedQueryFolders.MaxNameLength - 1), SavedQueryFolders.CleanName(name));

        // A space left at the end by the cut goes too.
        Assert.Equal("x", SavedQueryFolders.CleanName("x" + new string(' ', 200) + "y"));
    }

    [Fact]
    public void CleanName_DropsALoneSurrogate() => Assert.Equal("ab", SavedQueryFolders.CleanName("a\uD800b"));

    [Fact]
    public void Repair_LeavesAGoodTreeAsItIs() => Assert.Equal(Tree, SavedQueryFolders.Repair(Tree));

    [Fact]
    public void Repair_MovesUnknownParentsAndCyclesToTheRoot()
    {
        var repaired = SavedQueryFolders.Repair(
        [
            F("lost", "Zgubiony", "nope"),
            F("self", "Sam", "self"),
            F("a", "A", "c"),
            F("b", "B", "a"),
            F("c", "C", "b"),
            F("under", "Pod", "b"),
            F("empty", "Pusty", string.Empty),
        ]);

        Assert.Equal(7, repaired.Count);
        Assert.All(repaired.Where(f => f.Id != "under"), f => Assert.Equal(Root, f.ParentId));
        Assert.Equal("b", repaired.Single(f => f.Id == "under").ParentId);
    }

    [Fact]
    public void Repair_GivesNewIdsInsteadOfDeleting()
    {
        var repaired = SavedQueryFolders.Repair([F("a", "A", Root), null, F("a", "B", "a"), F(" ", "C", Root), F(Root, "D", Root)]);

        Assert.Equal(["A", "B", "C", "D"], repaired.Select(f => f.Name));
        Assert.Equal("a", repaired[0].Id);
        Assert.Equal(4, repaired.Select(f => f.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.DoesNotContain(repaired, f => f.Id == Root || string.IsNullOrWhiteSpace(f.Id));

        // A child of the repeated id belongs to the first folder that had it.
        Assert.Equal("a", repaired[1].ParentId);
    }

    [Fact]
    public void Repair_MovesAFolderThatIsTooDeepWithItsBranch()
    {
        var repaired = SavedQueryFolders.Repair(Chain(10));

        Assert.Equal(10, repaired.Count);
        Assert.Equal(8, SavedQueryFolders.Depth(repaired, "f8"));
        Assert.Equal(Root, repaired.Single(f => f.Id == "f9").ParentId);
        Assert.Equal("f9", repaired.Single(f => f.Id == "f10").ParentId);
        Assert.All(repaired, f => Assert.InRange(SavedQueryFolders.Depth(repaired, f.Id), 1, SavedQueryFolders.MaxDepth));
    }

    [Fact]
    public void Repair_NumbersRepeatedSiblingNames()
    {
        var repaired = SavedQueryFolders.Repair(
        [
            F("1", "Konta", Root),
            F("2", "KONTA", Root),
            F("3", "konta (2)", Root),
            F("4", "  Konta ", Root),
            F("5", "Konta", "1"),
            F("6", "\t", Root),
        ]);

        Assert.Equal(["Konta", "KONTA (3)", "konta (2)", "Konta (4)", "Konta", "?"], repaired.Select(f => f.Name));
        Assert.Equal(repaired, SavedQueryFolders.Repair(repaired));
    }

    [Fact]
    public void Repair_KeepsNumberedNamesWithinTheLimit()
    {
        var name = new string('x', SavedQueryFolders.MaxNameLength);
        var repaired = SavedQueryFolders.Repair([F("1", name, Root), F("2", name, Root)]);

        Assert.Equal(SavedQueryFolders.MaxNameLength, repaired[1].Name.Length);
        Assert.EndsWith(" (2)", repaired[1].Name, StringComparison.Ordinal);
    }

    [Fact]
    public void Repair_NumbersManyRepeatedNames()
    {
        // A broken or crafted list: numbering that starts at 2 again for every entry would take minutes here.
        var repaired = SavedQueryFolders.Repair([.. Enumerable.Range(0, 50_000).Select(i => F($"{i}", "Konta", Root))]);

        Assert.Equal(Enumerable.Range(1, 50_000).Select(i => i == 1 ? "Konta" : $"Konta ({i})"), repaired.Select(f => f.Name));
    }

    [Fact]
    public void Repair_NumbersLongNamesThatAreCutToTheSameText()
    {
        // The names differ only where the suffix cuts them, so their numbered forms share the numbers.
        var stem = new string('x', SavedQueryFolders.MaxNameLength - 4);
        var repaired = SavedQueryFolders.Repair(
            [.. Enumerable.Range(1000, 300).SelectMany(i => new[] { F($"a{i}", stem + i, Root), F($"b{i}", stem + i, Root) })]);

        Assert.Equal(600, repaired.Select(f => f.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(repaired, f => Assert.InRange(f.Name.Length, 1, SavedQueryFolders.MaxNameLength));
        Assert.Equal(repaired, SavedQueryFolders.Repair(repaired));
    }

    [Fact]
    public void Repair_AcceptsNothing()
    {
        Assert.Empty(SavedQueryFolders.Repair(null));
        Assert.Empty(SavedQueryFolders.Repair([]));
    }

    private static SavedQueryFolder F(string id, string name, string parent) => new(id, name, parent);

    private static IEnumerable<string> Ids(IEnumerable<SavedQueryFolder> folders) => folders.Select(f => f.Id);

    private static List<SavedQueryFolder> Chain(int levels) =>
        [.. Enumerable.Range(1, levels).Select(i => F($"f{i}", $"Poziom {i}", i == 1 ? Root : $"f{i - 1}"))];
}
