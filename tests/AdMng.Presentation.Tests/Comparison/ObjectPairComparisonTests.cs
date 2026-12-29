using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Comparison;
using AdMng.Core.Schema;
using AdMng.Presentation.Comparison;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Presentation.Tests.TestDoubles;

namespace AdMng.Presentation.Tests.Comparison;

/// <summary>
/// "Compare…" on two objects of one connection (design note docs/dev/p4-compare.md 2): the pair mode of the comparison
/// window - column headers, title, matching by DN, the members tab, copy and export, and the "Copy memberships" wizard.
/// </summary>
public sealed class ObjectPairComparisonTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<(B2Harness Harness, ObjectComparisonViewModel Pair)> OpenAsync(
        Func<B2Harness, (string A, string B)> objects, CultureInfo? culture = null)
    {
        var harness = await B2Harness.CreateAsync(culture);
        var (a, b) = objects(harness);
        harness.Session.ClearOperations();
        var pair = harness.Factory.CreateObjectComparisonPair(a, b);
        await pair.InitializeAsync();
        await pair.Pending;
        return (harness, pair);
    }

    [Fact]
    public async Task TwoUsers_AreComparedAtOnce_WithTheirNamesAsHeaders_AndNothingIsWritten()
    {
        var (harness, pair) = await OpenAsync(h => (h.Company.JanKowalski, h.Company.PawelLewandowski));
        using var _ = pair;

        Assert.True(pair.IsPair);
        Assert.True(pair.HasResult);
        Assert.False(pair.IsSameObject);
        Assert.Equal("Comparison: Jan Kowalski and Paweł Lewandowski", pair.WindowTitle);
        Assert.Equal("Jan Kowalski", pair.ColumnHeaderA);
        Assert.Equal("Paweł Lewandowski", pair.ColumnHeaderB);

        // No other connection, matching rule or candidates: both sides are this window's session.
        Assert.Empty(pair.Targets);
        Assert.Null(pair.SelectedTarget);
        Assert.Null(pair.NoTargetsMessage);
        Assert.Empty(pair.MatchRules);
        Assert.Empty(pair.Candidates);
        Assert.False(pair.CompareCommand.CanExecute(null));
        Assert.True(pair.RefreshCommand.CanExecute(null));
        Assert.Equal(pair.SideA.Label, pair.SideB.Label);
        Assert.Equal("Jan Kowalski", pair.SideA.Summary?.Name);
        Assert.Equal("Paweł Lewandowski", pair.SideB.Summary?.Name);

        Assert.Equal(AttributeComparisonState.Different, pair.Row(Attr.Department).State);
        Assert.Equal(
            [("GG_IT", MembershipComparisonState.OnlyA), ("GG_Sprzedaz", MembershipComparisonState.OnlyB)],
            pair.MembershipRows.Select(r => (r.Name, r.State)).OrderBy(r => r.Name, StringComparer.Ordinal));
        Assert.StartsWith("Groups of other domains of the forest", pair.MembershipNotes, StringComparison.Ordinal);
        Assert.DoesNotContain("matched by", pair.MembershipNotes, StringComparison.Ordinal);
        Assert.False(pair.IsGroup);
        Assert.True(pair.OffersMembershipCopy);
        Assert.Equal("Compared “Jan Kowalski” and “Paweł Lewandowski”.", pair.Status.Current.Message);
        Assert.Empty(harness.Session.Writes);

        // Read again: the same two DNs.
        harness.Session.SetValues(harness.Company.PawelLewandowski, Attr.Department, "IT");
        await pair.RefreshCommand.ExecuteAsync(null);
        await pair.Pending;
        Assert.DoesNotContain(pair.AttributeRows, r => r.LdapName == Attr.Department);
    }

    [Fact]
    public async Task EqualNames_GetTheParentPath_InTheHeadersAndTheCsv()
    {
        string other = string.Empty;
        var (harness, pair) = await OpenAsync(h =>
        {
            other = h.Builder.AddUser("Jan", "Kowalski", h.Company.SalesOu, new Dictionary<string, object?> { [Attr.SamAccountName] = "jan.kowalski2" });
            return (h.Company.JanKowalski, other);
        });
        using var _ = pair;

        Assert.Equal("Jan Kowalski (contoso.test/Firma/Pracownicy/IT)", pair.ColumnHeaderA);
        Assert.Equal("Jan Kowalski (contoso.test/Firma/Pracownicy/Sprzedaż)", pair.ColumnHeaderB);
        Assert.Equal("Comparison: Jan Kowalski and Jan Kowalski", pair.WindowTitle);

        var path = Path.Combine(Path.GetTempPath(), $"admng-pair-{Guid.NewGuid():N}.csv");
        harness.Files.NextSavePath = path;
        try
        {
            await pair.ExportCsvCommand.ExecuteAsync(null);
            var lines = File.ReadAllLines(path);
            Assert.Contains("Jan Kowalski (contoso.test/Firma/Pracownicy/IT)", lines[0], StringComparison.Ordinal);
            Assert.Contains("Jan Kowalski (contoso.test/Firma/Pracownicy/Sprzedaż)", lines[0], StringComparison.Ordinal);
            Assert.Equal("comparison-Jan Kowalski-Jan Kowalski-contoso.test.csv", harness.Files.LastDefaultFileName);
        }
        finally
        {
            TempFile.Delete(path);
        }
    }

    [Fact]
    public async Task Copy_PutsTheShownTableOnTheClipboard_TabSeparated_ProtectedAndMasked()
    {
        const string secret = "Bardzo-Tajne-1";
        var (harness, pair) = await OpenAsync(h =>
        {
            h.Session.SetValues(h.Company.JanKowalski, Attr.Description, "=1+1");
            h.Session.SetValues(h.Company.PawelLewandowski, "ms-Mcs-AdmPwd", secret);
            return (h.Company.JanKowalski, h.Company.PawelLewandowski);
        });
        using var _ = pair;

        pair.CopyAllCommand.Execute(null);
        var text = harness.Clipboard.Text!;
        var lines = text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal("Section\tAttribute\tLDAP name\tState\tJan Kowalski\tPaweł Lewandowski", lines[0]);
        Assert.Contains($"Attributes\tDistinguished name\t{Attr.DistinguishedName}\t\t", lines[1], StringComparison.Ordinal);
        Assert.Contains("\t'=1+1\t", text, StringComparison.Ordinal);
        Assert.Contains(SecretAttributes.Mask, text, StringComparison.Ordinal);
        Assert.DoesNotContain(secret, text, StringComparison.Ordinal);
        Assert.Contains("GG_IT", text, StringComparison.Ordinal);

        // What the tabs show: the rows of the filter only.
        pair.FilterText = "department";
        pair.CopyAllCommand.Execute(null);
        Assert.DoesNotContain("'=1+1", harness.Clipboard.Text!, StringComparison.Ordinal);
        Assert.Contains("department", harness.Clipboard.Text!, StringComparison.Ordinal);

        pair.FilterText = string.Empty;
        pair.SelectedAttributeRow = pair.Row(Attr.Department);
        pair.CopyRowCommand.Execute(null);
        Assert.Contains("Jan Kowalski: IT", harness.Clipboard.Text!, StringComparison.Ordinal);
        Assert.Contains("Paweł Lewandowski: Sprzedaż", harness.Clipboard.Text!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TwoGroups_ShowTheirMembers_MatchedByDn()
    {
        string firstContact = string.Empty;
        string secondContact = string.Empty;
        var (_, pair) = await OpenAsync(h =>
        {
            var shared = new Dictionary<string, object?> { [Attr.Mail] = "biuro@contoso.test" };
            firstContact = h.Builder.AddContact("Biuro", "Warszawa", h.Company.ItOu, shared);
            secondContact = h.Builder.AddContact("Biuro", "Kraków", h.Company.SalesOu, shared);
            h.Builder.AddMembers(h.Company.GroupIt, firstContact);
            h.Builder.AddMembers(h.Company.GroupSales, secondContact, h.Company.JanKowalski);
            return (h.Company.GroupIt, h.Company.GroupSales);
        });
        using var _ = pair;

        Assert.True(pair.IsGroup);
        Assert.False(pair.OffersMembershipCopy);
        Assert.False(pair.CopyMembershipsToBCommand.CanExecute(null));
        pair.OnlyMemberDifferences = false;

        // One domain: the two contacts of one mail stay two rows; Jan is the same object on both sides.
        Assert.Contains(pair.MemberRows, r => r is { Name: "Biuro Warszawa", State: MembershipComparisonState.OnlyA });
        Assert.Contains(pair.MemberRows, r => r is { Name: "Biuro Kraków", State: MembershipComparisonState.OnlyB });
        Assert.Contains(pair.MemberRows, r => r is { Name: "Jan Kowalski", State: MembershipComparisonState.InBoth });
        Assert.Contains(pair.MemberRows, r => r is { Name: "Łukasz Wiśniewski", State: MembershipComparisonState.OnlyA });
    }

    [Fact]
    public async Task AGroupAndAUser_HaveNoMembersTab_AndTheMembersStayWithTheAttributes()
    {
        var (_, pair) = await OpenAsync(h => (h.Company.GroupIt, h.Company.JanKowalski));
        using var _ = pair;

        Assert.True(pair.HasResult);
        Assert.False(pair.IsGroup);
        Assert.False(pair.OffersMembershipCopy);
        Assert.Empty(pair.MemberRows);
        var member = pair.Row(Attr.Member);
        Assert.Equal(AttributeComparisonState.OnlyA, member.State);
        Assert.Contains("Łukasz Wiśniewski", member.ValueTextA, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddGroups_OpensTheWizardWithBothAccounts_AndReadsAgainAfterwards()
    {
        var (harness, pair) = await OpenAsync(h => (h.Company.JanKowalski, h.Company.PawelLewandowski));
        using var _ = pair;
        Assert.True(pair.CopyMembershipsToBCommand.CanExecute(null));
        Assert.True(pair.CopyMembershipsToACommand.CanExecute(null));

        // What the wizard does: it adds B (Paweł) to A's group.
        harness.Dialogs.WhileMembershipsOpen = async () =>
        {
            var current = harness.Session.GetValues(harness.Company.GroupIt, Attr.Member);
            harness.Session.SetValues(harness.Company.GroupIt, Attr.Member, [.. current, harness.Company.PawelLewandowski]);
            await Task.CompletedTask;
        };
        await pair.CopyMembershipsToBCommand.ExecuteAsync(null);
        await pair.Pending;

        var (source, targets) = Assert.Single(harness.Dialogs.MembershipRequests);
        Assert.Equal(harness.Company.JanKowalski, source);
        Assert.Equal([harness.Company.PawelLewandowski], targets);

        // Read again: B is in GG_IT now, so only B's group is still missing on A.
        Assert.False(pair.CopyMembershipsToBCommand.CanExecute(null));
        Assert.True(pair.CopyMembershipsToACommand.CanExecute(null));
        harness.Dialogs.WhileMembershipsOpen = null;
        await pair.CopyMembershipsToACommand.ExecuteAsync(null);
        await pair.Pending;
        Assert.Equal(harness.Company.PawelLewandowski, harness.Dialogs.MembershipRequests[1].Source);
        Assert.Equal([harness.Company.JanKowalski], harness.Dialogs.MembershipRequests[1].Targets);
    }

    [Fact]
    public async Task TwoComputers_MayUseTheWizard_ButWithoutGroupsOfTheirOwnThereIsNothingToAdd()
    {
        var (harness, pair) = await OpenAsync(h => (h.Company.Computer1, h.Company.Computer2));
        using var _ = pair;

        Assert.True(pair.OffersMembershipCopy);
        Assert.False(pair.CopyMembershipsToBCommand.CanExecute(null));
        Assert.False(pair.CopyMembershipsToACommand.CanExecute(null));
        Assert.Empty(harness.Dialogs.MembershipRequests);
    }

    [Fact]
    public async Task DifferentPrimaryGroups_AreNotAReasonToCopy()
    {
        var (_, pair) = await OpenAsync(h =>
        {
            // Neither is a direct member of anything: A's primary group is a group of its own, B's is Domain Users.
            var a = h.Builder.AddUser("Anna", "Nowak", h.Company.ItOu);
            var b = h.Builder.AddUser("Ewa", "Zielińska", h.Company.ItOu);
            SetPrimaryGroup(h, a, h.Builder.AddGroup("GG_Podstawowa", h.Company.GroupsOu));
            return (a, b);
        });
        using var _ = pair;

        Assert.Equal(
            [("Domain Users", MembershipComparisonState.OnlyB), ("GG_Podstawowa", MembershipComparisonState.OnlyA)],
            pair.MembershipRows.Select(r => (r.Name, r.State)).OrderBy(r => r.Name, StringComparer.Ordinal));
        Assert.False(pair.CopyMembershipsToBCommand.CanExecute(null));
        Assert.False(pair.CopyMembershipsToACommand.CanExecute(null));
    }

    [Fact]
    public async Task DomainUsersAsADirectGroup_IsNotAReasonToCopy()
    {
        var (_, pair) = await OpenAsync(h =>
        {
            // Both have the same other primary group; only A is also a member of Domain Users.
            var primary = h.Builder.AddGroup("GG_Podstawowa", h.Company.GroupsOu);
            var a = h.Builder.AddUser("Anna", "Nowak", h.Company.ItOu);
            var b = h.Builder.AddUser("Ewa", "Zielińska", h.Company.ItOu);
            SetPrimaryGroup(h, a, primary);
            SetPrimaryGroup(h, b, primary);
            h.Builder.AddMembers(h.Builder.DomainUsersDn, a);
            return (a, b);
        });
        using var _ = pair;

        Assert.Contains(pair.MembershipRows, r => r is { Name: "Domain Users", State: MembershipComparisonState.OnlyA });
        Assert.False(pair.CopyMembershipsToBCommand.CanExecute(null));
        Assert.False(pair.CopyMembershipsToACommand.CanExecute(null));
    }

    [Fact]
    public async Task AGroupThatIsTheTargetsPrimaryGroup_IsNotAReasonToCopy()
    {
        var (_, pair) = await OpenAsync(h =>
        {
            var group = h.Builder.AddGroup("GG_Podstawowa", h.Company.GroupsOu);
            var a = h.Builder.AddUser("Anna", "Nowak", h.Company.ItOu);
            var b = h.Builder.AddUser("Ewa", "Zielińska", h.Company.ItOu);
            h.Builder.AddMembers(group, a);
            SetPrimaryGroup(h, b, group);
            return (a, b);
        });
        using var _ = pair;

        // A is a direct member of the group, B holds it as the primary group: nothing for B; Domain Users is A's primary.
        Assert.Contains(pair.MembershipRows, r => r is { Name: "GG_Podstawowa", State: MembershipComparisonState.InBothDifferently });
        Assert.False(pair.CopyMembershipsToBCommand.CanExecute(null));
        Assert.False(pair.CopyMembershipsToACommand.CanExecute(null));
    }

    private static void SetPrimaryGroup(B2Harness harness, string account, string group) =>
        harness.Session.SetValues(
            account,
            Attr.PrimaryGroupId,
            AdConvert.GetRid(harness.Session.GetValues(group, Attr.ObjectSid).Single())!.Value.ToString(CultureInfo.InvariantCulture));

    [Fact]
    public async Task AGoneObject_IsNamed_AndTheTabsStayEmpty()
    {
        var (harness, pair) = await OpenAsync(h => (h.Company.JanKowalski, h.Company.PawelLewandowski));
        using var _ = pair;

        await harness.Session.DeleteAsync(harness.Company.PawelLewandowski, subtree: false, Ct);
        await pair.RefreshCommand.ExecuteAsync(null);
        await pair.Pending;

        Assert.False(pair.HasResult);
        Assert.Empty(pair.AttributeRows);
        Assert.Empty(pair.MembershipRows);
        Assert.False(pair.CopyAllCommand.CanExecute(null));
        Assert.False(pair.ExportCsvCommand.CanExecute(null));
        Assert.Equal(PageStatusKind.Attention, pair.Status.Current.Kind);
        Assert.Equal("“Paweł Lewandowski” no longer exists in contoso.test.", pair.Status.Current.Message);
    }

    [Fact]
    public async Task Stop_LeavesRefreshAsTheWayToCompareAgain()
    {
        var harness = await B2Harness.CreateAsync();
        using var pair = harness.Factory.CreateObjectComparisonPair(harness.Company.JanKowalski, harness.Company.PawelLewandowski);
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Session.BeforeOperationAsync = async _ =>
        {
            asked.TrySetResult();
            await release.Task.ConfigureAwait(false);
        };

        var run = pair.InitializeAsync();
        await asked.Task.WaitAsync(TimeSpan.FromSeconds(20), Ct);
        Assert.Equal("Comparing “Jan Kowalski” and “Paweł Lewandowski”…", pair.Status.Current.Message);
        pair.Status.CancelCommand.Execute(null);
        release.SetResult();
        await run.WaitAsync(TimeSpan.FromSeconds(20), Ct);
        await pair.Pending.WaitAsync(TimeSpan.FromSeconds(20), Ct);

        Assert.False(pair.HasResult);
        Assert.Equal(
            "Comparing “Jan Kowalski” was stopped: the tabs may not show everything. Press “Refresh” to compare again.",
            pair.Status.Current.Message);
        Assert.Same(pair.RefreshCommand, Assert.IsType<PageStatusAction>(pair.Status.Current.Action).Command);

        harness.Session.BeforeOperationAsync = null;
        await pair.RefreshCommand.ExecuteAsync(null);
        await pair.Pending;
        Assert.True(pair.HasResult);
    }

    [Fact]
    public async Task ASessionEnd_KeepsTheResult_AndStopsReading()
    {
        var (harness, pair) = await OpenAsync(h => (h.Company.JanKowalski, h.Company.PawelLewandowski));
        using var _ = pair;

        await harness.Sessions.DisconnectAsync();

        Assert.True(pair.IsSessionEnded);
        Assert.True(pair.SideA.IsEnded);
        Assert.True(pair.SideB.IsEnded);
        Assert.NotEmpty(pair.AttributeRows);
        Assert.False(pair.RefreshCommand.CanExecute(null));
        Assert.False(pair.CopyMembershipsToBCommand.CanExecute(null));
        Assert.False(pair.CopyMembershipsToACommand.CanExecute(null));
        Assert.True(pair.CopyAllCommand.CanExecute(null));
    }

    [Fact]
    public async Task InPolish_TheTitleAndTheTexts_ArePolish()
    {
        var (harness, pair) = await OpenAsync(h => (h.Company.JanKowalski, h.Company.PawelLewandowski), CultureInfo.GetCultureInfo("pl-PL"));
        using var _ = pair;

        Assert.Equal("Porównanie: Jan Kowalski i Paweł Lewandowski", pair.WindowTitle);
        Assert.Equal("Porównano obiekty „Jan Kowalski” i „Paweł Lewandowski”.", pair.Status.Current.Message);
        pair.CopyAllCommand.Execute(null);
        Assert.StartsWith("Sekcja\tAtrybut\tNazwa LDAP\tStan\tJan Kowalski\tPaweł Lewandowski", harness.Clipboard.Text!, StringComparison.Ordinal);
    }
}
