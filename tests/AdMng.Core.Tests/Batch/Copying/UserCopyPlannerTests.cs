using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Batch.Copying;
using AdMng.Core.Batch.Creation;
using AdMng.Core.Directory;
using AdMng.Core.Model;
using AdMng.Core.Security;
using AdMng.Testing;

namespace AdMng.Core.Tests.Batch.Copying;

/// <summary>
/// The plans of "copy user" through the real F3 planner and <see cref="BatchExecutor"/> on the fake (docs/dev/p3-copy-user.md 5
/// and 9).
/// </summary>
public sealed class UserCopyPlannerTests
{
    private const string Password = "Zimowe-Słońce-2026!";

    private readonly UserCopyTestBed _bed = new();

    private async Task<(UserCopyComputation Computation, ChangePlan Plan)> PlanAsync(UserCopyRequest request, string? password = Password)
    {
        var computation = await _bed.ComputeAsync(request);
        Assert.False(computation.HasRunErrors, string.Join(", ", computation.Issues.Select(i => i.Code)));
        return (computation, _bed.Planner.BuildPlan(computation, password, "Kopia użytkownika"));
    }

    private static string[] Steps(ObjectPlan plan) =>
    [
        .. plan.Changes.Select(c => c.Action == ChangeAction.Modify ? "Modify " + string.Join("+", c.Attributes.Select(a => a.Attribute)) : c.Action.ToString()),
    ];

    private static string[] Codes(ObjectPlan plan) => [.. plan.Issues.Select(i => i.Code)];

    private void TemplateLocked()
    {
        _bed.Session.SetValues(_bed.Template, Attr.UserAccountControl,
            (int)(UserAccountControl.NormalAccount | UserAccountControl.DontExpirePassword | UserAccountControl.NotDelegated));
        _bed.Builder.SetSecurityDescriptor(_bed.Template, _bed.DomainAdminsSid,
            new FakeAce(FakeAce.AccessDeniedObject, 0, 0x100, PasswordChangeRights.SelfSid, ExtendedRights.ChangePassword),
            new FakeAce(FakeAce.AccessDeniedObject, 0, 0x100, PasswordChangeRights.EveryoneSid, ExtendedRights.ChangePassword));
    }

    [Fact]
    public async Task ACopy_GetsTheValuesOptionsPermissionsManagerAndGroups_OfTheTemplate()
    {
        TemplateLocked();
        _bed.UsePrimaryGroup(keepDomainUsers: false);
        var template = await _bed.ReadAsync();
        var (computation, plan) = await PlanAsync(_bed.Request(template));

        Assert.Equal("firma.pl", computation.UpnSuffix);
        var single = Assert.Single(plan.Objects);
        Assert.Null(single.PowerShell);
        Assert.Equal(
            ["Create", "ResetPassword", "Modify userAccountControl", "ModifySecurity", "Modify manager", "AddMember", "AddMember",
                "AddMember", "Modify primaryGroupID", "RemoveMember"],
            Steps(single));
        Assert.Equal(Password, single.Changes[1].Password);
        Assert.DoesNotContain(single.Issues, i => i.Severity == IssueSeverity.Error);

        var result = await _bed.ExecuteAsync(plan);

        var dn = Assert.Single(result.Objects).FinalDn;
        Assert.Equal(ObjectResultStatus.Succeeded, result.Objects[0].Status);
        Assert.Equal($"CN=Zofia Żak,{_bed.Sample.NewEmployeesOu}", dn);
        Assert.Equal(["zofia.zak"], _bed.Values(dn, Attr.SamAccountName));
        Assert.Equal(["zofia.zak@firma.pl"], _bed.Values(dn, Attr.UserPrincipalName));
        Assert.Equal(["Zofia"], _bed.Values(dn, Attr.GivenName));
        Assert.Equal(["Dział IT"], _bed.Values(dn, Attr.Department));
        Assert.Equal(["Contoso Sp. z o.o."], _bed.Values(dn, Attr.Company));
        Assert.Equal(["Łódź"], _bed.Values(dn, Attr.City));
        Assert.Equal(["90-001"], _bed.Values(dn, Attr.PostalCode));
        Assert.Equal(["PL"], _bed.Values(dn, Attr.Country));
        Assert.Equal(["Poland"], _bed.Values(dn, Attr.CountryName));
        Assert.Equal(["616"], _bed.Values(dn, Attr.CountryCode));
        Assert.Equal(["MPK-100"], _bed.Values(dn, FakeSchema.CopiedCustomAttribute));
        Assert.Equal([_bed.Company.ZbigniewKazmierczak], _bed.Values(dn, "assistant"));
        Assert.Equal([_bed.Company.JanKowalski], _bed.Values(dn, Attr.Manager));
        Assert.Equal([@"\\fs01\home$\zofia.zak"], _bed.Values(dn, Attr.HomeDirectory));
        Assert.Equal(["H:"], _bed.Values(dn, Attr.HomeDrive));
        Assert.Equal([@"\\fs01\profiles$\zofia.zak"], _bed.Values(dn, Attr.ProfilePath));
        Assert.Equal(["zofia.zak.bat"], _bed.Values(dn, Attr.ScriptPath));
        Assert.Equal(["WAW-PC001,WAW-PC002"], _bed.Values(dn, Attr.UserWorkstations));
        Assert.Equal(UserCopyTestBed.OfficeHours, _bed.Session.Snapshot(dn)!.GetBytes(Attr.LogonHours));
        Assert.Equal([AdConvert.ToFileTime(UserCopyTestBed.Expiry).ToString(CultureInfo.InvariantCulture)], _bed.Values(dn, Attr.AccountExpires));

        // Never copied: unmarked, unique or identity values.
        foreach (var attribute in new[] { Attr.Mail, Attr.EmployeeId, "msRADIUSFramedIPAddress", Attr.Title, Attr.StreetAddress, FakeSchema.UncopiedCustomAttribute })
        {
            Assert.Empty(_bed.Values(dn, attribute));
        }

        // Options: never expires and sensitive, so no "must change"; cannot change is the two deny entries.
        Assert.Equal([((int)(UserAccountControl.NormalAccount | UserAccountControl.DontExpirePassword | UserAccountControl.NotDelegated))
            .ToString(CultureInfo.InvariantCulture)], _bed.Values(dn, Attr.UserAccountControl));
        Assert.NotEqual(["0"], _bed.Values(dn, Attr.PwdLastSet));
        Assert.True(PasswordChangeRights.IsForbidden(_bed.SecurityDescriptor(dn)));

        // Groups: the checked memberships, the primary group instead of Domain Users.
        Assert.Equal([_bed.Company.GroupIt, _bed.ProjectGroup], _bed.Values(dn, Attr.MemberOf).Order(StringComparer.Ordinal));
        var rid = AdConvert.GetRid(_bed.Values(_bed.PrimaryGroup, Attr.ObjectSid)[0])!.Value;
        Assert.Equal([rid.ToString(CultureInfo.InvariantCulture)], _bed.Values(dn, Attr.PrimaryGroupId));
        Assert.DoesNotContain(dn, _bed.Values(_bed.Builder.DomainUsersDn, Attr.Member), StringComparer.OrdinalIgnoreCase);
        Assert.Single(_bed.Session.PasswordResets);
    }

    [Fact]
    public async Task ThePrimaryGroup_KeepsDomainUsers_WhenTheTemplateIsInIt()
    {
        _bed.UsePrimaryGroup(keepDomainUsers: true);
        var template = await _bed.ReadAsync();
        var (_, plan) = await PlanAsync(_bed.Request(template));

        Assert.DoesNotContain(ChangeAction.RemoveMember, plan.Objects[0].Changes.Select(c => c.Action));
        var result = await _bed.ExecuteAsync(plan);

        Assert.Equal(1, result.SucceededCount);
        Assert.Contains(result.Objects[0].FinalDn, _bed.Values(_bed.Builder.DomainUsersDn, Attr.Member), StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AnUncheckedPrimaryGroup_LeavesDomainUsersPrimary()
    {
        _bed.UsePrimaryGroup(keepDomainUsers: false);
        var template = await _bed.ReadAsync();
        var request = _bed.Request(template);
        var (_, plan) = await PlanAsync(request with { GroupDns = [.. request.GroupDns.Where(dn => dn != _bed.PrimaryGroup)] });

        Assert.DoesNotContain("Modify primaryGroupID", Steps(plan.Objects[0]));
        var result = await _bed.ExecuteAsync(plan);

        Assert.Equal(["513"], _bed.Values(result.Objects[0].FinalDn, Attr.PrimaryGroupId));
    }

    [Fact]
    public async Task PrivilegedGroups_AreAddedOnlyWhenChecked_WithAWarning()
    {
        var template = await _bed.ReadAsync();
        var (_, plan) = await PlanAsync(_bed.Request(template));
        Assert.DoesNotContain(UserCopyIssueCodes.PrivilegedGroupIncluded, Codes(plan.Objects[0]));
        Assert.DoesNotContain(_bed.ProtectedGroup, plan.Objects[0].Changes.Select(c => c.TargetDn));

        var all = _bed.Request(template) with { GroupDns = [.. template.Groups.Select(g => g.DistinguishedName)] };
        var (computation, checkedPlan) = await PlanAsync(all);

        var warnings = checkedPlan.Objects[0].Issues.Where(i => i.Code == UserCopyIssueCodes.PrivilegedGroupIncluded).ToList();
        Assert.Equal(["Backup Operators", "GG_Admini_Serwerów"], warnings.Select(i => i.Arguments[0]));
        Assert.Equal(BulkRowStatus.Warning, computation.Rows[0].Status);
        Assert.Equal(4, checkedPlan.Objects[0].Changes.Count(c => c.Action == ChangeAction.AddMember));
    }

    [Fact]
    public async Task ADisabledTemplate_KeepsTheCopyDisabled_AndTheOptionsGetTheirOwnStep()
    {
        _bed.Session.SetValues(_bed.Template, Attr.UserAccountControl,
            (int)(UserAccountControl.NormalAccount | UserAccountControl.AccountDisable | UserAccountControl.SmartcardRequired));
        var template = await _bed.ReadAsync();
        var (_, plan) = await PlanAsync(_bed.Request(template));

        Assert.Equal(["Create", "ResetPassword", "Modify pwdLastSet", "Modify userAccountControl", "Modify manager", "AddMember", "AddMember"],
            Steps(plan.Objects[0]));
        Assert.Contains(UserCopyIssueCodes.SmartCardReplacesPassword, Codes(plan.Objects[0]));
        var result = await _bed.ExecuteAsync(plan);

        Assert.Equal(1, result.SucceededCount);
        var dn = result.Objects[0].FinalDn;
        var expected = (int)(UserAccountControl.NormalAccount | UserAccountControl.AccountDisable | UserAccountControl.SmartcardRequired);
        Assert.Equal([expected.ToString(CultureInfo.InvariantCulture)], _bed.Values(dn, Attr.UserAccountControl));
        Assert.Equal(["0"], _bed.Values(dn, Attr.PwdLastSet));
    }

    [Fact]
    public async Task WithoutAPassword_TheAccountIsDisabled_WithItsOptions()
    {
        _bed.Session.SetValues(_bed.Template, Attr.UserAccountControl, (int)(UserAccountControl.NormalAccount | UserAccountControl.DontExpirePassword));
        var template = await _bed.ReadAsync();
        var (_, plan) = await PlanAsync(_bed.Request(template) with { SetPassword = false }, password: null);

        Assert.Equal(["Create", "Modify userAccountControl", "Modify manager", "AddMember", "AddMember"], Steps(plan.Objects[0]));
        Assert.False(plan.ContainsPasswords);
        var result = await _bed.ExecuteAsync(plan);

        var expected = (int)(UserAccountControl.NormalAccount | UserAccountControl.AccountDisable | UserAccountControl.DontExpirePassword);
        Assert.Equal([expected.ToString(CultureInfo.InvariantCulture)], _bed.Values(result.Objects[0].FinalDn, Attr.UserAccountControl));
    }

    [Fact]
    public async Task MustChangeAtLogon_IsOnByDefault()
    {
        var template = await _bed.ReadAsync();
        var (_, plan) = await PlanAsync(_bed.Request(template));

        Assert.Equal("Modify userAccountControl+pwdLastSet", Steps(plan.Objects[0])[2]);
        var result = await _bed.ExecuteAsync(plan);

        var dn = result.Objects[0].FinalDn;
        Assert.Equal(["512"], _bed.Values(dn, Attr.UserAccountControl));
        Assert.Equal(["0"], _bed.Values(dn, Attr.PwdLastSet));
    }

    [Fact]
    public async Task SeveralPeople_GetNumberedNamesGeneratedPasswordsAndTheirOwnPaths()
    {
        var template = await _bed.ReadAsync();
        var request = _bed.Request(template,
            UserCopyTestBed.Person("Zofia", "Żak"), UserCopyTestBed.Person("Bogdan", "Łoś"), UserCopyTestBed.Person("Iga", "Ćwik")) with
        {
            Rules = new BulkCreateRules
            {
                Attributes =
                [
                    new(Attr.SamAccountName, "kd{$nr:201}"), new(Attr.UserPrincipalName, "{sAMAccountName}"),
                    new(Attr.Cn, "{givenName} {sn}"), new(Attr.DisplayName, "{givenName} {sn}"),
                ],
            },
        };
        var (computation, plan) = await PlanAsync(request, password: "ignored");

        Assert.Equal(["kd202", "kd204", "kd206"], computation.Rows.Select(r => r.Row.Value(Attr.SamAccountName)));
        var passwords = plan.Objects.Select(o => o.Changes.Single(c => c.Action == ChangeAction.ResetPassword).Password!).ToList();
        Assert.Equal(3, passwords.Distinct().Count());
        Assert.All(passwords, p => Assert.Equal(16, p.Length));
        var result = await _bed.ExecuteAsync(plan);

        Assert.Equal(3, result.SucceededCount);
        foreach (var (obj, number) in result.Objects.Zip(["kd202", "kd204", "kd206"]))
        {
            Assert.Equal([$@"\\fs01\home$\{number}"], _bed.Values(obj.FinalDn, Attr.HomeDirectory));
            Assert.Equal(["Dział IT"], _bed.Values(obj.FinalDn, Attr.Department));
            Assert.Contains(obj.FinalDn, _bed.Values(_bed.Company.GroupIt, Attr.Member), StringComparer.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task GeneratedPasswords_AreNeverShorterThanTheDomainMinimum()
    {
        _bed.Session.SetValues(_bed.Builder.DomainDn, "minPwdLength", "20");
        var template = await _bed.ReadAsync();
        var (_, plan) = await PlanAsync(_bed.Request(template, UserCopyTestBed.Person("Zofia", "Żak"), UserCopyTestBed.Person("Iga", "Ćwik")), null);

        Assert.All(plan.Objects, o => Assert.Equal(20, o.Changes.Single(c => c.Action == ChangeAction.ResetPassword).Password!.Length));
    }

    [Fact]
    public async Task TypedNames_WinOverTheRules()
    {
        var template = await _bed.ReadAsync();
        var person = new UserCopyPerson
        {
            GivenName = "Zofia",
            Surname = "Żak",
            Name = "Zosia Żak",
            DisplayName = "Zofia Żak (Łódź)",
            SamAccountName = "zzak",
            UserPrincipalName = "zosia",
            Mail = "zosia.zak@contoso.com",
        };
        var (computation, plan) = await PlanAsync(_bed.Request(template, person));

        var row = computation.Rows[0].Row;
        Assert.Equal(("Zosia Żak", "zzak", "zosia@firma.pl"), (row.Value(Attr.Cn), row.Value(Attr.SamAccountName), row.Value(Attr.UserPrincipalName)));
        var result = await _bed.ExecuteAsync(plan);

        var dn = result.Objects[0].FinalDn;
        Assert.Equal(["Zofia Żak (Łódź)"], _bed.Values(dn, Attr.DisplayName));
        Assert.Equal(["zosia.zak@contoso.com"], _bed.Values(dn, Attr.Mail));
        Assert.Equal([@"\\fs01\home$\zzak"], _bed.Values(dn, Attr.HomeDirectory));
    }

    [Fact]
    public async Task ATakenTypedName_IsAnError_NeverChanged()
    {
        var template = await _bed.ReadAsync();
        var person = new UserCopyPerson { GivenName = "Zofia", Surname = "Żak", SamAccountName = "jan.kowalski" };
        var (computation, plan) = await PlanAsync(_bed.Request(template, person));

        Assert.Equal(BulkRowStatus.Error, computation.Rows[0].Status);
        Assert.Contains(plan.Objects[0].Issues, i => i.Code == BulkCreateIssueCodes.DuplicateInDirectory);
        Assert.Equal(["Create"], Steps(plan.Objects[0]));
        var result = await _bed.ExecuteAsync(plan);

        Assert.Equal(ObjectResultStatus.Skipped, result.Objects[0].Status);
    }

    [Fact]
    public async Task UncheckedAttributes_AreLeftOut()
    {
        var template = await _bed.ReadAsync();
        var request = _bed.Request(template) with { ExcludedAttributes = ["department", "MANAGER", "logonHours", "userWorkstations"] };
        var (_, plan) = await PlanAsync(request);

        var created = plan.Objects[0].Changes[0].Attributes.Select(a => a.Attribute).ToList();
        Assert.DoesNotContain(Attr.Department, created);
        Assert.DoesNotContain(Attr.LogonHours, created);
        Assert.DoesNotContain(Attr.UserWorkstations, created);
        Assert.Contains(Attr.Company, created);
        Assert.DoesNotContain("Modify manager", Steps(plan.Objects[0]));
    }

    [Fact]
    public async Task AnInetOrgPersonTemplate_CreatesAnInetOrgPerson()
    {
        var dn = _bed.Builder.AddUser("Olga", "Sęk", _bed.Company.ItOu, new Dictionary<string, object?>
        {
            [Attr.ObjectClass] = new[] { "top", "person", "organizationalPerson", "user", "inetOrgPerson" },
            [Attr.Department] = "Dział IT",
        });
        var template = await _bed.ReadAsync(dn);
        var (_, plan) = await PlanAsync(_bed.Request(template) with { ExpiresAt = null });

        Assert.Equal(ObjectKind.InetOrgPerson, template.Kind);
        Assert.Equal(["inetOrgPerson"], plan.Objects[0].Changes[0].Attributes.Single(a => a.Attribute == Attr.ObjectClass).NewValues);
        Assert.DoesNotContain(plan.Objects[0].Changes[0].Attributes, a => a.Attribute == Attr.AccountExpires);
        var result = await _bed.ExecuteAsync(plan);

        Assert.Equal(1, result.SucceededCount);
        Assert.Contains("inetOrgPerson", _bed.Values(result.Objects[0].FinalDn, Attr.ObjectClass));
    }

    [Fact]
    public async Task ARuleSeesTheTemplateValues_AndAComputedValueWins()
    {
        var template = await _bed.ReadAsync();
        var request = _bed.Request(template) with
        {
            Rules = UserCopyTestBed.StandardRules with
            {
                Attributes =
                [
                    .. UserCopyTestBed.StandardRules.Attributes,
                    new(Attr.Description, "{givenName} – {department}, {company}"),
                    new(Attr.Company, "Contoso Nowa"),
                ],
            },
        };
        var (_, plan) = await PlanAsync(request);
        var result = await _bed.ExecuteAsync(plan);

        var dn = result.Objects[0].FinalDn;
        Assert.Equal(["Zofia – Dział IT, Contoso Nowa"], _bed.Values(dn, Attr.Description));
        Assert.Equal(["Contoso Nowa"], _bed.Values(dn, Attr.Company));
        Assert.Equal(["Dział IT"], _bed.Values(dn, Attr.Department));
    }

    [Fact]
    public async Task AProfileSuffixOutsideTheForest_GivesWayToTheDomain_WithAWarning()
    {
        _bed.Session.SetValues(_bed.Template, Attr.UserPrincipalName, "anna.nowak@obce.example");
        var template = await _bed.ReadAsync();
        var request = _bed.Request(template) with { Rules = UserCopyTestBed.StandardRules with { UpnSuffix = "literowka.example" } };

        var (computation, plan) = await PlanAsync(request);

        Assert.Equal("contoso.test", computation.UpnSuffix);
        var warning = Assert.Single(computation.Issues, i => i.Code == UserCopyIssueCodes.ProfileUpnSuffixMissing);
        Assert.Equal(["literowka.example", "contoso.test"], warning.Arguments);
        Assert.Contains(UserCopyIssueCodes.ProfileUpnSuffixMissing, Codes(Assert.Single(plan.Objects)));

        // A picked suffix is the operator's: nothing of the profile is taken or said.
        var (picked, _) = await PlanAsync(request with { UpnSuffix = "firma.pl" });
        Assert.DoesNotContain(picked.Issues, i => i.Code == UserCopyIssueCodes.ProfileUpnSuffixMissing);
    }

    [Fact]
    public async Task APathThatStillHoldsTheTemplateName_IsWarned()
    {
        _bed.Session.SetValues(_bed.Template, Attr.HomeDirectory, @"\\fs01\home$\anna.nowak_stare");
        var template = await _bed.ReadAsync();
        var (computation, plan) = await PlanAsync(_bed.Request(template));

        var warning = Assert.Single(computation.Rows[0].Issues, i => i.Code == UserCopyIssueCodes.TemplateNameInPath);
        Assert.Equal(Attr.HomeDirectory, warning.Attribute);
        Assert.Contains(plan.Objects[0].Issues, i => i.Code == UserCopyIssueCodes.TemplateNameInPath);
        Assert.Equal(BulkRowStatus.Warning, computation.Rows[0].Status);
    }

    [Fact]
    public async Task WithoutTheRightOnDomainUsers_TheRunWarns()
    {
        _bed.UsePrimaryGroup(keepDomainUsers: false);
        _bed.Session.SetPermissions(_bed.Builder.DomainUsersDn, new EffectivePermissions { IsKnown = true });
        var template = await _bed.ReadAsync();
        var (computation, plan) = await PlanAsync(_bed.Request(template));

        Assert.Contains(computation.Issues, i => i.Code == UserCopyIssueCodes.DomainUsersNotRemovable);
        Assert.Contains(UserCopyIssueCodes.DomainUsersNotRemovable, Codes(plan.Objects[0]));
    }

    [Fact]
    public async Task AMissingPrimaryGroup_IsNotSet()
    {
        _bed.UsePrimaryGroup(keepDomainUsers: false);
        var template = await _bed.ReadAsync();
        await _bed.Session.DeleteAsync(_bed.PrimaryGroup, subtree: false, UserCopyTestBed.Ct);
        var (computation, plan) = await PlanAsync(_bed.Request(template));

        Assert.Contains(computation.Issues, i => i.Code == UserCopyIssueCodes.PrimaryGroupNotSet);
        Assert.DoesNotContain("Modify primaryGroupID", Steps(plan.Objects[0]));
        Assert.DoesNotContain("RemoveMember", Steps(plan.Objects[0]));
    }

    [Fact]
    public async Task AFailedStep_StopsTheObject_AndUndoDeletesTheAccount()
    {
        _bed.UsePrimaryGroup(keepDomainUsers: false);
        var template = await _bed.ReadAsync();
        var (_, plan) = await PlanAsync(_bed.Request(template));
        _bed.Session.FailNext(FakeOperationKind.Modify, _bed.ProjectGroup, DirectoryErrorKind.AccessDenied);

        var result = await _bed.ExecuteAsync(plan);

        var only = Assert.Single(result.Objects);
        Assert.Equal(ObjectResultStatus.PartiallySucceeded, only.Status);
        Assert.Equal(["513"], _bed.Values(only.FinalDn, Attr.PrimaryGroupId));

        var undo = new RollbackPlanner().CreateRollbackPlan(result);
        var delete = Assert.Single(undo.Objects);
        Assert.Equal([ChangeAction.Delete], delete.Changes.Select(c => c.Action));
        await _bed.ExecuteAsync(undo);
        Assert.False(_bed.Session.Exists(only.FinalDn));
    }

    [Fact]
    public async Task PowerShell_WritesEveryStep_AndNoPassword()
    {
        TemplateLocked();
        _bed.UsePrimaryGroup(keepDomainUsers: false);
        var template = await _bed.ReadAsync();
        var (_, plan) = await PlanAsync(_bed.Request(template));

        var script = new PowerShellExporter().Export(plan, null, _bed.Session.Schema);

        foreach (var expected in new[]
                 {
                     "New-ADObject -Name 'Zofia Żak' -Type 'user'", "logonHours=[byte[]](0x", "homeDirectory='\\\\fs01\\home$\\zofia.zak'",
                     "Set-ADAccountPassword -Identity $dn -Reset", "-Replace @{userAccountControl=1114624}", "AddAccessRule",
                     "-Replace @{manager=", "-Add @{member=$dn}", "-Replace @{primaryGroupID=", "-Remove @{member=$dn}",
                 })
        {
            Assert.Contains(expected, script, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("New-ADUser", script, StringComparison.Ordinal);
        Assert.DoesNotContain(Password, script, StringComparison.Ordinal);
        Assert.Equal(3, script.Split("-Add @{member=$dn}").Length - 1);
    }

    [Fact]
    public async Task TheAudit_HasNoPassword_AndNothingPrintsOne()
    {
        var template = await _bed.ReadAsync();
        var request = _bed.Request(template);
        var (computation, plan) = await PlanAsync(request);
        await _bed.ExecuteAsync(plan);

        Assert.NotEmpty(_bed.Audit.Entries);
        Assert.DoesNotContain(_bed.Audit.Entries, e => e.OldValue?.Contains(Password, StringComparison.Ordinal) == true
            || e.NewValue?.Contains(Password, StringComparison.Ordinal) == true);
        foreach (var text in new[]
                 {
                     request.ToString(), request.People[0].ToString(), computation.ToString(), computation.Rows[0].ToString(),
                     plan.Objects[0].Changes[1].ToString(),
                 })
        {
            Assert.DoesNotContain(Password, text, StringComparison.Ordinal);
            Assert.DoesNotContain("Zofia", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Anna", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task AnUnusableTemplate_OrNobody_CannotBeComputed()
    {
        var template = await _bed.ReadAsync();
        var broken = await _bed.ReadAsync(_bed.Company.Computer1);

        await Assert.ThrowsAsync<ArgumentException>(() => _bed.ComputeAsync(_bed.Request(broken)));
        await Assert.ThrowsAsync<ArgumentException>(() => _bed.ComputeAsync(_bed.Request(template) with { People = [] }));
    }

    [Fact]
    public async Task APersonWithTheSameNameAsAnExistingAccount_IsWarned()
    {
        var template = await _bed.ReadAsync();
        var (computation, plan) = await PlanAsync(_bed.Request(template, UserCopyTestBed.Person("Anna", "Nowak")));

        var warning = Assert.Single(computation.Rows[0].Row.Issues, i => i.Code == BulkCreateIssueCodes.PossibleExistingAccount);
        Assert.Equal(BulkRowStatus.Warning, computation.Rows[0].Status);
        Assert.Contains(warning, plan.Objects[0].Issues);
        Assert.Equal(["anna.nowak2"], plan.Objects[0].Changes[0].Attributes.Single(a => a.Attribute == Attr.SamAccountName).NewValues);
        Assert.Equal([@"\\fs01\home$\anna.nowak2"], plan.Objects[0].Changes[0].Attributes.Single(a => a.Attribute == Attr.HomeDirectory).NewValues);
    }

    [Fact]
    public async Task NoNamingRuleForTheName_IsAnError_NotAWrite()
    {
        var template = await _bed.ReadAsync();
        var request = _bed.Request(template) with { Rules = new BulkCreateRules() };
        var computation = await _bed.ComputeAsync(request);

        Assert.Equal(BulkRowStatus.Error, computation.Rows[0].Status);
        var plan = _bed.Planner.BuildPlan(computation, Password, "Kopia");
        Assert.All(plan.Objects, o => Assert.True(o.HasErrors));
    }
}
