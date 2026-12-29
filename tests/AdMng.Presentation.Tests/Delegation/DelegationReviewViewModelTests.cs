using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Security;
using AdMng.Presentation.Delegation;
using AdMng.Presentation.Feedback;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Delegation;

/// <summary>The delegation review window (docs/dev/p6-delegation.md 4 and 7) over the delegation sample.</summary>
public class DelegationReviewViewModelTests
{
    private const string Everyone = "S-1-1-0";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DelegationEntryRowViewModel Row(DelegationReviewViewModel review, string objectDn, string sid) =>
        Assert.Single(review.Rows, r => Same(r.ObjectDn, objectDn) && r.Sid == sid);

    private static bool Same(string a, string b) => Core.Ldap.DistinguishedName.AreEqual(a, b);

    [Fact]
    public async Task NothingIsRead_UntilReview()
    {
        var bed = await DelegationTestBed.CreateAsync();
        bed.Session.ClearOperations();

        var review = bed.Review();
        await review.InitializeAsync();

        Assert.Empty(bed.Session.Operations);
        Assert.Empty(review.Rows);
        Assert.Null(review.RootDn);
        Assert.Equal("contoso.test", review.RootText);
        Assert.Equal("Delegation review – contoso.test", review.WindowTitle);
        Assert.Equal("Choose the root and press Review.", review.EmptyMessage);
        Assert.True(review.ReviewCommand.CanExecute(null));
        Assert.False(review.StopCommand.CanExecute(null));
        Assert.False(review.ExportCsvCommand.CanExecute(null));
        Assert.False(review.RemoveSelectedCommand.CanExecute(null));
    }

    [Theory]
    [InlineData("en-US", "Allow", "Delegation", "Owner", "Tier 0")]
    [InlineData("pl-PL", "Zezwalaj", "Delegacja", "Właściciel", "Warstwa 0")]
    public async Task TheReview_ListsTheDelegations_InTreeOrder_InTheLanguageOfTheWindow(
        string culture, string allow, string delegation, string owner, string tier0)
    {
        var bed = await DelegationTestBed.CreateAsync(culture);

        var review = await bed.ReadReviewAsync();

        Assert.True(review.HasResult);
        Assert.False(review.IsIncomplete);
        Assert.False(review.IsBusy);
        Assert.Empty(review.EmptyMessage);
        // Containers of the sample without a descriptor are counted and said.
        var unreadable = Assert.Single(review.Notes);
        Assert.Contains(culture == "pl-PL" ? "nie udało się odczytać" : "could not be read", unreadable.Text, StringComparison.Ordinal);
        var company = bed.Company;
        var helpdesk = bed.Sample.HelpdeskSid;
        var resets = review.Rows.Where(r => Same(r.ObjectDn, company.CompanyOu) && r.Sid == helpdesk).ToList();
        Assert.Equal(2, resets.Count);
        Assert.All(resets, r =>
        {
            Assert.Equal(@"CONTOSO\GG_Helpdesk", r.Principal);
            Assert.Equal(allow, r.AccessText);
            Assert.Equal(delegation, r.ClassText);
            Assert.True(r.CanSelect);
            Assert.Empty(r.BlockedReason);
            Assert.Equal("contoso.test/Firma", r.ObjectPath);
            Assert.False(r.IsTier0);
            Assert.Empty(r.Tier0Text);
        });

        var ownerRow = Row(review, company.ItOu, bed.Sample.JanSid);
        Assert.Equal(owner, ownerRow.AccessText);
        Assert.True(ownerRow.IsOwner);
        Assert.False(ownerRow.CanSelect);
        Assert.NotEmpty(ownerRow.BlockedReason);
        Assert.Empty(ownerRow.MaskText);

        var everyone = Row(review, company.GroupsOu, Everyone);
        Assert.Contains(culture == "pl-PL" ? "instalator systemu Windows" : "Windows setup", everyone.Note, StringComparison.Ordinal);
        var controllers = Row(review, bed.B2.Builder.DomainControllersDn, helpdesk);
        Assert.True(controllers.IsTier0);
        Assert.Equal(tier0, controllers.Tier0Text);

        // In the order of the tree: a container before what it holds, siblings by name.
        var order = review.Rows.Select(r => r.ObjectDn).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        int At(string dn) => order.FindIndex(o => Same(o, dn));
        Assert.True(At(bed.B2.Builder.DomainControllersDn) < At(company.CompanyOu));
        Assert.True(At(company.CompanyOu) < At(company.GroupsOu));
        Assert.True(At(company.GroupsOu) < At(company.ItOu));
        Assert.True(At(company.ItOu) < At(company.SalesOu));
        Assert.All(review.Rows, r => Assert.NotEmpty(r.AccessibleName));
        Assert.Contains(review.Rows.Count.ToString(CultureInfo.GetCultureInfo(culture)), review.Status.Current.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AllObjectsAndDefaults_AddTheObjectsAndTheClasses()
    {
        var bed = await DelegationTestBed.CreateAsync();
        var jan = bed.Company.JanKowalski;

        var defaults = await bed.ReadReviewAsync();
        Assert.DoesNotContain(defaults.Rows, r => Same(r.ObjectDn, jan));
        Assert.All(defaults.Rows, r => Assert.Equal("Delegation", r.ClassText));

        var all = await bed.ReadReviewAsync(allObjects: true, includeDefaults: true);
        Assert.Equal("Delegation", Row(all, jan, bed.Sample.HelpdeskSid).ClassText);
        var classes = all.Rows.Select(r => r.ClassText).Distinct(StringComparer.Ordinal).ToList();
        Assert.Contains("Schema default", classes);
        Assert.Contains("Managed setting", classes);
        Assert.Contains("Domain setup", classes);
        Assert.Contains("Built-in principal", classes);
        Assert.All(all.Rows.Where(r => r.ClassText != "Delegation"), r =>
        {
            Assert.False(r.CanSelect);
            Assert.NotEmpty(r.BlockedReason);
            r.IsSelected = true;
            Assert.False(r.IsSelected);
        });
    }

    [Fact]
    public async Task ARowOfAGroupPolicyObject_CannotBeChosen_AndSaysWhere()
    {
        var bed = await DelegationTestBed.CreateAsync();
        var gpo = bed.B2.Builder.AddGroupPolicy("Pulpit – ustawienia");
        bed.B2.Builder.SetSecurityDescriptor(
            gpo, $"{bed.B2.Builder.DomainSid}-{WellKnownRids.DomainAdmins}",
            new FakeAce(FakeAce.AccessAllowed, 0, DirectoryAccessMask.WriteProperty, bed.Sample.HelpdeskSid));

        var review = await bed.ReadReviewAsync();

        var row = Row(review, gpo, bed.Sample.HelpdeskSid);
        Assert.Equal("Group Policy Object", row.ObjectKindText);
        Assert.False(row.CanSelect);
        Assert.Equal("Group Policy object: use its Delegation or Scope tab, which also updates SYSVOL.", row.BlockedReason);
    }

    [Fact]
    public async Task TheRootIsAnOuOrTheDomain_FromThePickerOrTheStart()
    {
        var bed = await DelegationTestBed.CreateAsync();
        var review = bed.Review(bed.Company.ItOu);
        await review.InitializeAsync();
        Assert.Equal("contoso.test/Firma/Pracownicy/IT", review.RootText);
        Assert.True(review.UseDomainCommand.CanExecute(null));

        bed.Dialogs.PickedContainers.Enqueue(bed.B2.Builder.UsersDn);
        await review.PickRootCommand.ExecuteAsync(null);
        Assert.Equal(bed.Company.ItOu, review.RootDn);
        Assert.Equal("Choose an OU or the domain.", review.Status.Current.Message);

        bed.Dialogs.PickedContainers.Enqueue(bed.Company.SalesOu);
        await review.PickRootCommand.ExecuteAsync(null);
        Assert.Equal(bed.Company.SalesOu, review.RootDn);

        await review.ReviewCommand.ExecuteAsync(null);
        Assert.All(review.Rows, r => Assert.True(Same(r.ObjectDn, bed.Company.SalesOu) || r.ObjectDn.EndsWith(bed.Company.SalesOu, StringComparison.OrdinalIgnoreCase)));
        var summary = review.Status.Current.Message;
        Assert.Contains("contoso.test/Firma/Pracownicy/Sprzedaż", summary, StringComparison.Ordinal);

        // The rows shown stay those of the root that was read.
        review.UseDomainCommand.Execute(null);
        Assert.Null(review.RootDn);
        review.FilterText = "x";
        review.FilterText = string.Empty;
        Assert.Equal(summary, review.Status.Current.Message);
        bed.Dialogs.PickedContainers.Enqueue(bed.DomainDn);
        await review.PickRootCommand.ExecuteAsync(null);
        Assert.Null(review.RootDn);
    }

    [Fact]
    public async Task Filters_ByText_Principal_Access_AndTier0_AndGroupingByPrincipal()
    {
        var bed = await DelegationTestBed.CreateAsync();
        var review = await bed.ReadReviewAsync();
        var total = review.Rows.Count;

        review.FilterText = "sprzedaz";
        Assert.NotEmpty(review.Rows);
        Assert.All(review.Rows, r => Assert.Contains("Sprzedaż", r.ObjectPath, StringComparison.Ordinal));
        Assert.StartsWith($"Entries shown: {review.Rows.Count} of {total};", review.Status.Current.Message, StringComparison.Ordinal);

        review.FilterText = "nothing matches this";
        Assert.Empty(review.Rows);
        Assert.Equal("No entry matches the filters.", review.EmptyMessage);
        Assert.False(review.ExportCsvCommand.CanExecute(null));
        review.ClearFiltersCommand.Execute(null);
        Assert.Equal(total, review.Rows.Count);

        Assert.Equal("All principals", review.PrincipalChoices[0].Name);
        var helpdesk = Assert.Single(review.PrincipalChoices, c => c.Sid == bed.Sample.HelpdeskSid);
        review.SelectedPrincipal = helpdesk;
        Assert.Equal(helpdesk, review.SelectedPrincipal);
        Assert.All(review.Rows, r => Assert.Equal(bed.Sample.HelpdeskSid, r.Sid));

        // A list control that loses its selection writes null: the filter stays.
        review.SelectedPrincipal = null;
        Assert.Equal(helpdesk.Sid, review.PrincipalSid);

        review.PrincipalSid = null;
        review.AccessFilter = DelegationAccessFilter.Deny;
        Assert.NotEmpty(review.Rows);
        Assert.All(review.Rows, r => Assert.True(r.IsDeny));

        review.AccessFilter = DelegationAccessFilter.All;
        review.Tier0Only = true;
        Assert.NotEmpty(review.Rows);
        Assert.All(review.Rows, r => Assert.True(r.IsTier0));
        review.Tier0Only = false;

        review.IsGroupedByPrincipal = true;
        Assert.Equal(review.Rows.Select(r => r.Sid).Distinct(StringComparer.OrdinalIgnoreCase).Count(), review.Groups.Count);
        Assert.Equal(total, review.Groups.Sum(g => g.Rows.Count));
        var group = Assert.Single(review.Groups, g => g.Sid == bed.Sample.HelpdeskSid);
        Assert.Equal($"Entries: {group.Rows.Count}", group.Summary);
        review.IsGroupedByPrincipal = false;
        Assert.Empty(review.Groups);
    }

    [Fact]
    public async Task Grouping_WaitsForTheEndOfARead_AndAClosedGroupStaysClosed()
    {
        var bed = await DelegationTestBed.CreateAsync();
        var review = new DelegationReviewViewModel(bed.B2.Services, bed.B2.Engines) { PageSize = 2 };
        await review.InitializeAsync();
        review.IsGroupedByPrincipal = true;
        var groupsWhileReading = new List<int>();
        review.Rows.CollectionChanged += (_, _) =>
        {
            if (review.IsReading)
            {
                groupsWhileReading.Add(review.Groups.Count);
            }
        };

        await review.ReviewCommand.ExecuteAsync(null);

        Assert.True(groupsWhileReading.Count > 1);
        Assert.All(groupsWhileReading, count => Assert.Equal(0, count));
        Assert.Equal(review.Rows.Count, review.Groups.Sum(g => g.Rows.Count));

        var helpdesk = Assert.Single(review.Groups, g => g.Sid == bed.Sample.HelpdeskSid);
        Assert.True(helpdesk.IsExpanded);
        helpdesk.IsExpanded = false;
        review.AccessFilter = DelegationAccessFilter.Allow;

        var again = Assert.Single(review.Groups, g => g.Sid == bed.Sample.HelpdeskSid);
        Assert.NotSame(helpdesk, again);
        Assert.False(again.IsExpanded);
        Assert.All(review.Groups.Where(g => g != again), g => Assert.True(g.IsExpanded));
    }

    [Fact]
    public async Task ALanguageChange_ReTextsTheRows_AndKeepsTheFilters()
    {
        var bed = await DelegationTestBed.CreateAsync();
        var review = await bed.ReadReviewAsync();
        review.AccessFilter = DelegationAccessFilter.Allow;
        review.PrincipalSid = bed.Sample.HelpdeskSid;
        var raised = new List<string?>();
        review.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        var count = review.Rows.Count;

        bed.B2.Localizer.SetCulture(CultureInfo.GetCultureInfo("pl-PL"));

        Assert.Equal(DelegationAccessFilter.Allow, review.AccessFilter);
        Assert.Equal(bed.Sample.HelpdeskSid, review.PrincipalSid);
        Assert.Contains(nameof(DelegationReviewViewModel.AccessFilter), raised);
        Assert.Contains(nameof(DelegationReviewViewModel.PrincipalSid), raised);
        Assert.Equal("Wszystkie podmioty", review.PrincipalChoices[0].Name);
        Assert.Equal(count, review.Rows.Count);
        Assert.All(review.Rows, r => Assert.StartsWith("Zezwalaj", r.AccessText, StringComparison.Ordinal));
        Assert.Equal("Przegląd delegacji – contoso.test", review.WindowTitle);
    }

    [Fact]
    public async Task Stop_KeepsWhatWasRead_AndSaysTheListIsNotComplete()
    {
        var bed = await DelegationTestBed.CreateAsync();
        var review = new DelegationReviewViewModel(bed.B2.Services, bed.B2.Engines) { PageSize = 2 };
        await review.InitializeAsync();
        var full = (await bed.ReadReviewAsync()).Rows.Count;
        review.Rows.CollectionChanged += (_, _) =>
        {
            if (review.StopCommand.CanExecute(null))
            {
                review.StopCommand.Execute(null);
            }
        };

        await review.ReviewCommand.ExecuteAsync(null);

        Assert.True(review.IsIncomplete);
        Assert.True(review.HasResult);
        Assert.False(review.IsBusy);
        Assert.InRange(review.Rows.Count, 1, full - 1);
        Assert.Equal("Stopped. The list is not complete.", review.Status.Current.Message);
        Assert.Contains(review.Notes, n => n.Text == "The list is not complete." && n.IsWarning);
        Assert.True(review.ReviewCommand.CanExecute(null));
    }

    [Fact]
    public async Task TheRowLimit_EndsTheReview_AndSaysSo()
    {
        var bed = await DelegationTestBed.CreateAsync();
        var review = new DelegationReviewViewModel(bed.B2.Services, bed.B2.Engines) { RowLimit = 3 };
        await review.InitializeAsync();

        await review.ReviewCommand.ExecuteAsync(null);

        Assert.Equal(3, review.Rows.Count);
        Assert.True(review.IsIncomplete);
        Assert.Contains(review.Notes, n => n.Text.StartsWith("The review stops at 3 entries", StringComparison.Ordinal));
        Assert.Equal(PageStatusKind.Attention, review.Status.Current.Kind);
    }

    [Fact]
    public async Task AFailedRead_IsAnError_AndTheListIsNotComplete()
    {
        var bed = await DelegationTestBed.CreateAsync();
        var review = bed.Review();
        await review.InitializeAsync();
        bed.Session.FailNext(FakeOperationKind.Search, null, DirectoryErrorKind.ServerUnavailable, times: 10);

        await review.ReviewCommand.ExecuteAsync(null);

        Assert.True(review.IsIncomplete);
        Assert.Equal(PageStatusKind.Error, review.Status.Current.Kind);
        Assert.Equal("The list is not complete.", review.EmptyMessage);
        Assert.False(review.IsBusy);
    }

    [Fact]
    public async Task TheSessionEnding_DropsTheRows()
    {
        var bed = await DelegationTestBed.CreateAsync();
        var review = await bed.ReadReviewAsync();
        Assert.NotEmpty(review.Rows);

        await bed.B2.Sessions.DisconnectAsync();

        Assert.True(review.IsSessionEnded);
        Assert.Empty(review.Rows);
        Assert.Empty(review.Groups);
        Assert.False(review.HasResult);
        Assert.False(review.ReviewCommand.CanExecute(null));
        Assert.False(review.ExportCsvCommand.CanExecute(null));
        Assert.False(review.RemoveSelectedCommand.CanExecute(null));
    }

    [Fact]
    public async Task Removing_ADomainPrincipalsEntry_PlansItInThePreview_WithoutATypedQuestion_AndReadsTheObjectAgain()
    {
        var bed = await DelegationTestBed.CreateAsync();
        var review = await bed.ReadReviewAsync();
        var sales = bed.Company.SalesOu;
        var row = review.Rows.First(r => Same(r.ObjectDn, bed.Company.CompanyOu) && r.Sid == bed.Sample.HelpdeskSid);
        var other = review.Rows.Last(r => Same(r.ObjectDn, bed.Company.CompanyOu) && r.Sid == bed.Sample.HelpdeskSid);
        var total = review.Rows.Count;

        row.IsSelected = true;
        other.IsSelected = true;
        Assert.Equal(2, review.SelectedCount);
        Assert.Equal("Remove selected (2)…", review.RemoveText);
        Assert.True(review.RemoveSelectedCommand.CanExecute(null));

        bool? byEnter = null;
        bed.Dialogs.PlayDelegationPreview = async preview =>
        {
            byEnter = preview.IsExecuteDefault;
            Assert.Equal(2, preview.Rows.Count);
            Assert.All(preview.Rows, r => Assert.Equal(@"CONTOSO\GG_Helpdesk", r.Attribute));
            await DelegationTestBed.ExecuteAsync(preview);
        };
        bed.Session.ClearOperations();
        await review.RemoveSelectedCommand.ExecuteAsync(null);

        Assert.False(byEnter);
        Assert.Empty(bed.Dialogs.TypedConfirmations);
        Assert.DoesNotContain(bed.Explicit(bed.Company.CompanyOu), a => a.Sid == bed.Sample.HelpdeskSid);
        Assert.DoesNotContain(review.Rows, r => Same(r.ObjectDn, bed.Company.CompanyOu) && r.Sid == bed.Sample.HelpdeskSid);
        Assert.Equal(total - 2, review.Rows.Count);
        Assert.Contains(review.Rows, r => Same(r.ObjectDn, sales));
        Assert.False(review.IsBusy);
        Assert.Equal(0, review.SelectedCount);
    }

    [Fact]
    public async Task Removing_AnEntryOfEveryone_AsksTheDomainName_ForTheRunAndItsUndo()
    {
        var bed = await DelegationTestBed.CreateAsync();
        var review = await bed.ReadReviewAsync();
        var groups = bed.Company.GroupsOu;
        var before = bed.Explicit(groups).Count;
        Row(review, groups, Everyone).IsSelected = true;
        bed.Dialogs.TypedConfirmAnswers.Enqueue(true);
        bed.Dialogs.TypedConfirmAnswers.Enqueue(true);
        bed.Dialogs.PlayDelegationPreview = preview => DelegationTestBed.ExecuteAsync(preview, undo: true);

        await review.RemoveSelectedCommand.ExecuteAsync(null);

        Assert.Equal(2, bed.Dialogs.TypedConfirmations.Count);
        Assert.All(bed.Dialogs.TypedConfirmations, c => Assert.Equal("contoso.test", c.Expected));
        Assert.Contains("Remove delegation entries", bed.Dialogs.TypedConfirmations[0].Message, StringComparison.Ordinal);
        Assert.StartsWith("Undoing", bed.Dialogs.TypedConfirmations[1].Message, StringComparison.Ordinal);

        // Undone: the entry is back, and the list shows it again.
        Assert.Equal(before, bed.Explicit(groups).Count);
        Assert.NotNull(Row(review, groups, Everyone));
    }

    [Fact]
    public async Task ThePreview_NamesAWellKnownTrusteeAsTheListDoes()
    {
        var bed = await DelegationTestBed.CreateAsync("pl-PL");
        var review = await bed.ReadReviewAsync();
        var system = Row(review, bed.Company.CompanyOu, "S-1-5-18");
        var everyone = Row(review, bed.Company.GroupsOu, Everyone);
        system.IsSelected = true;
        everyone.IsSelected = true;
        IReadOnlyList<string> trustees = [];
        bed.Dialogs.PlayDelegationPreview = preview =>
        {
            trustees = [.. preview.Rows.Select(r => r.Attribute).Order(StringComparer.Ordinal)];
            return Task.CompletedTask;
        };

        await review.RemoveSelectedCommand.ExecuteAsync(null);

        Assert.Equal(new[] { system.Principal, everyone.Principal }.Order(StringComparer.Ordinal), trustees);
        Assert.Equal("SYSTEM", system.Principal);
        Assert.Equal("Wszyscy", everyone.Principal);
    }

    [Fact]
    public async Task EntriesThatAreGoneAlready_AreSaid_AndTheObjectIsReadAgain()
    {
        var bed = await DelegationTestBed.CreateAsync();
        var review = await bed.ReadReviewAsync();
        var groups = bed.Company.GroupsOu;
        Row(review, groups, Everyone).IsSelected = true;
        bed.B2.Builder.SetSecurityDescriptor(groups, $"{bed.B2.Builder.DomainSid}-512");

        await review.RemoveSelectedCommand.ExecuteAsync(null);

        Assert.Empty(bed.Dialogs.DelegationPreviews);
        Assert.Contains(bed.B2.Notifications.Items, n => n.Message == "Nothing to remove: the entries are already gone.");
        Assert.DoesNotContain(review.Rows, r => Same(r.ObjectDn, groups));
    }

    [Fact]
    public async Task APreviewClosedWithoutRunning_ChangesNothing()
    {
        var bed = await DelegationTestBed.CreateAsync();
        var review = await bed.ReadReviewAsync();
        var row = Row(review, bed.Company.GroupsOu, Everyone);
        row.IsSelected = true;
        bed.Session.ClearOperations();

        await review.RemoveSelectedCommand.ExecuteAsync(null);

        Assert.Single(bed.Dialogs.DelegationPreviews);
        Assert.DoesNotContain(bed.Session.Operations, o => o.Kind == FakeOperationKind.Modify);
        Assert.Contains(row, review.Rows);
        Assert.True(row.IsSelected);
    }

    [Fact]
    public async Task AChangedDacl_IsAConflict_AndTheObjectIsReadAgain()
    {
        var bed = await DelegationTestBed.CreateAsync();
        var review = await bed.ReadReviewAsync();
        var groups = bed.Company.GroupsOu;
        Row(review, groups, Everyone).IsSelected = true;
        bed.Dialogs.TypedConfirmAnswers.Enqueue(true);
        bed.Dialogs.PlayDelegationPreview = async preview =>
        {
            bed.B2.Builder.AddExplicitAces(groups, new FakeAce(FakeAce.AccessAllowed, 0, 0x4, bed.Sample.HelpdeskSid));
            await DelegationTestBed.ExecuteAsync(preview);
            Assert.False(preview.ChangedDirectory);
        };

        await review.RemoveSelectedCommand.ExecuteAsync(null);

        Assert.NotNull(Row(review, groups, Everyone));
        Assert.NotNull(Row(review, groups, bed.Sample.HelpdeskSid));
    }

    [Fact]
    public async Task HiddenRows_AreNotRemoved()
    {
        var bed = await DelegationTestBed.CreateAsync();
        var review = await bed.ReadReviewAsync();
        Row(review, bed.Company.GroupsOu, Everyone).IsSelected = true;

        review.FilterText = "Firma/Pracownicy/IT";

        Assert.Equal(0, review.SelectedCount);
        Assert.False(review.RemoveSelectedCommand.CanExecute(null));
        Assert.Equal("Remove selected…", review.RemoveText);
        review.ClearFiltersCommand.Execute(null);
        Assert.Equal(1, review.SelectedCount);
    }

    [Fact]
    public async Task TheCsvFile_HoldsTheRowsAsFiltered_WithFormulaProtection()
    {
        var bed = await DelegationTestBed.CreateAsync("pl-PL");
        var ou = bed.B2.Builder.AddOu("=1+1", bed.Company.CompanyOu);
        bed.B2.Builder.SetSecurityDescriptor(
            ou, $"{bed.B2.Builder.DomainSid}-512", new FakeAce(FakeAce.AccessAllowed, 0, 0x4, bed.Sample.HelpdeskSid));
        var review = await bed.ReadReviewAsync();
        review.PrincipalSid = bed.Sample.HelpdeskSid;
        var path = Path.Combine(Path.GetTempPath(), $"admng-delegation-{Guid.NewGuid():N}.csv");
        bed.B2.Files.NextSavePath = path;
        try
        {
            await review.ExportCsvCommand.ExecuteAsync(null);

            var lines = (await File.ReadAllTextAsync(path, Ct)).Split('\n', StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(review.Rows.Count + 1, lines.Length);
            Assert.StartsWith("Obiekt (nazwa wyróżniająca);Obiekt;Rodzaj;Podmiot;SID;", lines[0].TrimStart('﻿'), StringComparison.Ordinal);
            Assert.Contains(lines, l => l.Contains(";'=1+1;", StringComparison.Ordinal));
            Assert.All(lines.Skip(1), l => Assert.Contains(bed.Sample.HelpdeskSid, l, StringComparison.Ordinal));
            Assert.Contains("Delegacje contoso.test", bed.B2.Files.LastDefaultFileName, StringComparison.Ordinal);
            Assert.Contains(bed.B2.Notifications.Items, n => n.Message.StartsWith("Wyeksportowano", StringComparison.Ordinal));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task AnExportOfAnIncompleteList_WarnsAboutIt()
    {
        var bed = await DelegationTestBed.CreateAsync();
        var review = new DelegationReviewViewModel(bed.B2.Services, bed.B2.Engines) { RowLimit = 2 };
        await review.InitializeAsync();
        await review.ReviewCommand.ExecuteAsync(null);
        var path = Path.Combine(Path.GetTempPath(), $"admng-delegation-{Guid.NewGuid():N}.csv");
        bed.B2.Files.NextSavePath = path;
        try
        {
            await review.ExportCsvCommand.ExecuteAsync(null);

            var warning = Assert.Single(bed.B2.Notifications.Items, n => n.Message.Contains("not complete", StringComparison.Ordinal));
            Assert.Equal(Services.NotificationSeverity.Warning, warning.Severity);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
