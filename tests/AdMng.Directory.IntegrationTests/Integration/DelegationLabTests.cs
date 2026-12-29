using AdMng.Core.ActiveDirectory;
using AdMng.Core.Audit;
using AdMng.Core.Batch;
using AdMng.Core.Delegation;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Security;
using AdMng.Directory.IntegrationTests.Infrastructure;

namespace AdMng.Directory.IntegrationTests.Integration;

/// <summary>
/// The delegation review and the Delegate Control plans (docs/dev/p6-delegation.md) against the Samba lab, below an OU of
/// the test in this run's OU: the DC enforces a delegation the program writes, the review lists it, removing it takes the
/// right away and the undo gives it back.
/// </summary>
public sealed class DelegationLabTests(LabFixture lab)
{
    private static readonly BatchOptions Options = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private IDirectorySession Admin => lab.Admin;

    [Fact]
    public async Task SchemaIds_AreThoseOfTheLabSchema()
    {
        LabSettings.RequireLab();
        foreach (var (name, expected) in new[]
        {
            ("user", SchemaIds.User), ("group", SchemaIds.Group), ("computer", SchemaIds.Computer), ("member", SchemaIds.Member),
            ("pwdLastSet", SchemaIds.PwdLastSet), ("gPLink", SchemaIds.GpLink), ("gPOptions", SchemaIds.GpOptions),
        })
        {
            var search = new DirectorySearch
            {
                BaseDn = Admin.Info.SchemaNamingContext,
                Scope = SearchScope.OneLevel,
                Filter = LdapFilter.Equal("lDAPDisplayName", name),
                Attributes = ["schemaIDGUID"],
            };
            var found = new List<byte[]>();
            await foreach (var definition in Admin.SearchAsync(search, Ct))
            {
                found.Add(definition.GetBytes("schemaIDGUID")!);
            }

            Assert.Equal(expected, AdConvert.GuidFromBytes(Assert.Single(found)));
        }

        var right = await Admin.GetAsync(
            DistinguishedName.Parse(Admin.Info.ConfigurationNamingContext).Child("CN", "Extended-Rights").Child("CN", "User-Force-Change-Password").ToString(),
            ["rightsGuid"],
            Ct);
        Assert.Equal(ExtendedRightIds.ResetPassword, Guid.Parse(right!.GetString("rightsGuid")!));
    }

    [Fact]
    public async Task ResetPasswords_Delegated_Reviewed_Removed_AndUndone()
    {
        LabSettings.RequireLab();
        var ou = await lab.CreateOuAsync(TestNames.Unique("Delegacja haseł"));
        var target = await lab.CreateUserAsync(ou, "Żaneta Resetowana");
        var actorOu = await lab.CreateOuAsync("Pomoc", ou);
        var (actor, actorUpn, actorPassword) = await CreateAccountAsync(actorOu, "Łukasz Pomocny");
        var group = DistinguishedName.Parse(actorOu).Child("CN", TestNames.Unique("GG_Hasła")).ToString();
        await Admin.AddAsync(group, new Dictionary<string, IReadOnlyList<object>>
        {
            [Attr.ObjectClass] = ["top", ObjectClasses.Group],
            [Attr.SamAccountName] = [TestNames.SamAccountName()],
            [Attr.Member] = [actor],
        }, Ct);
        var groupSid = (await Admin.GetAsync(group, [Attr.ObjectSid], Ct))!.ObjectSid!;
        var newPassword = TestNames.Password();

        await using var asActor = await LabFixture.ConnectAsync(LabSettings.Tls(actorUpn), actorPassword, cancellationToken: Ct);
        await AssertRefusedAsync(asActor, target, newPassword);

        var planner = new DelegationPlanner(Admin, TimeProvider.System);
        var grant = await planner.PlanGrantAsync(ou, [group], [DelegationTask.ResetPasswords], Ct);
        Assert.False(grant.NeedsTypedConfirmation);
        Assert.Empty(Assert.Single(grant.Plan.Objects).Issues);
        var granted = await ExecuteAsync(grant.Plan);
        Assert.Equal(1, granted.SucceededCount);
        await asActor.ResetPasswordAsync(target, newPassword, Ct);

        // What the DC returns is what was written: nothing is missing now.
        Assert.True(Assert.Single((await planner.PlanGrantAsync(ou, [group], [DelegationTask.ResetPasswords], Ct)).Plan.Objects).IsNoOp);

        var rows = await ReviewAsync(ou);
        var delegated = rows.Where(e => e.TrusteeSid == groupSid).ToList();
        Assert.Equal(2, delegated.Count);
        Assert.All(delegated, e =>
        {
            Assert.Equal(DelegationEntryClass.Delegation, e.Class);
            Assert.True(e.Removable);
            Assert.True(DistinguishedName.AreEqual(e.ObjectDn, ou));
        });

        // The inherited copies below are not listed again.
        Assert.DoesNotContain(rows, e => e.TrusteeSid == groupSid && !DistinguishedName.AreEqual(e.ObjectDn, ou));

        var removal = await planner.PlanRemoveAsync(delegated, null, Ct);
        var removed = await ExecuteAsync(removal.Plan);
        Assert.Equal(1, removed.SucceededCount);
        Assert.DoesNotContain(await ReviewAsync(ou), e => e.TrusteeSid == groupSid);
        await AssertRefusedAsync(asActor, target, TestNames.Password());

        var undone = await ExecuteAsync(new RollbackPlanner().CreateRollbackPlan(removed));
        Assert.Equal(1, undone.SucceededCount);
        await asActor.ResetPasswordAsync(target, TestNames.Password(), Ct);
    }

    [Fact]
    public async Task EveryTask_IsWritten_AndAChangeAfterThePreviewIsAConflict()
    {
        LabSettings.RequireLab();
        var ou = await lab.CreateOuAsync(TestNames.Unique("Delegacja wszystko"));
        var group = DistinguishedName.Parse(ou).Child("CN", TestNames.Unique("GG_Wszystko")).ToString();
        await Admin.AddAsync(group, new Dictionary<string, IReadOnlyList<object>>
        {
            [Attr.ObjectClass] = ["top", ObjectClasses.Group],
            [Attr.SamAccountName] = [TestNames.SamAccountName()],
        }, Ct);
        var planner = new DelegationPlanner(Admin, TimeProvider.System);
        var stale = await planner.PlanGrantAsync(ou, [group], DelegationTaskCatalog.All, Ct);
        var other = await planner.PlanGrantAsync(ou, [group], [DelegationTask.LinkPolicies], Ct);
        Assert.Equal(1, (await ExecuteAsync(other.Plan)).SucceededCount);

        var conflicted = await ExecuteAsync(stale.Plan);
        var failed = Assert.Single(Assert.Single(conflicted.Objects).Changes);
        Assert.False(failed.Succeeded);
        Assert.StartsWith(BatchExecutor.ConflictMessagePrefix, failed.ErrorMessage, StringComparison.Ordinal);

        var fresh = await planner.PlanGrantAsync(ou, [group], DelegationTaskCatalog.All, Ct);
        Assert.Equal(1, (await ExecuteAsync(fresh.Plan)).SucceededCount);
        Assert.True(Assert.Single((await planner.PlanGrantAsync(ou, [group], DelegationTaskCatalog.All, Ct)).Plan.Objects).IsNoOp);

        // The DC returns the written DACL as the conflict check expects: removing it all right away is no conflict.
        var groupSid = (await Admin.GetAsync(group, [Attr.ObjectSid], Ct))!.ObjectSid!;
        var rows = (await ReviewAsync(ou)).Where(e => e.TrusteeSid == groupSid).ToList();
        Assert.Equal(Assert.Single(Assert.Single(fresh.Plan.Objects).Changes).Acl!.Added.Count + 2, rows.Count);
        Assert.Equal(1, (await ExecuteAsync((await planner.PlanRemoveAsync(rows, null, Ct)).Plan)).SucceededCount);
        Assert.DoesNotContain(await ReviewAsync(ou), e => e.TrusteeSid == groupSid);
    }

    private static async Task AssertRefusedAsync(IDirectorySession session, string target, string password)
    {
        var refused = await Assert.ThrowsAsync<DirectoryException>(() => session.ResetPasswordAsync(target, password, Ct));
        Assert.Equal(DirectoryErrorKind.AccessDenied, refused.Kind);
    }

    private async Task<List<DelegationEntry>> ReviewAsync(string ou)
    {
        var rows = new List<DelegationEntry>();
        await foreach (var part in new DelegationReviewReader(Admin).ReadAsync(new DelegationReviewRequest { RootDn = ou }, Ct))
        {
            rows.AddRange(part.Entries);
        }

        return rows;
    }

    private Task<BatchResult> ExecuteAsync(ChangePlan plan) =>
        new BatchExecutor(new InMemoryAuditLog(), TimeProvider.System).ExecuteAsync(Admin, plan, Options, null, Ct);

    /// <summary>An enabled user with a password set by the administrator (over LDAPS).</summary>
    private async Task<(string Dn, string Upn, string Password)> CreateAccountAsync(string ou, string cn)
    {
        var password = TestNames.Password();
        var sam = TestNames.SamAccountName();
        var upn = $"{sam}@{LabSettings.DomainDns}";
        var dn = await lab.CreateUserAsync(ou, cn, new Dictionary<string, string>
        {
            [Attr.SamAccountName] = sam,
            [Attr.UserPrincipalName] = upn,
        });
        await using var secure = await LabFixture.ConnectAsync(LabSettings.Tls(LabSettings.AdminUser), LabSettings.AdminPassword, cancellationToken: Ct);
        await secure.ResetPasswordAsync(dn, password, Ct);
        await secure.ModifyAsync(
            dn,
            [AttributeModification.Replace(Attr.UserAccountControl, ((int)UserAccountControl.NormalAccount).ToString(System.Globalization.CultureInfo.InvariantCulture))],
            null,
            Ct);
        return (dn, upn, password);
    }
}
