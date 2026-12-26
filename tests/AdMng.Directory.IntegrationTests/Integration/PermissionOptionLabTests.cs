using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Audit;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Security;
using AdMng.Core.Templates;
using AdMng.Directory.IntegrationTests.Infrastructure;

namespace AdMng.Directory.IntegrationTests.Integration;

/// <summary>
/// The permission-based account options (docs/dev/p5-acl.md) against the Samba lab: the program writes them through the
/// change plan and the DC enforces them. Everything happens below an OU of the test in this run's OU, so the run OU's own
/// DACL is never changed.
/// </summary>
public sealed class PermissionOptionLabTests(LabFixture lab)
{
    private static readonly BatchOptions Options = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private IDirectorySession Admin => lab.Admin;

    [Fact]
    public async Task Reader_GetsTheDaclOnly_AndSeesNoOptionOnANewUser()
    {
        LabSettings.RequireLab();
        var ou = await lab.CreateOuAsync(TestNames.Unique("Uprawnienia odczyt"));
        var user = await lab.CreateUserAsync(ou, "Zażółć Odczytany");

        var search = new DirectorySearch
        {
            BaseDn = user,
            Scope = SearchScope.Base,
            Attributes = [Attr.NtSecurityDescriptor],
            SecurityDescriptorParts = SecurityDescriptorRights.Dacl,
        };
        await foreach (var found in Admin.SearchAsync(search, Ct))
        {
            Assert.True(SecurityDescriptorSummary.TryParse(found.GetBytes(Attr.NtSecurityDescriptor)!, out var summary));
            Assert.Null(summary!.Owner);
            Assert.NotEmpty(summary.Aces);
        }

        var reading = await new PermissionOptionReader(Admin).ReadAsync(user, Ct);
        Assert.Equal(PermissionOptionValue.Off, reading.ProtectFromDeletion);
        Assert.Equal(PermissionOptionValue.Off, reading.CannotChangePassword);
        Assert.True(reading.CanWriteDacl);
    }

    [Fact]
    public async Task Protection_StopsTheDelete_AndLeavesTheParentEntryWhenTurnedOff()
    {
        LabSettings.RequireLab();
        var ou = await lab.CreateOuAsync(TestNames.Unique("Chronione"));
        var user = await lab.CreateUserAsync(ou, "Chroniony Łukasz");
        var inner = await lab.CreateOuAsync("Chroniona jednostka", ou);
        var owner = await OwnerAsync(user);
        try
        {
            var result = await RunAsync([user, inner], new SetPermissionOptionOperation(PermissionOption.ProtectFromDeletion, true));
            Assert.Equal(3, result.SucceededCount); // the two objects and their parent OU
            var reader = new PermissionOptionReader(Admin);
            Assert.Equal(PermissionOptionValue.On, (await reader.ReadAsync(user, Ct)).ProtectFromDeletion);
            Assert.Equal(PermissionOptionValue.On, (await reader.ReadAsync(inner, Ct)).ProtectFromDeletion);
            Assert.Equal(owner, await OwnerAsync(user)); // only the DACL was written

            foreach (var protectedDn in new[] { user, inner })
            {
                var refused = await Assert.ThrowsAsync<DirectoryException>(() => Admin.DeleteAsync(protectedDn, subtree: false, Ct));
                Assert.Equal(50, refused.LdapResultCode);
                Assert.Equal(DirectoryErrorKind.AccessDenied, refused.Kind);
            }

            Assert.Equal(2, (await RunAsync([user, inner], new SetPermissionOptionOperation(PermissionOption.ProtectFromDeletion, false))).SucceededCount);
            Assert.Equal(PermissionOptionValue.Off, (await reader.ReadAsync(user, Ct)).ProtectFromDeletion);
            Assert.Contains(await ExplicitAcesAsync(ou), a => a is { Qualifier: AceQualifier.Deny, TrusteeSid: "S-1-1-0", Mask: 0x2 });
            await Admin.DeleteAsync(user, subtree: false, Ct);
            await Admin.DeleteAsync(inner, subtree: false, Ct);
        }
        finally
        {
            // The cleanup of the run OU cannot delete what stays protected.
            await UnprotectAsync(user, inner);
        }
    }

    [Fact]
    public async Task CannotChangePassword_IsEnforced_AndRolledBack()
    {
        LabSettings.RequireLab();
        var ou = await lab.CreateOuAsync(TestNames.Unique("Hasla stale"));
        var (target, _) = await CreateAccountAsync(ou, "Stałe Hasło", out var password);
        var (_, actorUpn) = await CreateAccountAsync(ou, "Zmieniający Hasło", out var actorPassword);
        var newPassword = TestNames.Password();
        var before = await ExplicitAcesAsync(target);

        var plan = await PlanAsync([target], new SetPermissionOptionOperation(PermissionOption.CannotChangePassword, true));
        var result = await ExecuteAsync(plan);
        Assert.Equal(1, result.SucceededCount);
        Assert.Equal(PermissionOptionValue.On, (await new PermissionOptionReader(Admin).ReadAsync(target, Ct)).CannotChangePassword);

        // No password age policy stands in the way: the account must change it (set after the option, which ADUC would refuse).
        await Admin.ModifyAsync(target, [AttributeModification.Replace(Attr.PwdLastSet, "0")], null, Ct);
        await using (var actor = await LabFixture.ConnectAsync(LabSettings.Tls(actorUpn), actorPassword, cancellationToken: Ct))
        {
            var refused = await Assert.ThrowsAsync<DirectoryException>(() => ChangePasswordAsync(actor, target, password, newPassword));
            Assert.Equal(19, refused.LdapResultCode);

            var undo = await ExecuteAsync(new RollbackPlanner().CreateRollbackPlan(result));
            Assert.Equal(1, undo.SucceededCount);
            Assert.Equal(PermissionOptionValue.Off, (await new PermissionOptionReader(Admin).ReadAsync(target, Ct)).CannotChangePassword);
            Assert.Equal(Summaries(before), Summaries(await ExplicitAcesAsync(target)));

            await ChangePasswordAsync(actor, target, password, newPassword);
        }
    }

    [Fact]
    public async Task Manager_CanUpdateTheMembersOnlyWithTheOption()
    {
        LabSettings.RequireLab();
        var ou = await lab.CreateOuAsync(TestNames.Unique("Menedżer grupy"));
        var (manager, managerUpn) = await CreateAccountAsync(ou, "Kierownik Grażyna", out var managerPassword);
        var (other, otherUpn) = await CreateAccountAsync(ou, "Kierownik Paweł", out var otherPassword);
        var member = await lab.CreateContactAsync(ou, "Żaneta Członkowska");
        var second = await lab.CreateContactAsync(ou, "Zbigniew Członek");
        var group = DistinguishedName.Parse(ou).Child("CN", TestNames.Unique("GG_Menedżera")).ToString();
        await Admin.AddAsync(group, new Dictionary<string, IReadOnlyList<object>>
        {
            [Attr.ObjectClass] = ["top", ObjectClasses.Group],
            [Attr.SamAccountName] = [TestNames.SamAccountName()],
            [Attr.ManagedBy] = [manager],
        }, Ct);

        await using var asManager = await LabFixture.ConnectAsync(LabSettings.Plain(managerUpn), managerPassword, cancellationToken: Ct);
        await using var asOther = await LabFixture.ConnectAsync(LabSettings.Plain(otherUpn), otherPassword, cancellationToken: Ct);
        await AssertRefusedAsync(asManager, group, member);

        Assert.Equal(1, (await RunAsync([group], new SetPermissionOptionOperation(PermissionOption.ManagerCanUpdateMembership, true))).SucceededCount);
        Assert.Equal(PermissionOptionValue.On, (await new PermissionOptionReader(Admin).ReadAsync(group, Ct)).ManagerCanUpdateMembership);
        await asManager.ModifyAsync(group, [AttributeModification.Add(Attr.Member, member)], null, Ct);

        // Another manager in the same request: the entry moves with it.
        var moved = await RunAsync(
            [group],
            new SetAttributeOperation(Attr.ManagedBy, other),
            new SetPermissionOptionOperation(PermissionOption.ManagerCanUpdateMembership, true));
        Assert.Equal(1, moved.SucceededCount);
        await AssertRefusedAsync(asManager, group, second);
        await asOther.ModifyAsync(group, [AttributeModification.Add(Attr.Member, second)], null, Ct);

        Assert.Equal(1, (await RunAsync([group], new SetPermissionOptionOperation(PermissionOption.ManagerCanUpdateMembership, false))).SucceededCount);
        var refused = await Assert.ThrowsAsync<DirectoryException>(
            () => asOther.ModifyAsync(group, [AttributeModification.Delete(Attr.Member, second)], null, Ct));
        Assert.Equal(DirectoryErrorKind.AccessDenied, refused.Kind);
    }

    private static async Task AssertRefusedAsync(IDirectorySession session, string group, string member)
    {
        var refused = await Assert.ThrowsAsync<DirectoryException>(
            () => session.ModifyAsync(group, [AttributeModification.Add(Attr.Member, member)], null, Ct));
        Assert.Equal(DirectoryErrorKind.AccessDenied, refused.Kind);
    }

    private static Task ChangePasswordAsync(IDirectorySession session, string dn, string oldPassword, string newPassword) =>
        session.ModifyAsync(
            dn,
            [
                AttributeModification.Delete(Attr.UnicodePwd, AdConvert.EncodeUnicodePwd(oldPassword)),
                AttributeModification.Add(Attr.UnicodePwd, AdConvert.EncodeUnicodePwd(newPassword)),
            ],
            null,
            Ct);

    /// <summary>An enabled user with a password set by the administrator (over LDAPS).</summary>
    private Task<(string Dn, string Upn)> CreateAccountAsync(string ou, string cn, out string password)
    {
        password = TestNames.Password();
        return CreateAsync(ou, cn, password);

        async Task<(string, string)> CreateAsync(string parent, string name, string secret)
        {
            var sam = TestNames.SamAccountName();
            var upn = $"{sam}@{LabSettings.DomainDns}";
            var dn = await lab.CreateUserAsync(parent, name, new Dictionary<string, string>
            {
                [Attr.SamAccountName] = sam,
                [Attr.UserPrincipalName] = upn,
            });
            await using var secure = await LabFixture.ConnectAsync(LabSettings.Tls(LabSettings.AdminUser), LabSettings.AdminPassword, cancellationToken: Ct);
            await secure.ResetPasswordAsync(dn, secret, Ct);
            await secure.ModifyAsync(
                dn,
                [AttributeModification.Replace(Attr.UserAccountControl, ((int)UserAccountControl.NormalAccount).ToString(CultureInfo.InvariantCulture))],
                null,
                Ct);
            return (dn, upn);
        }
    }

    private Task<ChangePlan> PlanAsync(IReadOnlyList<string> targets, params BatchOperation[] operations) =>
        new ChangePlanner(new TemplateEngine(), new PasswordGenerator(), TimeProvider.System)
            .PlanAsync(Admin, new BatchRequest(targets, operations), null, null, Ct);

    private Task<BatchResult> ExecuteAsync(ChangePlan plan) =>
        new BatchExecutor(new InMemoryAuditLog(), TimeProvider.System).ExecuteAsync(Admin, plan, Options, null, Ct);

    private async Task<BatchResult> RunAsync(IReadOnlyList<string> targets, params BatchOperation[] operations)
    {
        var plan = await PlanAsync(targets, operations);
        Assert.DoesNotContain(plan.Objects, o => o.HasErrors);
        return await ExecuteAsync(plan);
    }

    private async Task UnprotectAsync(params string[] dns)
    {
        var existing = new List<string>();
        foreach (var dn in dns)
        {
            if (await Admin.GetAsync(dn, [Attr.ObjectClass], Ct) is not null)
            {
                existing.Add(dn);
            }
        }

        if (existing.Count > 0)
        {
            await RunAsync(existing, new SetPermissionOptionOperation(PermissionOption.ProtectFromDeletion, false));
        }
    }

    private async Task<IReadOnlyList<AceSpec>> ExplicitAcesAsync(string dn)
    {
        var read = await Admin.GetAsync(dn, [Attr.NtSecurityDescriptor], Ct);
        Assert.True(DaclEditor.TryReadExplicit(read!.GetBytes(Attr.NtSecurityDescriptor)!, out var aces));
        return aces;
    }

    private async Task<string?> OwnerAsync(string dn)
    {
        var read = await Admin.GetAsync(dn, [Attr.NtSecurityDescriptor], Ct);
        Assert.True(SecurityDescriptorSummary.TryParse(read!.GetBytes(Attr.NtSecurityDescriptor)!, out var summary));
        return summary!.Owner;
    }

    private static IReadOnlyList<string> Summaries(IReadOnlyList<AceSpec> aces) =>
        [.. aces.Select(a => a.ToAce().ToSummaryValue()).Order(StringComparer.Ordinal)];
}
