using System.Globalization;
using System.Security;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Audit;
using AdMng.Core.Batch;
using AdMng.Core.Batch.Creation;
using AdMng.Core.Batch.Pending;
using AdMng.Core.Csv;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.Security;
using AdMng.Core.Templates;
using AdMng.Testing;

namespace AdMng.Core.Tests.Batch.Pending;

/// <summary>
/// New objects and password resets of the pending plan (R2b, docs/dev/r2b-powershell-create.md 4): what the composer plans,
/// refuses, runs and rolls back, and that no password is printed anywhere.
/// </summary>
public sealed class PendingCreationTests
{
    private const string Typed = "Zażółć-Gęślą-7!";

    private static readonly BatchOptions Fast = new() { InitialRetryDelay = TimeSpan.FromMilliseconds(1) };

    private readonly ManualTimeProvider _time = new();
    private readonly FakeDirectoryBuilder _builder;
    private readonly SampleCompany _company;
    private readonly PendingPlanComposer _composer;

    public PendingCreationTests()
    {
        _builder = new FakeDirectoryBuilder(timeProvider: _time);
        _company = _builder.AddSampleCompany();
        _composer = new PendingPlanComposer(new TemplateEngine(), new PasswordGenerator(), _time);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private FakeDirectorySession Session => _builder.Session;

    private Task<ChangePlan> ComposeAsync(params PendingChange[] changes) => _composer.ComposeAsync(Session, changes, null, null, Ct);

    private async Task<BatchResult> ExecuteAsync(ChangePlan plan) =>
        await new BatchExecutor(new InMemoryAuditLog(), _time).ExecuteAsync(Session, plan, Fast, null, Ct);

    private static SecureString Secure(string text)
    {
        var secure = new SecureString();
        foreach (var c in text)
        {
            secure.AppendChar(c);
        }

        return secure;
    }

    private static PendingPassword TypedPassword(string text = Typed)
    {
        using var secure = Secure(text);
        return PendingPassword.Typed(secure);
    }

    private static PendingChange New(ObjectKind kind, string name, string containerDn, NewAccountSettings? account, params (string Attribute, string Value)[] values)
    {
        var rdn = kind == ObjectKind.OrganizationalUnit ? "OU" : "CN";
        var dn = DistinguishedName.Parse(containerDn).Child(rdn, name).ToString();
        var attributes = values.Select(v => new NewObjectValue(v.Attribute, [v.Value])).ToArray();
        return new PendingChange(new PendingTarget(Guid.NewGuid(), dn, name, kind), [new NewObjectOperation(kind, attributes, account)]);
    }

    private PendingChange User(string name, PendingPassword? password = null, bool enabled = false, params (string Attribute, string Value)[] more) =>
        New(ObjectKind.User, name, _company.ItOu, new NewAccountSettings(password, enabled, password is not null),
            [(Attr.SamAccountName, name), .. more]);

    private PendingChange Change(string dn, params BatchOperation[] operations)
    {
        var obj = Session.Snapshot(dn)!;
        return new PendingChange(new PendingTarget(obj.ObjectGuid!.Value, obj.DistinguishedName, obj.Name, obj.Kind), operations);
    }

    private static string[] Codes(ObjectPlan plan) =>
        [.. plan.Issues.Concat(plan.Changes.SelectMany(c => c.Issues)).Where(i => i.Severity == IssueSeverity.Error).Select(i => i.Code)];

    private static string? Created(ObjectPlan plan, string attribute) =>
        plan.Changes[0].Attributes.SingleOrDefault(a => a.Attribute == attribute)?.NewValues.Single();

    // ------------------------------------------------------------------ the password and the set

    [Fact]
    public void A_typed_password_is_a_copy_and_is_gone_after_Dispose()
    {
        var source = Secure(Typed);
        var password = PendingPassword.Typed(source);
        source.Dispose();

        Assert.False(password.IsGenerated);
        Assert.Equal(0, password.Length);
        Assert.Equal(Typed, password.Reveal());
        Assert.Equal("typed password", password.ToString());

        password.Dispose();
        password.Dispose();

        Assert.Null(password.Reveal());
    }

    [Fact]
    public void A_generated_password_holds_nothing_and_has_a_length_of_the_generator()
    {
        var password = PendingPassword.Generated(24);

        Assert.True(password.IsGenerated);
        Assert.Null(password.Reveal());
        Assert.Equal("generated password", password.ToString());
        Assert.Equal(PasswordGenerator.DefaultLength, PendingPassword.Generated().Length);
        Assert.Throws<ArgumentOutOfRangeException>(() => PendingPassword.Generated(PasswordGenerator.MinimumLength - 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => PendingPassword.Generated(PasswordGenerator.MaximumLength + 1));
        Assert.Throws<ArgumentException>(() => PendingPassword.Typed(new SecureString()));
    }

    [Fact]
    public void The_set_disposes_the_passwords_that_leave_it()
    {
        var set = new PendingChangeSet();
        var jan = Change(_company.JanKowalski);
        var first = TypedPassword();
        var second = TypedPassword();
        var third = TypedPassword();
        var reset = new PendingPasswordResetOperation(first);
        set.TryUpdate([new PendingUpdate(jan.Target, [], [reset])]);
        var replaced = new PendingPasswordResetOperation(second);
        var enable = new SetAccountEnabledOperation(true);

        // A later reset replaces the earlier one.
        set.TryUpdate([new PendingUpdate(jan.Target, [reset], PendingOperations.Append([reset], [enable, replaced]))]);

        Assert.Null(first.Reveal());
        Assert.Equal(Typed, second.Reveal());

        // The executed operations leave the set.
        set.RemoveApplied([new PendingChange(jan.Target, [replaced])]);

        Assert.Null(second.Reveal());
        Assert.Equal(1, set.Count);

        var newUser = User("jnowak", third);
        set.TryUpdate([new PendingUpdate(newUser.Target, [], newUser.Operations)]);
        set.Clear();

        Assert.Null(third.Reveal());
    }

    [Fact]
    public async Task DiscardSecrets_keeps_the_entries_and_the_plan_says_that_the_password_is_gone()
    {
        var set = new PendingChangeSet();
        var created = User("jnowak", TypedPassword());
        var reset = Change(_company.JanKowalski, new PendingPasswordResetOperation(TypedPassword()));
        var generated = Change(_company.LukaszWisniewski, new PendingPasswordResetOperation(PendingPassword.Generated()));
        set.TryUpdate([.. new[] { created, reset, generated }.Select(c => new PendingUpdate(c.Target, [], c.Operations))]);
        var raised = 0;
        set.Changed += (_, _) => raised++;

        set.DiscardSecrets();
        set.DiscardSecrets();
        var plan = await ComposeAsync([.. set.Snapshot()]);

        Assert.Equal(1, raised);
        Assert.Equal(3, set.Count);
        Assert.Equal([IssueCodes.PendingPasswordDiscarded], Codes(plan.Objects[0]));
        Assert.Equal([IssueCodes.PendingPasswordDiscarded], Codes(plan.Objects[1]));
        Assert.Empty(Codes(plan.Objects[2]));
        Assert.Equal(1, plan.ExecutableCount);
    }

    [Fact]
    public async Task A_new_object_is_alone_in_its_entry()
    {
        var created = User("jnowak");
        var set = new PendingChangeSet();

        Assert.False(PendingOperations.CanCombine(created.Operations, [new SetValuesOperation("title", ["a"])]));
        Assert.False(PendingOperations.CanCombine([new SetValuesOperation("title", ["a"])], created.Operations));
        Assert.True(PendingOperations.CanCombine([], created.Operations));
        Assert.Throws<ArgumentException>(() => set.TryUpdate(
            [new PendingUpdate(created.Target, [], [.. created.Operations, new UnlockAccountOperation()])]));
        await Assert.ThrowsAsync<ArgumentException>(() => ComposeAsync(created with
        {
            Operations = [.. created.Operations, new UnlockAccountOperation()],
        }));
    }

    [Fact]
    public void A_new_object_with_a_secret_value_and_a_plain_text_reset_are_refused()
    {
        var secret = New(ObjectKind.User, "jnowak", _company.ItOu, null, ("unicodePwd", "x"));

        Assert.False(PendingOperations.IsAllowed(secret.Operations[0]));
        Assert.False(PendingOperations.IsAllowed(new ResetPasswordOperation(PasswordMode.Fixed, Typed)));
        Assert.True(PendingOperations.IsAllowed(new PendingPasswordResetOperation(PendingPassword.Generated())));
    }

    // ------------------------------------------------------------------ conflicts and duplicates

    [Fact]
    public void Two_objects_that_get_the_same_name_or_logon_name_are_duplicates()
    {
        var first = New(ObjectKind.User, "Jan Nowak", _company.ItOu, null, (Attr.SamAccountName, "jnowak"), (Attr.UserPrincipalName, "j@contoso.test"));
        var sameName = New(ObjectKind.Group, "JAN NOWAK", _company.ItOu, null, (Attr.SamAccountName, "other"));
        var sameSam = New(ObjectKind.User, "Inny", _company.SalesOu, null, (Attr.SamAccountName, "JNowak"));
        var sameUpn = New(ObjectKind.User, "Trzeci", _company.SalesOu, null, (Attr.UserPrincipalName, "J@contoso.test"));
        var sameNameElsewhere = New(ObjectKind.User, "Jan Nowak", _company.SalesOu, null, (Attr.SamAccountName, "jn2"));

        var conflicts = PendingConflicts.Find([first, sameName, sameSam, sameUpn, sameNameElsewhere]);

        Assert.Equal(
            [(sameName.Target.ObjectGuid, "name"), (sameSam.Target.ObjectGuid, "sAMAccountName"), (sameUpn.Target.ObjectGuid, "userPrincipalName")],
            conflicts.Select(c => (c.Dependent, c.DuplicateAttribute!)));
        Assert.All(conflicts, c => Assert.Equal(first.Target.ObjectGuid, c.Blocker));
    }

    [Fact]
    public void A_rename_move_or_logon_name_of_an_existing_object_that_takes_the_name_of_a_new_one_is_a_duplicate()
    {
        var created = New(ObjectKind.User, "jnowak", _company.ItOu, null, (Attr.SamAccountName, "jnowak"));
        var renamed = Change(_company.JanKowalski, new RenameOperation("jnowak"));
        var moved = Change(_company.PawelLewandowski, new RenameOperation("jnowak"), new MoveOperation(_company.ItOu));
        var logon = Change(_company.ZanetaSzymanska, new SetValuesOperation("sAMAccountName", ["JNOWAK"]));

        Assert.Equal((renamed.Target.ObjectGuid, "name"), Single(PendingConflicts.Find([created, renamed])));
        Assert.Equal((created.Target.ObjectGuid, "name"), Single(PendingConflicts.Find([renamed, created])));
        Assert.Equal((moved.Target.ObjectGuid, "name"), Single(PendingConflicts.Find([created, moved])));
        Assert.Equal((logon.Target.ObjectGuid, "sAMAccountName"), Single(PendingConflicts.Find([created, logon])));
        // Two existing objects are the planner's own check.
        Assert.Empty(PendingConflicts.Find([renamed, Change(_company.LukaszWisniewski, new RenameOperation("jnowak"))]));

        static (Guid, string) Single(IReadOnlyList<PendingConflict> conflicts)
        {
            var conflict = Assert.Single(conflicts);
            return (conflict.Dependent, conflict.DuplicateAttribute!);
        }
    }

    [Fact]
    public void An_e_mail_address_that_two_objects_of_the_plan_would_get_is_a_duplicate_of_the_later_one()
    {
        const string Address = "wspolny@contoso.test";
        var contact = New(ObjectKind.Contact, "Ktoś", _company.ItOu, null, (Attr.Mail, Address));
        var user = New(ObjectKind.User, "Inny", _company.SalesOu, null, (Attr.SamAccountName, "inny"), (Attr.Mail, Address.ToUpperInvariant()));
        var replaced = Change(_company.JanKowalski, new SetValuesOperation(Attr.Mail, [Address]));
        var primary = Change(_company.PawelLewandowski, new SetValuesOperation(Attr.ProxyAddresses, ["X500:/o=x", "SMTP:" + Address]));
        var alias = Change(_company.ZanetaSzymanska, new AddValuesOperation(Attr.ProxyAddresses, ["smtp:" + Address]));

        foreach (var later in new[] { user, replaced, primary, alias })
        {
            var conflict = Assert.Single(PendingConflicts.Find([contact, later]));
            Assert.Equal((later.Target.ObjectGuid, contact.Target.ObjectGuid, "mail"), (conflict.Dependent, conflict.Blocker, conflict.DuplicateAttribute));
        }

        // Two existing objects are the planner's own check; an address of another kind is no SMTP address.
        Assert.Empty(PendingConflicts.Find([replaced, primary]));
        Assert.Empty(PendingConflicts.Find([contact, Change(_company.LukaszWisniewski, new SetValuesOperation(Attr.ProxyAddresses, ["X500:" + Address]))]));
        // The address of a new object's own mail is its own.
        Assert.Empty(PendingConflicts.Find([contact]));
    }

    [Fact]
    public async Task Two_new_objects_that_look_like_one_person_get_a_warning_that_names_no_row()
    {
        var plan = await ComposeAsync(
            User("jnowak1", more: [(Attr.GivenName, "Jan"), (Attr.Sn, "Nowak")]),
            User("jnowak2", more: [(Attr.GivenName, "Jan"), (Attr.Sn, "Nowak")]));

        Assert.All(plan.Objects, o =>
        {
            Assert.Empty(Codes(o));
            var codes = o.Issues.Select(i => i.Code).ToList();
            Assert.Contains(IssueCodes.PendingPlanSamePerson, codes);
            Assert.DoesNotContain(BulkCreateIssueCodes.DuplicateSourceRow, codes);
        });
    }

    [Fact]
    public async Task A_new_object_under_or_naming_what_the_plan_takes_away_gets_the_conflict()
    {
        var under = User("jnowak");
        var named = New(ObjectKind.Contact, "Ktoś", _company.SalesOu, null, (Attr.Manager, _company.PawelLewandowski));

        var plan = await ComposeAsync(
            Change(_company.ItOu, new DeleteOperation(true)),
            Change(_company.PawelLewandowski, new MoveOperation(_company.AccountingOu)),
            under,
            named);

        Assert.Equal([IssueCodes.PendingPlanConflict], Codes(plan.Objects[2]));
        Assert.Equal([IssueCodes.PendingPlanConflict], Codes(plan.Objects[3]));
    }

    [Fact]
    public async Task Two_new_objects_with_the_same_name_do_not_both_run()
    {
        // Different account settings: two computations, so only the later one is the duplicate.
        var apart = await ComposeAsync(User("jnowak"), User("jnowak", PendingPassword.Generated()));
        // The same settings: one computation, which finds both.
        var together = await ComposeAsync(User("jnowak"), User("jnowak"));

        Assert.Empty(Codes(apart.Objects[0]));
        Assert.Equal([IssueCodes.PendingPlanDuplicate], Codes(apart.Objects[1]));
        Assert.Equal("name", apart.Objects[1].Issues.Single(i => i.Code == IssueCodes.PendingPlanDuplicate).Attribute);
        Assert.All(together.Objects, o => Assert.Contains(IssueCodes.PendingPlanDuplicate, Codes(o)));
        Assert.All(together.Objects, o => Assert.DoesNotContain(BulkCreateIssueCodes.DuplicateRow, Codes(o)));
    }

    // ------------------------------------------------------------------ planning new objects

    [Fact]
    public async Task A_new_user_is_created_gets_the_password_the_enable_step_and_the_manager()
    {
        var change = User("jnowak", PendingPassword.Generated(20), enabled: true,
            (Attr.GivenName, "Jan"), (Attr.Sn, "Nowak"), (Attr.Manager, _company.JanKowalski));

        var plan = await ComposeAsync(change);

        var user = Assert.Single(plan.Objects);
        Assert.Empty(Codes(user));
        Assert.Equal(change.Target.ObjectGuid, user.ObjectGuid);
        Assert.Equal(change.Target.DistinguishedName, user.DistinguishedName);
        Assert.Equal("jnowak", user.DisplayName);
        Assert.Equal(ObjectKind.User, user.Kind);
        Assert.Null(user.SourceRow);
        Assert.True(plan.OneAtATime);
        Assert.Equal(Session.Info.Server, plan.Server);
        Assert.Equal(
            [ChangeAction.Create, ChangeAction.ResetPassword, ChangeAction.Modify, ChangeAction.Modify],
            user.Changes.Select(c => c.Action));
        Assert.Equal("514", Created(user, Attr.UserAccountControl));
        Assert.Equal("Jan", Created(user, Attr.GivenName));
        Assert.Null(Created(user, Attr.Manager));
        Assert.Equal(20, user.Changes[1].Password!.Length);
        Assert.Equal([Attr.UserAccountControl, Attr.PwdLastSet], user.Changes[2].Attributes.Select(a => a.Attribute));
        Assert.Equal([_company.JanKowalski], user.Changes[3].Attributes.Single().NewValues);
        // The warning of the computation (only this domain is searched for UPNs and addresses) stays with the object.
        Assert.Contains(user.Issues, i => i.Code == BulkCreateIssueCodes.CheckedInDomainOnly && i.Severity == IssueSeverity.Warning);
        Assert.Empty(Session.Writes);
    }

    [Fact]
    public async Task A_typed_password_is_in_the_password_step_and_a_user_without_one_is_disabled()
    {
        var plan = await ComposeAsync(User("jnowak", TypedPassword()), User("pbez"));

        Assert.Equal(Typed, plan.Objects[0].Changes.Single(c => c.Action == ChangeAction.ResetPassword).Password);
        // Change at next logon, but not enabled.
        Assert.Equal([Attr.PwdLastSet], plan.Objects[0].Changes.Single(c => c.Action == ChangeAction.Modify).Attributes.Select(a => a.Attribute));
        Assert.Equal([ChangeAction.Create], plan.Objects[1].Changes.Select(c => c.Action));
        Assert.Equal("514", Created(plan.Objects[1], Attr.UserAccountControl));
    }

    [Fact]
    public async Task Each_kind_is_planned_in_the_order_of_the_commands()
    {
        var group = New(ObjectKind.Group, "GG_Nowa", _company.GroupsOu, null, (Attr.SamAccountName, "GG_Nowa"),
            (Attr.GroupType, GroupTypes.Compose(GroupScope.Universal, false).ToString(CultureInfo.InvariantCulture)),
            (Attr.ManagedBy, _company.JanKowalski));
        var ou = New(ObjectKind.OrganizationalUnit, "Projekty", _company.CompanyOu, null, (Attr.Description, "Nowe"), (Attr.ManagedBy, _company.JanKowalski));
        var user = User("jnowak", PendingPassword.Generated());
        var contact = New(ObjectKind.Contact, "Anna Zewnętrzna", _company.SalesOu, null, (Attr.Mail, "anna@contoso.test"));
        var progress = new List<int>();

        var plan = await _composer.ComposeAsync(
            Session,
            [group, Change(_company.JanKowalski, new SetValuesOperation(Attr.Title, ["x"])), ou, user, contact],
            null,
            new Reported(progress.Add),
            Ct);

        Assert.Equal(
            [ObjectKind.Group, ObjectKind.User, ObjectKind.OrganizationalUnit, ObjectKind.User, ObjectKind.Contact],
            plan.Objects.Select(o => o.Kind));
        Assert.All(plan.Objects, o => Assert.Empty(Codes(o)));
        Assert.Equal(1, progress[0]);
        Assert.Equal(5, progress[^1]);
        Assert.Equal(progress.Order(), progress);
        Assert.Equal([ChangeAction.Create, ChangeAction.Modify], plan.Objects[0].Changes.Select(c => c.Action));
        Assert.Equal(Attr.ManagedBy, plan.Objects[0].Changes[1].Attributes.Single().Attribute);
        Assert.Equal(GroupTypes.Compose(GroupScope.Universal, false).ToString(CultureInfo.InvariantCulture), Created(plan.Objects[0], Attr.GroupType));
        Assert.Equal([ChangeAction.Create], plan.Objects[2].Changes.Select(c => c.Action));
        Assert.Equal("organizationalUnit", Created(plan.Objects[2], Attr.ObjectClass));
        Assert.Equal(_company.JanKowalski, Created(plan.Objects[2], Attr.ManagedBy));
        Assert.Equal("contact", Created(plan.Objects[4], Attr.ObjectClass));
        Assert.Empty(Session.Writes);
    }

    [Fact]
    public async Task A_taken_name_a_bad_logon_name_and_a_missing_manager_are_errors()
    {
        var plan = await ComposeAsync(
            User("jan.kowalski"),
            New(ObjectKind.User, "Jan Kowalski", _company.ItOu, new NewAccountSettings(null, false, false), (Attr.SamAccountName, "jk2")),
            User("za-dlugi-login-ponad-20"),
            User("j+nowak"),
            User("jnowak", null, false, (Attr.Manager, "CN=Nikt," + _company.ItOu)),
            New(ObjectKind.OrganizationalUnit, "IT", _company.EmployeesOu, null),
            New(ObjectKind.OrganizationalUnit, "x", "OU=Brak," + _builder.DomainDn, null),
            New(ObjectKind.User, "y", "OU=Brak," + _builder.DomainDn, new NewAccountSettings(null, false, false), (Attr.SamAccountName, "y")));

        Assert.Contains(BulkCreateIssueCodes.DuplicateInDirectory, Codes(plan.Objects[0]));
        Assert.Contains(BulkCreateIssueCodes.DuplicateInDirectory, Codes(plan.Objects[1]));
        Assert.Contains(IssueCodes.TooLong, Codes(plan.Objects[2]));
        Assert.Contains(IssueCodes.InvalidValue, Codes(plan.Objects[3]));
        Assert.Contains(IssueCodes.NotFound, Codes(plan.Objects[4]));
        Assert.Contains(IssueCodes.AlreadyExists, Codes(plan.Objects[5]));
        Assert.Contains(IssueCodes.TargetNotFound, Codes(plan.Objects[6]));
        Assert.Contains(IssueCodes.TargetNotFound, Codes(plan.Objects[7]));
        Assert.Equal(0, plan.ExecutableCount);
        // Nothing is renamed or numbered.
        Assert.Equal("jan.kowalski", Created(plan.Objects[0], Attr.SamAccountName));
    }

    [Fact]
    public async Task Without_the_right_to_create_the_object_is_an_error()
    {
        Session.SetPermissions(_company.ItOu, new EffectivePermissions
        {
            IsKnown = true,
            WritableAttributes = new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            CreatableChildClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase),
        });

        var plan = await ComposeAsync(User("jnowak"), New(ObjectKind.OrganizationalUnit, "x", _company.ItOu, null));

        Assert.All(plan.Objects, o => Assert.Contains(IssueCodes.CannotCreateChild, Codes(o)));
    }

    [Fact]
    public async Task Without_an_encrypted_connection_no_password_is_planned()
    {
        Session.IsChannelEncrypted = false;

        var plan = await ComposeAsync(
            User("jnowak", PendingPassword.Generated()),
            Change(_company.JanKowalski, new PendingPasswordResetOperation(TypedPassword())),
            User("pbez"));

        Assert.Contains(BulkCreateIssueCodes.PasswordsNeedEncryptedChannel, Codes(plan.Objects[0]));
        Assert.Contains(BulkCreateIssueCodes.PasswordsNeedEncryptedChannel, Codes(plan.Objects[1]));
        Assert.Empty(Codes(plan.Objects[2]));
        Assert.DoesNotContain(plan.Objects[0].Changes, c => c.Action == ChangeAction.ResetPassword);
    }

    [Theory]
    [InlineData("Za-krotkie-1", BulkCreateIssueCodes.PasswordTooShortForDomain)]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaa", BulkCreateIssueCodes.PasswordNotComplex)]
    public async Task Each_typed_password_is_checked_against_the_domain_policy(string bad, string code)
    {
        Session.SeedAttributes(_builder.DomainDn, new Dictionary<string, object?> { ["minPwdLength"] = 14, ["pwdProperties"] = 1 });

        var plan = await ComposeAsync(User("jnowak", TypedPassword()), User("pnowak", TypedPassword(bad)));

        Assert.Empty(Codes(plan.Objects[0]));
        Assert.Equal([code], Codes(plan.Objects[1]));
        Assert.DoesNotContain(plan.Objects[1].Changes, c => c.Action == ChangeAction.ResetPassword);
    }

    // ------------------------------------------------------------------ resets

    [Fact]
    public async Task A_reset_of_the_plan_is_the_planners_reset_step_with_its_own_password()
    {
        var shared = TypedPassword();
        var plan = await ComposeAsync(
            Change(_company.ZanetaSzymanska, new PendingPasswordResetOperation(PendingPassword.Generated(24))),
            Change(_company.JanKowalski, new PendingPasswordResetOperation(PendingPassword.Generated())),
            Change(_company.LukaszWisniewski, new PendingPasswordResetOperation(shared, ChangeAtLogon: false, Unlock: false)));

        var passwords = plan.Objects.Select(o => o.Changes.Single(c => c.Action == ChangeAction.ResetPassword).Password!).ToArray();
        Assert.Equal((24, 16, Typed), (passwords[0].Length, passwords[1].Length, passwords[2]));
        Assert.NotEqual(passwords[0], passwords[1]);
        Assert.Contains(plan.Objects[0].Changes.SelectMany(c => c.Attributes), a => a.Attribute == Attr.LockoutTime);
        Assert.Contains(plan.Objects[0].Changes.SelectMany(c => c.Attributes), a => a.Attribute == Attr.PwdLastSet);
        Assert.Equal([ChangeAction.ResetPassword], plan.Objects[2].Changes.Select(c => c.Action));
        Assert.Empty(Session.Writes);
    }

    // ------------------------------------------------------------------ execution, undo, export, privacy

    [Fact]
    public async Task The_plan_creates_the_objects_and_the_undo_deletes_them()
    {
        var user = User("jnowak", TypedPassword(), enabled: true, (Attr.Manager, _company.JanKowalski));
        var group = New(ObjectKind.Group, "GG_Nowa", _company.GroupsOu, null, (Attr.SamAccountName, "GG_Nowa"),
            (Attr.GroupType, GroupTypes.Compose(GroupScope.Global, true).ToString(CultureInfo.InvariantCulture)));
        var ou = New(ObjectKind.OrganizationalUnit, "Projekty", _company.CompanyOu, null);
        var reset = Change(_company.ZanetaSzymanska, new PendingPasswordResetOperation(TypedPassword()));

        var result = await ExecuteAsync(await ComposeAsync(user, group, ou, reset));

        Assert.Equal(4, result.SucceededCount);
        var dn = user.Target.DistinguishedName;
        Assert.Equal(["512"], Session.GetValues(dn, Attr.UserAccountControl));
        Assert.Equal(["0"], Session.GetValues(dn, Attr.PwdLastSet).Select(v => v.ToString()));
        Assert.Equal([_company.JanKowalski], Session.GetValues(dn, Attr.Manager).Select(v => v.ToString()), StringComparer.OrdinalIgnoreCase);
        Assert.Equal(
            [(dn, Typed), (_company.ZanetaSzymanska, Typed)],
            Session.PasswordResets.Select(r => (r.DistinguishedName, r.Password)));
        Assert.NotNull(Session.Snapshot(group.Target.DistinguishedName));
        Assert.NotNull(Session.Snapshot(ou.Target.DistinguishedName));
        Assert.Equal(
            [user.Target.ObjectGuid, group.Target.ObjectGuid, ou.Target.ObjectGuid, reset.Target.ObjectGuid],
            result.Objects.Select(o => o.Plan.ObjectGuid!.Value));

        var rollback = new RollbackPlanner().CreateRollbackPlan(result);
        var undone = await ExecuteAsync(rollback);

        Assert.Equal(0, undone.FailedCount);
        Assert.Null(Session.Snapshot(dn));
        Assert.Null(Session.Snapshot(group.Target.DistinguishedName));
        Assert.Null(Session.Snapshot(ou.Target.DistinguishedName));
        Assert.Contains(rollback.Objects.SelectMany(o => o.Issues), i => i.Code == IssueCodes.NotReversible);
    }

    [Fact]
    public async Task No_password_is_printed_and_the_PowerShell_of_the_plan_asks_for_it()
    {
        var set = new PendingChangeSet();
        var changes = new[]
        {
            User("jnowak", TypedPassword(), enabled: true),
            New(ObjectKind.Contact, "Anna", _company.SalesOu, null),
            Change(_company.JanKowalski, new PendingPasswordResetOperation(TypedPassword())),
        };
        set.TryUpdate([.. changes.Select(c => new PendingUpdate(c.Target, [], c.Operations))]);
        var plan = await ComposeAsync(changes);

        var script = new PowerShellExporter().Export(plan, Session.Info.Server, Session.Schema);
        var texts = changes.SelectMany(c => c.Operations.Select(o => o.ToString()!).Append(c.ToString()))
            .Append(set.ToString()!)
            .Concat(plan.Objects.SelectMany(o => o.Changes.Select(c => c.ToString())))
            .Concat(plan.Objects.Select(o => o.ToString()))
            .Append(plan.ToString())
            .Append(script)
            .ToList();

        Assert.All(texts, text => Assert.DoesNotContain("Zażółć", text, StringComparison.Ordinal));
        Assert.Contains("New-ADUser", script, StringComparison.Ordinal);
        Assert.Contains("-AccountPassword (Read-Host -AsSecureString", script, StringComparison.Ordinal);
        Assert.Contains("Set-ADAccountPassword", script, StringComparison.Ordinal);
        Assert.Contains("New-ADObject -Name 'Anna' -Type 'contact'", script, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_report_holds_the_passwords_of_the_named_objects_only()
    {
        var shared = TypedPassword();
        var named = User("jnowak", PendingPassword.Generated());
        var other = Change(_company.JanKowalski, new PendingPasswordResetOperation(shared));
        var result = await ExecuteAsync(await ComposeAsync(named, other));
        var generated = Session.PasswordResets.Single(r => r.DistinguishedName == named.Target.DistinguishedName).Password;
        using var writer = new StringWriter();

        new BatchReportExporter(new CsvCodec()).WriteWithPasswordsOf(writer, result, new HashSet<Guid> { named.Target.ObjectGuid });

        var text = writer.ToString();
        Assert.Contains("Password", text.Split('\n')[0], StringComparison.Ordinal);
        Assert.Contains(generated.Replace("\"", "\"\"", StringComparison.Ordinal), text, StringComparison.Ordinal);
        Assert.DoesNotContain(Typed, text, StringComparison.Ordinal);
    }

    private sealed class Reported(Action<int> report) : IProgress<int>
    {
        public void Report(int value) => report(value);
    }
}
