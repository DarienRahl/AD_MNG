using System.Buffers.Binary;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Security;
using AdMng.Core.SecurityView;
using AdMng.Presentation.Computers;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using AdMng.Presentation.SecurityView;
using AdMng.Presentation.Tests.BulkCreate;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;
using AclGuids = AdMng.Testing.FakeDirectoryBuilder.AclGuids;
using static AdMng.Presentation.Tests.SecurityView.SecurityViewHarness;

namespace AdMng.Presentation.Tests.SecurityView;

/// <summary>The Security view of an object (p5-security-view.md 4): texts, filter, grouping, the steps of the read and CSV.</summary>
public class SecurityPageViewModelTests
{
    private const byte ContainerInherit = SecurityDescriptorAce.ContainerInheritFlag;
    private const string Everyone = "S-1-1-0";
    private const string Self = "S-1-5-10";
    private const string AuthenticatedUsers = "S-1-5-11";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// The OU Firma gives the group GG_IT the right to reset the passwords of users below it, and Jan Kowalski holds that
    /// entry, a deny of the deletion for Everyone and a write of every property for Authenticated Users.
    /// </summary>
    private static async Task<SecurityViewHarness> CreateJanAsync(string culture = "en-US")
    {
        var harness = await SecurityViewHarness.CreateAsync(culture);
        var company = harness.Company;
        var reset = Allow(0x100, harness.Sid(company.GroupIt), ContainerInherit, ExtendedRightIds.ResetPassword, AclGuids.User);
        harness.AddAces(company.CompanyOu, reset);
        harness.AddAces(
            company.JanKowalski,
            Deny(0x10040, Everyone),
            Inherited(reset),
            Allow(0x20, AuthenticatedUsers));
        return harness;
    }

    private static PermissionEntryRowViewModel Row(SecurityPageViewModel page, int position) =>
        Assert.Single(page.Rows, r => r.Position == position);

    [Fact]
    public async Task Activate_ShowsOwnerEveryEntry_NamesScopeAndSource()
    {
        var harness = await CreateJanAsync();
        var company = harness.Company;
        harness.Session.ClearOperations();

        var page = await harness.OpenAsync(company.JanKowalski);

        Assert.Null(page.Error);
        Assert.Empty(page.Notes);
        Assert.False(page.IsLoading);
        Assert.Equal(harness.Admins, page.OwnerSid);
        Assert.Equal("Permissions are inherited from the parent", page.InheritanceText);
        Assert.False(page.IsProtected);
        Assert.Null(page.OwnerRiskText);
        var expected = 3 + harness.B2.Builder.DefaultDacl(Core.Model.ObjectKind.User).Count;
        Assert.Equal(expected, page.Rows.Count);
        Assert.Equal(expected, page.TotalCount);
        Assert.Equal(Enumerable.Range(0, expected), page.Rows.Select(r => r.Position));
        Assert.Equal($"Entries: {expected}", page.Status.Current.Message);

        var deny = Row(page, 0);
        Assert.Equal(("Everyone", "Deny", "delete subtree, delete"), (deny.Principal, deny.AccessText, deny.Rights));
        Assert.Equal(("This object only", "No", string.Empty), (deny.AppliesTo, deny.InheritedText, deny.InheritedFrom));
        Assert.Equal("Protect object from accidental deletion", deny.SettingText);
        Assert.Equal((string.Empty, "0x00010040"), (deny.RiskText, deny.MaskText));

        var reset = Row(page, 1);
        Assert.Equal(("CONTOSO\\GG_IT", "Allow", "reset password"), (reset.Principal, reset.AccessText, reset.Rights));
        Assert.Equal((company.GroupIt, Core.Model.ObjectKind.Group), (reset.PrincipalDn, reset.PrincipalKind));
        Assert.Equal("This object and descendant “User” objects", reset.AppliesTo);
        Assert.Equal(("Yes", "Firma", company.CompanyOu), (reset.InheritedText, reset.InheritedFrom, reset.InheritedFromDn));
        Assert.Equal("00299570-246d-11d0-a768-00aa006e0529", reset.ObjectTypeText);

        var write = Row(page, 2);
        Assert.Equal(("Authenticated Users", "write all properties"), (write.Principal, write.Rights));
        Assert.Equal("High: may write all properties", write.RiskText);
        Assert.True(write.IsRisky);

        var self = page.Rows.First(r => r.Sid == Self);
        Assert.Equal("SELF", self.Principal);

        // The inherited entry of the class default has no matching entry above.
        var admins = page.Rows[^1];
        Assert.Equal(("Yes", "Source not determined", null), (admins.InheritedText, admins.InheritedFrom, admins.InheritedFromDn));

        var settings = page.Settings.ToDictionary(s => s.Name, s => s.State);
        Assert.Equal(2, settings.Count);
        // The object's entry is there, the one of the OU is not: partly set, and the reason is shown.
        Assert.Equal("Partly set", settings["Protect object from accidental deletion"]);
        Assert.NotNull(page.Settings.Single(s => s.State == "Partly set").Reason);
        Assert.Equal("Off", settings["User cannot change password"]);

        // Only reads, no global catalog for a trustee of the own domain or a well-known one.
        Assert.Empty(harness.Session.Writes);
        Assert.Equal(0, harness.B2.Connector.GlobalCatalogConnectCount);
    }

    [Fact]
    public async Task Activate_InPolish_UsesPolishTexts()
    {
        var harness = await CreateJanAsync("pl-PL");

        var page = await harness.OpenAsync(harness.Company.JanKowalski);

        Assert.Equal("Zabezpieczenia", page.Title);
        Assert.Equal("Uprawnienia są dziedziczone z obiektu nadrzędnego", page.InheritanceText);
        var deny = Row(page, 0);
        Assert.Equal(("Wszyscy", "Odmawiaj", "Tylko ten obiekt", "Nie"), (deny.Principal, deny.AccessText, deny.AppliesTo, deny.InheritedText));
        Assert.Equal("Chroń obiekt przed przypadkowym usunięciem", deny.SettingText);
        var reset = Row(page, 1);
        Assert.Equal("resetowanie hasła", reset.Rights);
        Assert.Equal("Ten obiekt i obiekty podrzędne klasy „Użytkownik”", reset.AppliesTo);
        var write = Row(page, 2);
        Assert.Equal("Użytkownicy uwierzytelnieni", write.Principal);
        Assert.Equal("Wysokie: może zapisywać wszystkie właściwości", write.RiskText);
        Assert.Equal("Nie ustalono źródła", page.Rows[^1].InheritedFrom);
        Assert.Equal($"Wpisy: {page.TotalCount}", page.Status.Current.Message);
        Assert.Contains(page.AccessChoices, c => c is { Value: SecurityAccessFilter.Deny, Text: "Tylko odmowy" });
        Assert.Equal("Wszystkie podmioty", page.PrincipalChoices[0].Name);
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("pl-PL")]
    public async Task ObjectTypes_AreNamed_AsTheRightUsesThem(string culture)
    {
        var harness = await SecurityViewHarness.CreateAsync(culture);
        var company = harness.Company;
        var sid = harness.Sid(company.GroupIt);
        var unknown = new Guid("11111111-2222-3333-4444-555555555555");
        var department = harness.AttributeGuid("department");
        var members = new Guid("bc0ac240-79a9-11d0-9020-00c04fc2d4cf"); // the Membership property set
        var reanimate = new Guid("45ec5156-db7e-47bb-b53f-dbeb2d03c40f");
        var computer = AclGuids.Computer;
        var self = AclGuids.SelfMembership; // the GUID of the member attribute too
        harness.AddAces(
            company.SalesOu,
            Allow(0x30, sid, objectType: department),
            Allow(0x03, sid, objectType: computer),
            Allow(0x08, sid, objectType: self),
            Allow(0x10, sid, objectType: self),
            Allow(0x100, sid, objectType: reanimate),
            Allow(0x100, sid, objectType: unknown),
            Allow(0x20, sid, objectType: members),
            Allow(0xF01FF, sid, objectType: computer),
            Allow(0x20, sid, ContainerInherit | SecurityDescriptorAce.InheritOnlyFlag, department, computer),
            Allow(0x20, sid, ContainerInherit | SecurityDescriptorAce.NoPropagateInheritFlag));

        var page = await harness.OpenAsync(company.SalesOu);

        var rights = page.Rows.Take(10).Select(r => r.Rights).ToList();
        var scopes = page.Rows.Take(10).Select(r => r.AppliesTo).ToList();
        if (culture == "en-US")
        {
            Assert.Equal("read “Department (department)”, write “Department (department)”", rights[0]);
            Assert.Equal("create “Computer” objects, delete “Computer” objects", rights[1]);
            Assert.Equal("validated write “Add or remove self as member”", rights[2]);
            Assert.StartsWith("read “", rights[3], StringComparison.Ordinal);
            Assert.Contains("(member)", rights[3], StringComparison.Ordinal);
            Assert.Equal("extended right “Reanimate deleted objects”", rights[4]);
            Assert.Equal($"extended right {unknown:D}", rights[5]);
            Assert.Equal("write “Group membership”", rights[6]);
            Assert.NotEqual("full control", rights[7]);
            Assert.Contains("create “Computer” objects", rights[7], StringComparison.Ordinal);
            Assert.StartsWith("extended right (class “Computer”), read (class “Computer”), ", rights[7], StringComparison.Ordinal);
            Assert.DoesNotContain("bf967a86", rights[7], StringComparison.OrdinalIgnoreCase);
            Assert.Equal("Descendant “Computer” objects", scopes[8]);
            Assert.Equal("This object and child objects", scopes[9]);
        }
        else
        {
            Assert.Equal("odczyt „Dział (department)”, zapis „Dział (department)”", rights[0]);
            Assert.Equal("tworzenie obiektów klasy „Komputer”, usuwanie obiektów klasy „Komputer”", rights[1]);
            Assert.Equal("sprawdzony zapis „Dodawanie lub usuwanie siebie jako członka”", rights[2]);
            Assert.StartsWith("odczyt „", rights[3], StringComparison.Ordinal);
            Assert.Equal("prawo rozszerzone „Przywracanie usuniętych obiektów”", rights[4]);
            Assert.Equal($"prawo rozszerzone {unknown:D}", rights[5]);
            Assert.Equal("zapis „Członkostwo w grupie”", rights[6]);
            Assert.NotEqual("pełna kontrola", rights[7]);
            Assert.StartsWith("prawo rozszerzone (klasa „Komputer”), odczyt (klasa „Komputer”), ", rights[7], StringComparison.Ordinal);
            Assert.DoesNotContain("bf967a86", rights[7], StringComparison.OrdinalIgnoreCase);
            Assert.Equal("Obiekty podrzędne klasy „Komputer”", scopes[8]);
            Assert.Equal("Ten obiekt i bezpośrednie obiekty podrzędne", scopes[9]);
        }
    }

    [Fact]
    public void AceText_WithoutALookup_KeepsThePreviewTexts()
    {
        var localizer = new ResxLocalizer(System.Globalization.CultureInfo.GetCultureInfo("en-US"));
        var spec = new AceSpec { Qualifier = AceQualifier.Allow, Mask = 0x03, TrusteeSid = Everyone, ObjectType = AclGuids.Computer };

        Assert.Equal("create child objects, delete child objects", AceText.Rights(spec, localizer));
        Assert.Equal(
            "create “x” objects, delete “x” objects",
            AceText.Rights(spec, localizer, (_, use) => use == AceObjectTypeUse.ChildClass ? "“x”" : null));
    }

    [Fact]
    public async Task ManagedSettings_AreNamed_WithTheStateOfTheCheckBoxes()
    {
        var harness = await SecurityViewHarness.CreateAsync();
        var company = harness.Company;
        var jan = harness.Sid(company.JanKowalski);
        harness.AddAces(company.GroupIt, Allow(0x20, jan, objectType: PermissionOptionRules.MemberAttribute));
        harness.AddAces(company.ItOu, Deny(0x2, Everyone), Deny(0x10040, Everyone));

        var group = await harness.OpenAsync(company.GroupIt);
        var unit = await harness.OpenAsync(company.ItOu);

        Assert.Equal("Manager can update membership list", group.Rows[0].SettingText);
        Assert.Contains(group.Settings, s => s is { Name: "Manager can update membership list", State: "On" });
        Assert.Equal("Protect child objects from accidental deletion", unit.Rows[0].SettingText);
        Assert.Equal("Protect object from accidental deletion", unit.Rows[1].SettingText);
    }

    [Fact]
    public async Task ABroadOwnerAndDisabledInheritance_AreSaid()
    {
        var harness = await SecurityViewHarness.CreateAsync();
        var jan = harness.Company.JanKowalski;
        var descriptor = FakeSecurityDescriptor.Build(Everyone, Everyone, harness.B2.Builder.DefaultDacl(Core.Model.ObjectKind.User));
        var control = BinaryPrimitives.ReadUInt16LittleEndian(descriptor.AsSpan(2));
        BinaryPrimitives.WriteUInt16LittleEndian(descriptor.AsSpan(2), (ushort)(control | 0x1000)); // SE_DACL_PROTECTED
        harness.Session.SetValues(jan, Attr.NtSecurityDescriptor, descriptor);

        var page = await harness.OpenAsync(jan);

        Assert.Equal("Everyone", page.OwnerName);
        Assert.Equal(PermissionRiskLevel.High, page.OwnerRiskLevel);
        Assert.Equal("High: the owner is a group that nearly everybody belongs to", page.OwnerRiskText);
        Assert.True(page.IsProtected);
        Assert.Equal("Inheritance from the parent is disabled", page.InheritanceText);
    }

    [Fact]
    public async Task TheFilter_AndTheGrouping()
    {
        var harness = await CreateJanAsync();
        var page = await harness.OpenAsync(harness.Company.JanKowalski);
        var all = page.Rows.Count;

        page.FilterText = "gg_it";
        Assert.Equal([1], page.Rows.Select(r => r.Position));
        Assert.Equal($"Entries shown: 1 of {all}", page.Status.Current.Message);

        page.FilterText = "reset password";
        Assert.Equal([1], page.Rows.Select(r => r.Position));

        page.FilterText = string.Empty;
        page.AccessFilter = SecurityAccessFilter.Deny;
        Assert.All(page.Rows, r => Assert.True(r.IsDeny));
        Assert.Contains(page.Rows, r => r.Position == 0);

        page.AccessFilter = SecurityAccessFilter.Allow;
        Assert.DoesNotContain(page.Rows, r => r.IsDeny);

        page.AccessFilter = SecurityAccessFilter.All;
        page.RiskyOnly = true;
        Assert.Equal([2], page.Rows.Select(r => r.Position));

        page.RiskyOnly = false;
        page.ShowInherited = false;
        Assert.DoesNotContain(page.Rows, r => r.IsInherited);
        Assert.Equal(2, all - page.Rows.Count); // the reset password and the admins entry

        page.ShowInherited = true;
        page.PrincipalSid = Everyone;
        Assert.All(page.Rows, r => Assert.Equal("Everyone", r.Principal));
        page.PrincipalSid = null;
        Assert.Equal(all, page.Rows.Count);
        Assert.Empty(page.Groups);

        page.IsGroupedByPrincipal = true;
        Assert.Equal(all, page.Groups.Sum(g => g.Rows.Count));
        Assert.Equal(page.Groups.Select(g => g.Name).Order(StringComparer.Create(harness.B2.Localizer.Culture, true)), page.Groups.Select(g => g.Name));
        var everyone = Assert.Single(page.Groups, g => g.Sid == Everyone);
        Assert.Equal((2, 1, 1), (everyone.Rows.Count, everyone.AllowCount, everyone.DenyCount));
        Assert.Equal("Allow: 1, deny: 1", everyone.Summary);
        var users = Assert.Single(page.Groups, g => g.Sid == AuthenticatedUsers);
        Assert.Equal((PermissionRiskLevel.High, "High"), (users.RiskLevel, users.RiskText));

        page.RiskyOnly = true;
        Assert.Equal([AuthenticatedUsers], page.Groups.Select(g => g.Sid));
    }

    [Fact]
    public async Task TheFilter_IgnoresCaseAndDiacritics_InPolish_AndFindsAPrincipalByItsName()
    {
        var harness = await SecurityViewHarness.CreateAsync("pl-PL");
        var company = harness.Company;
        var user = harness.B2.Builder.AddUser("Łucja", "Żółć", company.EmployeesOu);
        harness.AddAces(company.JanKowalski, Allow(0x10, harness.Sid(user)), Allow(0x40000, AuthenticatedUsers));
        var page = await harness.OpenAsync(company.JanKowalski);
        Assert.Equal(("CONTOSO\\lucja.zolc", "Łucja Żółć"), (Row(page, 0).Principal, Row(page, 0).PrincipalName));

        foreach (var text in new[] { "żółć", "ŁUCJA", "lucja zolc", "lucja.zolc" })
        {
            page.FilterText = text;
            Assert.Equal([0], page.Rows.Select(r => r.Position));
        }

        foreach (var text in new[] { "uzytkownicy uwierzytelnieni", "Użytkownicy uwierzytelnieni" })
        {
            page.FilterText = text;
            Assert.Equal([1], page.Rows.Where(r => r.Sid == AuthenticatedUsers && r.Position < 2).Select(r => r.Position));
        }

        page.FilterText = "modyfikowanie uprawnien";
        Assert.Contains(page.Rows, r => r.Position == 1);
        Assert.DoesNotContain(page.Rows, r => r.Position == 0);
    }

    [Fact]
    public async Task ThePrincipalChoice_SurvivesARefresh()
    {
        var harness = await CreateJanAsync();
        var page = await harness.OpenAsync(harness.Company.JanKowalski);
        var sid = harness.Sid(harness.Company.GroupIt);
        page.PrincipalSid = sid;
        Assert.Equal([1], page.Rows.Select(r => r.Position));

        await page.RefreshCommand.ExecuteAsync(null);

        Assert.Equal(sid, page.PrincipalSid);
        Assert.Equal([1], page.Rows.Select(r => r.Position));
        Assert.Contains(page.PrincipalChoices, c => c.Name == "CONTOSO\\GG_IT" && c.Sid == sid);
    }

    [Fact]
    public async Task TheListIsShown_BeforeTheNamesAndTheSourcesArrive()
    {
        var harness = await CreateJanAsync();
        var company = harness.Company;
        var names = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Session.BeforeOperationAsync = op =>
            op.Search?.Filter.Contains("objectSid", StringComparison.Ordinal) == true ? names.Task : Task.CompletedTask;
        var page = await harness.PageAsync(company.JanKowalski);

        var reading = page.ActivateAsync();
        await B2Harness.WaitUntilAsync(() => page.Status.Current.Message.StartsWith("Reading the names", StringComparison.Ordinal));

        Assert.True(page.IsLoading);
        Assert.NotEmpty(page.Rows);
        Assert.Equal(harness.Sid(company.GroupIt), Row(page, 1).Principal);
        Assert.Equal(string.Empty, Row(page, 1).InheritedFrom);
        Assert.False(page.ExportCommand.CanExecute(null));

        names.SetResult();
        await reading;

        Assert.Equal("CONTOSO\\GG_IT", Row(page, 1).Principal);
        Assert.Equal("Firma", Row(page, 1).InheritedFrom);
        Assert.True(page.ExportCommand.CanExecute(null));
    }

    [Fact]
    public async Task Stop_KeepsTheList_AndSaysThatPartsAreMissing()
    {
        var harness = await CreateJanAsync();
        var company = harness.Company;
        var ancestor = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Session.BeforeOperationAsync = op =>
            op.Search is { SecurityDescriptorParts: not SecurityDescriptorRights.None } && op.DistinguishedName == company.CompanyOu
                ? ancestor.Task
                : Task.CompletedTask;
        var page = await harness.PageAsync(company.JanKowalski);

        var reading = page.ActivateAsync();
        await B2Harness.WaitUntilAsync(() => page.Status.Current.Message.StartsWith("Looking for the objects", StringComparison.Ordinal));
        page.Status.CancelCommand.Execute(null);
        ancestor.SetResult();
        await reading;

        Assert.NotEmpty(page.Rows);
        Assert.Equal("CONTOSO\\GG_IT", Row(page, 1).Principal);
        Assert.Equal(string.Empty, Row(page, 1).InheritedFrom);
        Assert.Equal(PageStatusKind.Attention, page.Status.Current.Kind);
        Assert.StartsWith("Reading the “Security” tab was stopped", page.Status.Current.Message, StringComparison.Ordinal);
        var note = Assert.Single(page.Notes);
        Assert.True(note.IsWarning);
        Assert.StartsWith("The read was stopped", note.Text, StringComparison.Ordinal);
        Assert.False(page.IsLoading);
    }

    [Fact]
    public async Task TheEndOfTheSession_EndsTheReadSilently_AndNothingMoreIsRead()
    {
        var harness = await CreateJanAsync();
        var names = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Session.BeforeOperationAsync = op =>
            op.Search?.Filter.Contains("objectSid", StringComparison.Ordinal) == true ? names.Task : Task.CompletedTask;
        var page = await harness.PageAsync(harness.Company.JanKowalski);
        var reading = page.ActivateAsync();
        await B2Harness.WaitUntilAsync(() => page.Status.Current.Message.StartsWith("Reading the names", StringComparison.Ordinal));

        page.EndSession();
        names.SetResult();
        await reading;

        Assert.Null(page.Error);
        Assert.Empty(page.Notes);
        Assert.False(page.RefreshCommand.CanExecute(null));
        Assert.Equal(harness.Sid(harness.Company.GroupIt), Row(page, 1).Principal);
        harness.Session.BeforeOperationAsync = null;
        harness.Session.ClearOperations();
        await page.RefreshCommand.ExecuteAsync(null);
        Assert.Empty(harness.Session.Operations);
    }

    [Fact]
    public async Task APageOfAReplacedSession_ReadsNothing()
    {
        var harness = await SecurityViewHarness.CreateAsync(onDomainController: true);
        var page = await harness.PageAsync(harness.Company.JanKowalski);
        await harness.B2.ReconnectAsync(new FakeDomainControllerSession(harness.Session, "dc02.contoso.test"));
        harness.Session.ClearOperations();

        await page.ActivateAsync();

        Assert.Empty(harness.Session.Operations);
        Assert.Empty(page.Rows);
    }

    [Fact]
    public async Task ATrusteeOfAnotherDomain_IsNamedByTheGlobalCatalog_WhichIsThenClosed()
    {
        const string childSid = "S-1-5-21-2004336348-1177238915-682003331";
        var harness = await SecurityViewHarness.CreateAsync();
        var child = new FakeDirectoryBuilder("oddzial.contoso.test", guidNamespace: 2, domainSid: childSid);
        var user = child.AddUser("Łucja", "Żółć", child.UsersDn);
        var userSid = child.Session.GetValues(user, Attr.ObjectSid).Single();
        harness.Session.Info = harness.Session.Info with { IsGlobalCatalogReady = true };
        var catalog = new GlobalCatalogSessionDouble(new FakeGlobalCatalogReader(harness.Session, child.Session));
        harness.B2.Connector.GlobalCatalogSession = catalog;
        harness.AddAces(harness.Company.JanKowalski, Allow(0x20, userSid));

        var page = await harness.OpenAsync(harness.Company.JanKowalski);

        Assert.Equal(1, harness.B2.Connector.GlobalCatalogConnectCount);
        Assert.StartsWith("oddzial.contoso.test\\", Row(page, 0).Principal, StringComparison.Ordinal);
        Assert.Empty(page.Notes);
        await B2Harness.WaitUntilAsync(() => catalog.IsDisposed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheNamesOfTheOwnDomain_AreShown_WhileTheGlobalCatalogIsAsked(bool stop)
    {
        const string foreign = "S-1-5-21-1111-2222-3333-4444";
        var harness = await CreateJanAsync();
        var company = harness.Company;
        harness.Session.Info = harness.Session.Info with { IsGlobalCatalogReady = true };
        harness.AddAces(company.JanKowalski, Allow(0x20, harness.Sid(company.GroupIt)), Allow(0x20, foreign));
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.B2.Connector.GlobalCatalogGate = gate;
        harness.B2.Connector.GlobalCatalogError = new DirectoryException(DirectoryErrorKind.ServerUnavailable, "injected");
        var page = await harness.PageAsync(company.JanKowalski);

        var reading = page.ActivateAsync();
        await B2Harness.WaitUntilAsync(() => page.Rows.Any(r => r.Position == 0 && r.Principal == "CONTOSO\\GG_IT"));

        Assert.True(page.IsLoading);
        Assert.Equal("CONTOSO\\Domain Admins", page.OwnerName);
        Assert.Equal(foreign, Row(page, 1).Principal);
        Assert.Empty(page.Notes);

        if (stop)
        {
            page.Status.CancelCommand.Execute(null);
        }

        gate.SetResult();
        await reading;

        Assert.Equal("CONTOSO\\GG_IT", Row(page, 0).Principal);
        Assert.Equal(foreign, Row(page, 1).Principal);
        var note = Assert.Single(page.Notes);
        Assert.StartsWith(stop ? "The read was stopped" : "The global catalog could not be read", note.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AGlobalCatalogThatCannotBeOpened_LeavesSids_AndSaysSo()
    {
        const string foreign = "S-1-5-21-1111-2222-3333-4444";
        var harness = await SecurityViewHarness.CreateAsync();
        harness.Session.Info = harness.Session.Info with { IsGlobalCatalogReady = true };
        harness.AddAces(harness.Company.JanKowalski, Allow(0x20, foreign));

        var page = await harness.OpenAsync(harness.Company.JanKowalski);

        Assert.Equal(foreign, Row(page, 0).Principal);
        var note = Assert.Single(page.Notes);
        Assert.StartsWith("The global catalog could not be read", note.Text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(SecurityViewStatus.NotFound, "The object no longer exists.")]
    [InlineData(SecurityViewStatus.NotReadable, "The permissions could not be read.")]
    [InlineData(SecurityViewStatus.Malformed, "The security descriptor of the object cannot be read")]
    [InlineData(SecurityViewStatus.NoDacl, "No access list came back")]
    [InlineData(SecurityViewStatus.Read, "The access list is empty")]
    public async Task WhatCannotBeShown_IsSaid(SecurityViewStatus status, string expected)
    {
        var harness = await SecurityViewHarness.CreateAsync();
        var jan = harness.Company.JanKowalski;
        var page = await harness.PageAsync(jan);
        var descriptor = FakeSecurityDescriptor.Build(harness.Admins, harness.Admins, harness.B2.Builder.DefaultDacl(Core.Model.ObjectKind.User));
        switch (status)
        {
            case SecurityViewStatus.NotFound:
                await harness.Session.DeleteAsync(jan, subtree: false, Ct);
                break;
            case SecurityViewStatus.NotReadable:
                harness.Session.SetValues(jan, Attr.NtSecurityDescriptor);
                break;
            case SecurityViewStatus.Malformed:
                var acl = BinaryPrimitives.ReadInt32LittleEndian(descriptor.AsSpan(16));
                BinaryPrimitives.WriteUInt16LittleEndian(descriptor.AsSpan(acl + 4), 999);
                harness.Session.SetValues(jan, Attr.NtSecurityDescriptor, descriptor);
                break;
            case SecurityViewStatus.NoDacl:
                BinaryPrimitives.WriteInt32LittleEndian(descriptor.AsSpan(16), 0);
                harness.Session.SetValues(jan, Attr.NtSecurityDescriptor, descriptor);
                break;
            default:
                harness.Session.SetValues(jan, Attr.NtSecurityDescriptor, FakeSecurityDescriptor.Build(harness.Admins, harness.Admins));
                break;
        }

        await page.ActivateAsync();

        Assert.Null(page.Error);
        Assert.Empty(page.Rows);
        var note = Assert.Single(page.Notes);
        Assert.True(note.IsWarning);
        Assert.StartsWith(expected, note.Text, StringComparison.Ordinal);
        Assert.False(page.ExportCommand.CanExecute(null));
    }

    [Fact]
    public async Task AFailedRead_CanBeRetried()
    {
        var harness = await CreateJanAsync();
        var jan = harness.Company.JanKowalski;
        var page = await harness.PageAsync(jan);
        harness.Session.FailNext(FakeOperationKind.Search, jan, DirectoryErrorKind.ServerUnavailable);

        await page.ActivateAsync();

        Assert.NotNull(page.Error);
        Assert.Empty(page.Rows);
        Assert.Equal(PageStatusKind.Error, page.Status.Current.Kind);
        Assert.StartsWith("Could not read the “Security” tab", page.Status.Current.Message, StringComparison.Ordinal);

        await page.RefreshCommand.ExecuteAsync(null);

        Assert.Null(page.Error);
        Assert.NotEmpty(page.Rows);
    }

    [Fact]
    public async Task AFailedSearchOfTheSources_KeepsTheList()
    {
        var harness = await CreateJanAsync();
        var company = harness.Company;
        harness.Session.BeforeOperation = op =>
        {
            if (op.Search is { SecurityDescriptorParts: not SecurityDescriptorRights.None } && op.DistinguishedName == company.CompanyOu)
            {
                throw new DirectoryException(DirectoryErrorKind.Timeout, "injected");
            }
        };

        var page = await harness.OpenAsync(company.JanKowalski);

        Assert.Null(page.Error);
        Assert.Equal("CONTOSO\\GG_IT", Row(page, 1).Principal);
        Assert.Equal(string.Empty, Row(page, 1).InheritedFrom);
        Assert.StartsWith("The objects the inherited entries come from could not be read", Assert.Single(page.Notes).Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Export_WritesTheShownRows_WithTheHeader_AndProtectsFormulas()
    {
        var harness = await SecurityViewHarness.CreateAsync();
        var builder = harness.B2.Builder;
        var risky = builder.AddOu("=2+2", harness.Company.CompanyOu);
        var user = builder.AddUser("Zofia", "Żak", risky);
        var entry = Allow(0x10000, harness.Sid(harness.Company.GroupIt), ContainerInherit);
        builder.SetSecurityDescriptor(risky, harness.Admins, [entry]);
        builder.SetSecurityDescriptor(user, harness.Admins, [Inherited(entry), Allow(0x20, AuthenticatedUsers)]);
        using var file = new TempCsv();
        harness.B2.Files.NextSavePath = file.Path;
        var page = await harness.OpenAsync(user);

        await page.ExportCommand.ExecuteAsync(null);

        var lines = await File.ReadAllLinesAsync(file.Path, Ct);
        Assert.Equal(3, lines.Length);
        Assert.Equal(
            "Object (distinguished name),Owner,Owner SID,Inheritance disabled,Principal,SID,Allow or deny,Rights,Access mask,Object type (GUID),Applies to,Inherited,Inherited from,Risk,Setting",
            lines[0]);
        Assert.Contains("CONTOSO\\GG_IT", lines[1], StringComparison.Ordinal);
        Assert.Contains(",Allow,delete,0x00010000,,This object and all descendant objects,Yes,'=2+2,,", lines[1], StringComparison.Ordinal);
        Assert.Contains("Authenticated Users,S-1-5-11,Allow,write all properties,0x00000020,", lines[2], StringComparison.Ordinal);
        Assert.Contains("High: may write all properties", lines[2], StringComparison.Ordinal);
        Assert.Contains(",No,", lines[1], StringComparison.Ordinal);
        Assert.StartsWith("Permissions of Zofia Żak_", harness.B2.Files.LastDefaultFileName, StringComparison.Ordinal);
        var fileName = Path.GetFileName(file.Path);
        Assert.Equal(harness.B2.Localizer.Format(L.Files.Exported, 2, fileName), Assert.Single(harness.B2.Notifications.Items).Message);
        Assert.Empty(harness.Session.Writes);

        // The filter applies to the export.
        page.RiskyOnly = true;
        await page.ExportCommand.ExecuteAsync(null);
        Assert.Equal(2, (await File.ReadAllLinesAsync(file.Path, Ct)).Length);
        Assert.Equal(harness.B2.Localizer.Format(L.Files.Exported, 1, fileName), harness.B2.Notifications.Items[^1].Message);
    }

    [Fact]
    public async Task Export_Cancelled_WritesNothing_AndAFailureIsShown()
    {
        var harness = await CreateJanAsync();
        var page = await harness.OpenAsync(harness.Company.JanKowalski);

        harness.B2.Files.NextSavePath = null;
        await page.ExportCommand.ExecuteAsync(null);
        Assert.Empty(harness.B2.Notifications.Items);

        harness.B2.Files.NextSavePath = Path.Combine(Path.GetTempPath(), $"admng-missing-{Guid.NewGuid():N}", "x.csv");
        await page.ExportCommand.ExecuteAsync(null);
        Assert.Single(harness.B2.Dialogs.Errors);

        page.FilterText = "nie-ma-takiego";
        Assert.False(page.ExportCommand.CanExecute(null));
    }

    [Fact]
    public async Task ToString_ShowsNoDirectoryValues()
    {
        var harness = await CreateJanAsync();
        var page = await harness.OpenAsync(harness.Company.JanKowalski);
        page.IsGroupedByPrincipal = true;

        var texts = page.Rows.Select(r => r.ToString()!)
            .Concat(page.Groups.Select(g => g.ToString()))
            .Concat(page.PrincipalChoices.Select(c => c.ToString()))
            .ToList();

        foreach (var secret in new[] { "Kowalski", "GG_IT", "S-1-5", "contoso", "Everyone" })
        {
            Assert.DoesNotContain(texts, t => t.Contains(secret, StringComparison.OrdinalIgnoreCase));
        }
    }

    private sealed class TempCsv : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"admng-security-{Guid.NewGuid():N}.csv");

        public void Dispose() => File.Delete(Path);
    }
}
