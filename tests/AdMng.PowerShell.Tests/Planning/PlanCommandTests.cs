using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.PowerShell;
using AdMng.PowerShell.Commands;
using AdMng.Testing;

namespace AdMng.PowerShell.Tests.Planning;

/// <summary>
/// The commands of the pending plan (R2a, docs/dev/r2-powershell-writes.md 3-4) over the fake directory: each adds its
/// operations to the plan and writes nothing; refusals, the all-or-nothing step, Stop and the languages.
/// </summary>
public sealed class PlanCommandTests
{
    private const string Jan = "jan.kowalski";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static void NoWrites(PlanHarness harness) => Assert.Empty(harness.Directory.Writes);

    // ------------------------------------------------------------------ which sessions have the commands

    [Fact]
    public async Task A_session_without_a_plan_has_no_command_of_the_plan_and_no_write_command()
    {
        var services = new RecordingWindowServices();
        var directory = new FakeDirectoryBuilder();
        directory.AddSampleCompany();

        // Default options, and a context built the way the program builds it (read-only reader, window services, no plan host).
        var app = new AdmWindowContext(directory.Session, "1.2.3", services);
        foreach (var context in new IAdmWindowContext?[] { null, app })
        {
            await using var session = await PowerShellSession.CreateAsync(
                new PowerShellSessionOptions { Context = context, LockdownProbe = new FakeLockdownProbe() }, Ct);

            var names = TestSessions.Text(await TestSessions.RunAsync(session, "Get-Command -Name *-Adm* | ForEach-Object { $_.Name }"))
                .Split('\n', StringSplitOptions.RemoveEmptyEntries);
            Assert.Equal(AdmCommands.Names.Order(StringComparer.Ordinal), names.Order(StringComparer.Ordinal));

            foreach (var name in AdmCommands.PlanNames)
            {
                var items = await TestSessions.RunAsync(session, name);
                Assert.Contains("is not recognized", TestSessions.Text(items, PowerShellStream.Error), StringComparison.Ordinal);
            }
        }

        Assert.Empty(directory.Session.Writes);
    }

    [Fact]
    public async Task A_session_with_a_plan_has_exactly_both_catalogs()
    {
        await using var harness = await PlanHarness.CreateAsync();

        var names = await harness.RunAsync("Get-Command -Name *-Adm* | ForEach-Object { $_.Name }");

        Assert.Equal(
            AdmCommands.Names.Concat(AdmCommands.PlanNames).Order(StringComparer.Ordinal),
            names.Objects.Select(o => o.ToString()).Order(StringComparer.Ordinal));
        Assert.Equal(PowerShellLanguageMode.Constrained, harness.Session.LanguageMode);
    }

    [Fact]
    public async Task A_plan_command_without_a_window_says_so()
    {
        var directory = new FakeDirectoryBuilder();
        var host = new FakePlanHost(directory.Session);
        await using var session = await TestSessions.CreateAsync(withoutWindow: true, planHost: host);

        var items = await TestSessions.RunAsync(session, "Enable-AdmAccount x");

        Assert.Contains("Sternik AD PowerShell window", TestSessions.Text(items, PowerShellStream.Error), StringComparison.Ordinal);
        Assert.Equal(0, host.Changes.Count);
    }

    // ------------------------------------------------------------------ operations

    [Fact]
    public async Task Set_adds_the_operations_in_the_order_of_Set_ADObject_and_writes_one_row_per_change()
    {
        await using var harness = await PlanHarness.CreateAsync();

        var result = await harness.RunAsync($$"""
            Set-AdmObject -Identity {{Jan}} -Clear company -DisplayName 'Jan K.' -Replace @{ title = 'Kierownik'; department = 'Kadry' } `
                -Add @{ otherTelephone = '{x}', '+48 22 000' } -Remove @{ mail = 'jan.kowalski@contoso.test' }
            """);

        Assert.Equal(string.Empty, result.Errors);
        var operations = harness.Operations(harness.Company.JanKowalski);
        Assert.Equal(
            ["Remove:mail", "Add:otherTelephone", "Set:department", "Set:title", "Set:displayName", "Clear:company"],
            operations.Select(o => o switch
            {
                RemoveValuesOperation r => "Remove:" + r.Attribute,
                AddValuesOperation a => "Add:" + a.Attribute,
                SetValuesOperation s => "Set:" + s.Attribute,
                ClearAttributeOperation c => "Clear:" + c.Attribute,
                _ => o.ToString(),
            }));
        Assert.Equal(["{{x}}", "+48 22 000"], Assert.IsType<AddValuesOperation>(operations[1]).ValueTemplates);
        Assert.All(result.Objects, row => Assert.Equal("AdMng.PlanChange", row.TypeNames[0]));
        // The planner puts replaced and cleared values and added and removed ones into two steps.
        Assert.Equal(
            ["department", "title", "displayName", "company", "mail (remove)", "otherTelephone (add)"],
            result.Texts("Change"));
        Assert.Contains("{x}", result.Texts("After")[5], StringComparison.Ordinal);
        Assert.Equal("IT", result.Texts("Before")[0]);
        Assert.Equal("Kadry", result.Texts("After")[0]);
        Assert.All(result.Texts("DistinguishedName"), dn => Assert.Equal(harness.Company.JanKowalski, dn, StringComparer.OrdinalIgnoreCase));
        NoWrites(harness);
    }

    [Fact]
    public async Task Numbers_booleans_guids_and_arrays_are_taken_as_text()
    {
        await using var harness = await PlanHarness.CreateAsync();

        var result = await harness.RunAsync($$"""
            Set-AdmObject {{Jan}} -Replace @{ wWWHomePage = 42; msExchHideFromAddressLists = $true; info = [guid]'11111111-2222-3333-4444-555555555555'; otherTelephone = @(1, 2) }
            """);

        Assert.Equal(string.Empty, result.Errors);
        var values = harness.Operations(harness.Company.JanKowalski).OfType<SetValuesOperation>().ToDictionary(o => o.Attribute, o => o.Values);
        Assert.Equal(["42"], values["wWWHomePage"]);
        Assert.Equal(["TRUE"], values["msExchHideFromAddressLists"]);
        Assert.Equal(["11111111-2222-3333-4444-555555555555"], values["info"]);
        Assert.Equal(["1", "2"], values["otherTelephone"]);
    }

    [Theory]
    [InlineData("-Replace @{ title = '' }", "empty")]
    [InlineData("-Replace @{ title = $null }", "empty")]
    [InlineData("-Replace @{ title = @() }", "empty")]
    [InlineData("-Replace @{ title = 'a', '' }", "empty")]
    [InlineData("-Description ''", "empty")]
    [InlineData("-DisplayName $null", "empty")]
    [InlineData("-Replace @{ title = (Get-Date) }", "date")]
    [InlineData("-Replace @{ title = [byte[]](1, 2) }", "binary")]
    [InlineData("-Replace @{ title = [byte]5 }", "binary")]
    [InlineData("-Replace @{ title = @{ a = 1 } }", "of type Hashtable")]
    [InlineData("-Replace @{ title = 1.5 }", "of type Double")]
    [InlineData("-Replace @{ displayName = 'x' } -DisplayName 'y'", "twice")]
    [InlineData("-Replace @{ 'bad name' = 'x' }", "not an attribute name")]
    [InlineData("-Clear 'a;binary'", "not an attribute name")]
    [InlineData("", "Nothing to set")]
    public async Task A_value_or_a_command_it_cannot_take_is_refused_and_nothing_is_added(string parameters, string expected)
    {
        await using var harness = await PlanHarness.CreateAsync();

        var result = await harness.RunAsync($"Set-AdmObject {Jan} {parameters}");

        Assert.Contains(expected, result.Errors, StringComparison.Ordinal);
        Assert.Equal(0, harness.Changes.Count);
        NoWrites(harness);
    }

    [Theory]
    [InlineData("-Replace @{ userPassword = 'x' }")]
    [InlineData("-Add @{ unicodePwd = 'x' }")]
    [InlineData("-Remove @{ 'ms-Mcs-AdmPwd' = 'x' }")]
    [InlineData("-Clear msLAPS-Password")]
    [InlineData("-Replace @{ cardSerialSecret = 'x' }")]
    public async Task A_secret_attribute_is_refused(string parameters)
    {
        var builder = new FakeDirectoryBuilder(schema: FakeSchema.Create(cardAttributes: true));
        var company = builder.AddSampleCompany();
        await using var harness = await PlanHarness.CreateAsync(builder, company);
        var secret = parameters.Replace("cardSerialSecret", FakeSchema.CsnSecret, StringComparison.Ordinal);

        var result = await harness.RunAsync($"Set-AdmObject {Jan} {secret}");

        Assert.Contains("holds secrets", result.Errors, StringComparison.Ordinal);
        Assert.Equal(0, harness.Changes.Count);
        Assert.Empty(harness.Host.Planned);
    }

    [Fact]
    public async Task Enable_disable_and_unlock_add_the_account_operations()
    {
        await using var harness = await PlanHarness.CreateAsync();

        var enable = await harness.RunAsync("Enable-AdmAccount zbigniew.kazmierczak");
        var disable = await harness.RunAsync($"Disable-AdmAccount {Jan}");
        var unlock = await harness.RunAsync("Unlock-AdmAccount zaneta.szymanska");

        Assert.Equal(new SetAccountEnabledOperation(true), Assert.Single(harness.Operations(harness.Company.ZbigniewKazmierczak)));
        Assert.Equal(new SetAccountEnabledOperation(false), Assert.Single(harness.Operations(harness.Company.JanKowalski)));
        Assert.IsType<UnlockAccountOperation>(Assert.Single(harness.Operations(harness.Company.ZanetaSzymanska)));
        Assert.Equal(("Account", "disabled", "enabled"), (enable.Property("Change"), enable.Property("Before"), enable.Property("After")));
        Assert.Equal(("Account", "enabled", "disabled"), (disable.Property("Change"), disable.Property("Before"), disable.Property("After")));
        Assert.Equal(("Unlock", "locked", "unlocked"), (unlock.Property("Change"), unlock.Property("Before"), unlock.Property("After")));
        NoWrites(harness);
    }

    [Fact]
    public async Task Group_members_come_from_the_parameter_and_the_pipeline()
    {
        await using var harness = await PlanHarness.CreateAsync();

        var added = await harness.RunAsync("Get-AdmUser pawel.lewandowski | Add-AdmGroupMember -Identity GG_IT");
        var more = await harness.RunAsync("Add-AdmGroupMember GG_IT zaneta.szymanska, bartlomiej.kozlowski");
        var removed = await harness.RunAsync("'jan.kowalski', 'lukasz.wisniewski' | Remove-AdmGroupMember GG_IT");

        Assert.Equal(string.Empty, added.Errors + more.Errors + removed.Errors);
        var join = Assert.IsType<AddToGroupsOperation>(Assert.Single(harness.Operations(harness.Company.PawelLewandowski)));
        Assert.Equal([harness.Company.GroupIt], join.GroupDns);
        Assert.IsType<RemoveFromGroupsOperation>(Assert.Single(harness.Operations(harness.Company.JanKowalski)));
        Assert.Equal(5, harness.Changes.Count);
        Assert.Equal(["Add to group"], added.Texts("Change"));
        Assert.Equal(["GG_IT"], added.Texts("After"));
        Assert.Equal(["Remove from group", "Remove from group"], removed.Texts("Change"));
        Assert.Equal(["GG_IT", "GG_IT"], removed.Texts("Before"));
        NoWrites(harness);
    }

    [Fact]
    public async Task Move_rename_and_remove_add_their_operations()
    {
        await using var harness = await PlanHarness.CreateAsync();
        var company = harness.Company;

        var moved = await harness.RunAsync($"Move-AdmObject malgorzata.wojcik -TargetPath '{company.SalesOu}'");
        var renamed = await harness.RunAsync("Get-AdmUser grazyna.dabrowska | Rename-AdmObject -NewName 'Grażyna {Nowak}'");
        var deleted = await harness.RunAsync($"Remove-AdmObject 'WAW-PC001$'; Remove-AdmObject '{company.Laptop}' -Recursive");

        Assert.Equal(string.Empty, moved.Errors + renamed.Errors + deleted.Errors);
        Assert.Equal(new MoveOperation(company.SalesOu), Assert.Single(harness.Operations(company.MalgorzataWojcik)));
        Assert.Equal("Grażyna {{Nowak}}", Assert.IsType<RenameOperation>(Assert.Single(harness.Operations(company.GrazynaDabrowska))).NameTemplate);
        Assert.False(Assert.IsType<DeleteOperation>(Assert.Single(harness.Operations(company.Computer1))).IncludeSubtree);
        Assert.True(Assert.IsType<DeleteOperation>(Assert.Single(harness.Operations(company.Laptop))).IncludeSubtree);
        Assert.Equal(("Move", company.AccountingOu, company.SalesOu), (moved.Property("Change"), moved.Property("Before"), moved.Property("After")));
        Assert.Equal(("Rename", "Grażyna Dąbrowska", "Grażyna {Nowak}"), (renamed.Property("Change"), renamed.Property("Before"), renamed.Property("After")));
        Assert.Equal(["Delete", "Delete with its content"], deleted.Texts("Change"));
        NoWrites(harness);
    }

    [Fact]
    public async Task A_second_command_for_an_object_keeps_its_place_and_shows_all_its_changes()
    {
        await using var harness = await PlanHarness.CreateAsync();

        await harness.RunAsync($"Set-AdmObject {Jan} -Description 'x'; Disable-AdmAccount lukasz.wisniewski");
        var second = await harness.RunAsync($"Set-AdmObject {Jan} -Replace @{{ title = 'Kierownik' }}");

        Assert.Equal(["Jan Kowalski", "Łukasz Wiśniewski"], harness.Names());
        Assert.Equal(2, harness.Operations(harness.Company.JanKowalski).Count);
        Assert.Equal(["description", "title"], second.Texts("Change"));
        Assert.Equal(2, Assert.Single(harness.Host.Planned[^1]).Operations.Count);
    }

    [Fact]
    public async Task A_second_move_replaces_the_first()
    {
        await using var harness = await PlanHarness.CreateAsync();

        await harness.RunAsync($"Move-AdmObject {Jan} '{harness.Company.SalesOu}'");
        await harness.RunAsync($"Move-AdmObject {Jan} '{harness.Company.AccountingOu}'");

        Assert.Equal(new MoveOperation(harness.Company.AccountingOu), Assert.Single(harness.Operations(harness.Company.JanKowalski)));
    }

    // ------------------------------------------------------------------ identities

    [Fact]
    public async Task An_identity_is_a_DN_a_GUID_a_SID_or_an_account_name()
    {
        await using var harness = await PlanHarness.CreateAsync();
        var jan = harness.Directory.Snapshot(harness.Company.JanKowalski)!;
        var sid = jan.ObjectSid!;

        foreach (var identity in new[] { harness.Company.JanKowalski, jan.ObjectGuid!.Value.ToString("D"), sid, "jan.kowalski@contoso.test" })
        {
            harness.Changes.Clear();
            var result = await harness.RunAsync($"Disable-AdmAccount '{identity}'");

            Assert.Equal(string.Empty, result.Errors);
            Assert.Equal(["Jan Kowalski"], harness.Names());
        }
    }

    [Fact]
    public async Task A_command_never_picks_one_of_several_matches()
    {
        await using var harness = await PlanHarness.CreateAsync((builder, company) =>
            builder.AddUser("Jan", "Drugi", company.SalesOu, new Dictionary<string, object?>
            {
                [Attr.SamAccountName] = "jan.drugi",
                [Attr.UserPrincipalName] = "jan.kowalski",
            }));

        var result = await harness.RunAsync($"Disable-AdmAccount {Jan}");

        Assert.Contains("names more than one object", result.Errors, StringComparison.Ordinal);
        Assert.Equal(0, harness.Changes.Count);
        NoWrites(harness);
    }

    [Fact]
    public async Task An_object_that_is_not_found_is_an_error_and_the_others_are_added()
    {
        await using var harness = await PlanHarness.CreateAsync();

        var result = await harness.RunAsync($"Disable-AdmAccount nobody.here, {Jan}, 'CN=Nikt,DC=contoso,DC=test'; $Error.Count");

        Assert.Contains("'nobody.here'", result.Errors, StringComparison.Ordinal);
        Assert.Contains("'CN=Nikt,DC=contoso,DC=test'", result.Errors, StringComparison.Ordinal);
        Assert.Equal(["Jan Kowalski"], harness.Names());
    }

    [Fact]
    public async Task ErrorAction_Stop_adds_nothing()
    {
        await using var harness = await PlanHarness.CreateAsync();

        var result = await harness.RunAsync($"Disable-AdmAccount {Jan}, nobody.here -ErrorAction Stop");

        Assert.Contains("nobody.here", result.Errors, StringComparison.Ordinal);
        Assert.Equal(0, harness.Changes.Count);
    }

    [Theory]
    [InlineData("Disable-AdmAccount jan.kowalski, zbigniew.kazmierczak -WarningAction Stop")]
    [InlineData("$WarningPreference = 'Stop'; Disable-AdmAccount jan.kowalski, zbigniew.kazmierczak")]
    public async Task A_warning_that_stops_the_command_adds_nothing(string script)
    {
        await using var harness = await PlanHarness.CreateAsync();

        var result = await harness.RunAsync(script);

        Assert.Empty(result.Objects);
        Assert.Equal(PowerShellRunState.Failed, result.End.State);
        Assert.Equal(0, harness.Changes.Count);
    }

    [Fact]
    public async Task A_warning_that_stops_the_command_does_not_remove_the_pending_change_it_would_undo()
    {
        await using var harness = await PlanHarness.CreateAsync();
        await harness.RunAsync($"Disable-AdmAccount {Jan}");

        await harness.RunAsync($"Enable-AdmAccount {Jan} -WarningAction Stop");

        Assert.IsType<SetAccountEnabledOperation>(Assert.Single(harness.Operations(harness.Company.JanKowalski)));
    }

    [Fact]
    public async Task A_group_that_is_not_one_is_refused_once_and_no_member_is_added()
    {
        await using var harness = await PlanHarness.CreateAsync();

        var result = await harness.RunAsync($"'{Jan}', 'lukasz.wisniewski' | Add-AdmGroupMember -Identity '{harness.Company.ItOu}'");

        Assert.Contains("Cannot find a group", result.Errors, StringComparison.Ordinal);
        Assert.Equal(0, harness.Changes.Count);
    }

    [Fact]
    public async Task A_directory_failure_of_the_identity_read_is_reported()
    {
        await using var harness = await PlanHarness.CreateAsync();
        harness.Directory.FailNext(FakeOperationKind.Search, null, DirectoryErrorKind.Timeout);

        var result = await harness.RunAsync($"Disable-AdmAccount {Jan}");

        Assert.Contains("did not answer", result.Errors, StringComparison.Ordinal);
        Assert.Equal(0, harness.Changes.Count);
    }

    // ------------------------------------------------------------------ the planner's answer

    [Fact]
    public async Task An_object_with_an_error_is_refused_and_the_others_are_added()
    {
        await using var harness = await PlanHarness.CreateAsync();

        var result = await harness.RunAsync($"Disable-AdmAccount Administrator, {Jan}");

        Assert.Contains("'Administrator' was not added: [ProtectedObject]", result.Errors, StringComparison.Ordinal);
        Assert.Equal(["Jan Kowalski"], harness.Names());
        Assert.Single(result.Objects);
    }

    [Fact]
    public async Task A_warning_of_the_planner_is_written_and_nothing_to_change_is_not_added()
    {
        await using var harness = await PlanHarness.CreateAsync();

        var onOu = await harness.RunAsync($"Unlock-AdmAccount '{harness.Company.ItOu}'");
        var already = await harness.RunAsync($"Enable-AdmAccount {Jan}, lukasz.wisniewski");

        Assert.Contains("'IT': [NotApplicable]", onOu.Warnings, StringComparison.Ordinal);
        Assert.Contains("2 objects need no change and are not in the plan", already.Warnings, StringComparison.Ordinal);
        Assert.Equal(0, harness.Changes.Count);
        Assert.Empty(onOu.Objects);
        Assert.Empty(already.Objects);
    }

    [Fact]
    public async Task A_change_that_undoes_the_pending_one_removes_the_object_from_the_plan()
    {
        await using var harness = await PlanHarness.CreateAsync();

        await harness.RunAsync($"Disable-AdmAccount {Jan}");
        var result = await harness.RunAsync($"Enable-AdmAccount {Jan}");

        Assert.Equal(0, harness.Changes.Count);
        Assert.Contains("needs no change", result.Warnings, StringComparison.Ordinal);
        NoWrites(harness);
    }

    // ------------------------------------------------------------------ conflicts between objects

    [Fact]
    public async Task A_change_that_needs_what_the_plan_takes_away_is_refused()
    {
        await using var harness = await PlanHarness.CreateAsync();
        var company = harness.Company;
        await harness.RunAsync($"Rename-AdmObject '{company.ItOu}' -NewName Informatyka");

        var under = await harness.RunAsync($"Set-AdmObject {Jan} -Description 'x'; Set-AdmObject zaneta.szymanska -Description 'y'");

        Assert.Contains("'Jan Kowalski' was not added: [PendingPlanConflict] (The other change: 'IT'.)", under.Errors, StringComparison.Ordinal);
        Assert.Equal(["IT", "Żaneta Szymańska"], harness.Names());
    }

    [Fact]
    public async Task A_change_that_takes_away_what_the_plan_needs_is_refused()
    {
        await using var harness = await PlanHarness.CreateAsync();
        var company = harness.Company;
        await harness.RunAsync($"Add-AdmGroupMember GG_Ksiegowosc {Jan}");

        var rename = await harness.RunAsync("Rename-AdmObject GG_Ksiegowosc GG_Finanse");
        var move = await harness.RunAsync($"Move-AdmObject '{company.ItOu}' '{company.CompanyOu}'");

        Assert.Contains("'GG_Ksiegowosc' was not added", rename.Errors, StringComparison.Ordinal);
        Assert.Contains("'IT' was not added", move.Errors, StringComparison.Ordinal);
        Assert.Equal(["Jan Kowalski"], harness.Names());
    }

    [Fact]
    public async Task An_added_value_that_names_an_object_with_braces_is_a_conflict_too()
    {
        await using var harness = await PlanHarness.CreateAsync((builder, company) => builder.AddOu("Zes{1}", company.CompanyOu));
        var braced = $"OU=Zes{{1}},{harness.Company.CompanyOu}";

        var result = await harness.RunAsync($"Set-AdmObject GG_IT -Add @{{ member = '{braced}' }}; Remove-AdmObject '{braced}'");

        Assert.Contains("'Zes{1}' was not added: [PendingPlanConflict] (The other change: 'GG_IT'.)", result.Errors, StringComparison.Ordinal);
        Assert.Equal(["GG_IT"], harness.Names());
    }

    [Fact]
    public async Task In_one_command_the_dependent_object_is_refused()
    {
        await using var harness = await PlanHarness.CreateAsync();
        var company = harness.Company;

        var result = await harness.RunAsync($"'{company.JanKowalski}', '{company.ItOu}' | Remove-AdmObject -Recursive");

        Assert.Contains("'Jan Kowalski' was not added: [PendingPlanConflict] (The other change: 'IT'.)", result.Errors, StringComparison.Ordinal);
        Assert.Equal(["IT"], harness.Names());
    }

    [Fact]
    public async Task Moving_into_what_the_plan_moves_is_refused()
    {
        await using var harness = await PlanHarness.CreateAsync((builder, company) => builder.AddOu("Archiwum", company.CompanyOu));
        var company = harness.Company;
        var archive = $"OU=Archiwum,{company.CompanyOu}";

        var later = await harness.RunAsync($"Move-AdmObject '{company.ItOu}' '{archive}'; Move-AdmObject '{archive}' '{company.ItOu}'");
        harness.Changes.Clear();
        var together = await harness.RunAsync($"'{company.JanKowalski}', '{company.ItOu}' | Move-AdmObject -TargetPath '{company.ItOu}'");

        Assert.Contains("'Archiwum' was not added", later.Errors, StringComparison.Ordinal);
        Assert.Contains("'Jan Kowalski' was not added", together.Errors, StringComparison.Ordinal);
        Assert.Contains("[InvalidValue]", together.Errors, StringComparison.Ordinal);
        Assert.Equal(0, harness.Changes.Count);
    }

    [Fact]
    public async Task A_delete_is_not_combined_with_other_changes()
    {
        await using var harness = await PlanHarness.CreateAsync();
        await harness.RunAsync($"Set-AdmObject {Jan} -Description 'x'; Remove-AdmObject lukasz.wisniewski");

        var delete = await harness.RunAsync($"Remove-AdmObject {Jan}");
        var change = await harness.RunAsync("Set-AdmObject lukasz.wisniewski -Description 'y'");

        Assert.Contains("a delete cannot be combined", delete.Errors, StringComparison.Ordinal);
        Assert.Contains("a delete cannot be combined", change.Errors, StringComparison.Ordinal);
        Assert.IsType<SetValuesOperation>(Assert.Single(harness.Operations(harness.Company.JanKowalski)));
        Assert.IsType<DeleteOperation>(Assert.Single(harness.Operations(harness.Company.LukaszWisniewski)));
    }

    // ------------------------------------------------------------------ all or nothing

    [Fact]
    public async Task WhatIf_adds_nothing()
    {
        await using var harness = await PlanHarness.CreateAsync();

        var items = await TestSessions.RunAsync(harness.Session, $"Disable-AdmAccount {Jan} -WhatIf");

        Assert.Contains("What if:", TestSessions.Text(items), StringComparison.Ordinal);
        Assert.Contains("Add to the pending plan (Disable-AdmAccount)", TestSessions.Text(items), StringComparison.Ordinal);
        Assert.Equal(0, harness.Changes.Count);
        Assert.Empty(harness.Host.Planned);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(2, 0)]
    public async Task Confirm_asks_for_each_object(int choice, int expected)
    {
        await using var harness = await PlanHarness.CreateAsync();

        await TestSessions.RunAsync(harness.Session, $"Disable-AdmAccount {Jan} -Confirm", prompt =>
        {
            prompt.RespondChoice(choice);
            return Task.CompletedTask;
        });

        Assert.Equal(expected, harness.Changes.Count);
    }

    [Fact]
    public async Task Too_many_objects_add_nothing()
    {
        await using var harness = await PlanHarness.CreateAsync();

        var result = await harness.RunAsync($"1..{AdmPlanCmdlet.MaxObjects + 1} | ForEach-Object {{ '{Jan}' }} | Disable-AdmAccount");

        Assert.Contains($"More than {AdmPlanCmdlet.MaxObjects} objects", result.Errors, StringComparison.Ordinal);
        Assert.Equal(0, harness.Changes.Count);
        Assert.Empty(harness.Host.Planned);
    }

    [Fact]
    public async Task Stop_adds_nothing()
    {
        await using var harness = await PlanHarness.CreateAsync();
        harness.Host.Hold = new TaskCompletionSource();

        var run = harness.RunAsync($"Disable-AdmAccount {Jan}");
        await harness.Host.Entered.Task.WaitAsync(Ct);
        await harness.Session.StopAsync();
        var result = await run;

        Assert.Equal(PowerShellRunState.Stopped, result.End.State);
        Assert.Equal(0, harness.Changes.Count);
        NoWrites(harness);
    }

    [Fact]
    public async Task A_plan_changed_meanwhile_gets_nothing()
    {
        await using var harness = await PlanHarness.CreateAsync();
        await harness.RunAsync($"Set-AdmObject {Jan} -Description 'x'");
        harness.Host.AfterPlan = harness.Changes.Clear;

        var result = await harness.RunAsync($"Set-AdmObject {Jan} -Replace @{{ title = 'y' }}");

        Assert.Contains("The plan changed while the command ran", result.Errors, StringComparison.Ordinal);
        Assert.Equal(0, harness.Changes.Count);
    }

    [Fact]
    public async Task A_planning_failure_adds_nothing()
    {
        await using var harness = await PlanHarness.CreateAsync();
        harness.Directory.BeforeOperation = operation =>
        {
            if (harness.Host.Planned.Count > 0)
            {
                throw new DirectoryException(DirectoryErrorKind.ServerUnavailable, "down");
            }
        };

        var result = await harness.RunAsync($"Disable-AdmAccount {Jan}");

        Assert.Contains("did not answer", result.Errors, StringComparison.Ordinal);
        Assert.Equal(0, harness.Changes.Count);
    }

    // ------------------------------------------------------------------ Show, Clear, Invoke

    [Fact]
    public async Task Show_reads_the_whole_plan_with_fresh_values()
    {
        await using var harness = await PlanHarness.CreateAsync();
        await harness.RunAsync($"Set-AdmObject {Jan} -Replace @{{ title = 'Kierownik' }}; Disable-AdmAccount lukasz.wisniewski");
        harness.Directory.SetValues(harness.Company.JanKowalski, Attr.Title, "Zmieniony");

        var result = await harness.RunAsync("Show-AdmPlan");

        Assert.Equal(string.Empty, result.Errors + result.Warnings);
        Assert.Equal(["Jan Kowalski", "Łukasz Wiśniewski"], result.Texts("Object"));
        Assert.Equal("Zmieniony", result.Texts("Before")[0]);
        Assert.Equal(2, harness.Changes.Count);
    }

    [Fact]
    public async Task Show_says_what_will_not_run_and_what_changes_nothing()
    {
        await using var harness = await PlanHarness.CreateAsync();
        await harness.RunAsync($"Set-AdmObject {Jan} -Replace @{{ title = 'Kierownik' }}; Disable-AdmAccount lukasz.wisniewski");
        await harness.Directory.DeleteAsync(harness.Company.JanKowalski, subtree: false, Ct);
        harness.Directory.SetValues(harness.Company.LukaszWisniewski, Attr.UserAccountControl, "514");

        var result = await harness.RunAsync("Show-AdmPlan");

        Assert.Equal(["(no change)", "(no change)"], result.Texts("Change"));
        Assert.Contains("Will not run: [NotFound]", result.Texts("Note")[0], StringComparison.Ordinal);
        Assert.Equal(string.Empty, result.Texts("Note")[1]);
    }

    [Fact]
    public async Task Show_puts_the_reason_of_an_object_that_will_not_run_once()
    {
        await using var harness = await PlanHarness.CreateAsync();
        await harness.RunAsync($"Set-AdmObject {Jan} -Replace @{{ title = 'Kierownik' }}");
        harness.Directory.SetPermissions(harness.Company.JanKowalski, new EffectivePermissions
        {
            IsKnown = true,
            WritableAttributes = new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            CreatableChildClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase),
        });

        var row = (await harness.RunAsync("Show-AdmPlan")).Single();

        Assert.Equal("title", row.Properties["Change"].Value);
        Assert.Equal("Will not run: [NotWritable]", row.Properties["Note"].Value);
    }

    [Fact]
    public async Task Clear_empties_the_plan_and_respects_WhatIf()
    {
        await using var harness = await PlanHarness.CreateAsync();
        await harness.RunAsync($"Disable-AdmAccount {Jan}");

        await TestSessions.RunAsync(harness.Session, "Clear-AdmPlan -WhatIf");
        Assert.Equal(1, harness.Changes.Count);
        var cleared = await harness.RunAsync("Clear-AdmPlan; Clear-AdmPlan");

        Assert.Equal(string.Empty, cleared.Errors);
        Assert.Equal(0, harness.Changes.Count);
        NoWrites(harness);
    }

    [Fact]
    public async Task Invoke_only_opens_the_preview()
    {
        await using var harness = await PlanHarness.CreateAsync();

        var empty = await harness.RunAsync("Invoke-AdmPlan");
        await harness.RunAsync($"Disable-AdmAccount {Jan}");
        var opened = await harness.RunAsync("Invoke-AdmPlan");
        harness.Host.PreviewAvailable = false;
        var unavailable = await harness.RunAsync("Invoke-AdmPlan");

        Assert.Contains("The pending plan is empty.", empty.Warnings, StringComparison.Ordinal);
        Assert.Equal(string.Empty, opened.Errors + opened.Warnings);
        Assert.Contains("cannot show the preview", unavailable.Errors, StringComparison.Ordinal);
        Assert.Equal(2, harness.Host.PreviewRequests);
        Assert.Equal(1, harness.Changes.Count);
        NoWrites(harness);
    }

    [Fact]
    public async Task Show_of_an_empty_plan_says_so()
    {
        await using var harness = await PlanHarness.CreateAsync();

        var result = await harness.RunAsync("Show-AdmPlan");

        Assert.Contains("The pending plan is empty.", result.Warnings, StringComparison.Ordinal);
        Assert.Empty(harness.Host.Planned);
    }

    // ------------------------------------------------------------------ language, history, display, completion

    [Fact]
    public async Task In_a_Polish_window_the_rows_and_messages_are_Polish()
    {
        await using var harness = await PlanHarness.CreateAsync(culture: CultureInfo.GetCultureInfo("pl-PL"));

        var rows = await harness.RunAsync($"Disable-AdmAccount {Jan}");
        var missing = await harness.RunAsync("Set-AdmObject nobody.here -Description 'x'; Set-AdmObject jan.kowalski -Replace @{ userPassword = 'x' }");
        var already = await harness.RunAsync("Enable-AdmAccount lukasz.wisniewski");

        Assert.Equal(("Konto", "włączone", "wyłączone"), (rows.Property("Change"), rows.Property("Before"), rows.Property("After")));
        Assert.Contains("Nie znaleziono obiektu o tożsamości 'nobody.here'", missing.Errors, StringComparison.Ordinal);
        Assert.Contains("przechowuje dane tajne: Sternik AD nie ustawia go", missing.Errors, StringComparison.Ordinal);
        Assert.Contains("1 obiekt nie wymaga zmian", already.Warnings, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_rows_are_shown_as_a_table_with_the_DN_last()
    {
        await using var harness = await PlanHarness.CreateAsync();

        var items = await TestSessions.RunAsync(harness.Session, $"Disable-AdmAccount {Jan}");

        var lines = TestSessions.Text(items).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var header = lines.First(l => l.StartsWith("Object", StringComparison.Ordinal));
        Assert.Matches("^Object +Change +Before +After +Note +DistinguishedName", header);
    }

    [Fact]
    public async Task A_line_with_a_password_name_is_not_remembered()
    {
        await using var harness = await PlanHarness.CreateAsync();

        Assert.False(harness.Session.ShouldRemember($"Set-AdmObject {Jan} -Replace @{{ pwdLastSet = '0' }}"));
        Assert.True(harness.Session.ShouldRemember($"Set-AdmObject {Jan} -Replace @{{ title = 'x' }}"));
    }

    [Fact]
    public async Task Completion_offers_attribute_names_and_containers()
    {
        await using var harness = await PlanHarness.CreateAsync();

        var command = await harness.Session.CompleteAsync("Set-AdmOb", 9, Ct);
        var attribute = await harness.Session.CompleteAsync($"Set-AdmObject {Jan} -Clear descr", $"Set-AdmObject {Jan} -Clear descr".Length, Ct);
        var container = await harness.Session.CompleteAsync($"Move-AdmObject {Jan} -TargetPath DC=", $"Move-AdmObject {Jan} -TargetPath DC=".Length, Ct);

        Assert.Contains(command.Matches, m => m.Text == "Set-AdmObject");
        Assert.Contains(attribute.Matches, m => m.Text == "description");
        Assert.Contains(container.Matches, m => m.ListText == "DC=contoso,DC=test");
    }
}
