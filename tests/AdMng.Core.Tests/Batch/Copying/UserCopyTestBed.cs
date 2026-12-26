using AdMng.Core.ActiveDirectory;
using AdMng.Core.Audit;
using AdMng.Core.Batch;
using AdMng.Core.Batch.Copying;
using AdMng.Core.Batch.Creation;
using AdMng.Core.Security;
using AdMng.Testing;

namespace AdMng.Core.Tests.Batch.Copying;

/// <summary>
/// The fixture of the "copy user" tests (docs/dev/p3-copy-user.md 9): the sample company with the bulk-create sample (SAM
/// rules), the copy schema, AD's primary group rules, a template <em>Anna Nowak</em> in OU IT with every kind of value the
/// copy has a rule for, and the two planners on the fake clock.
/// </summary>
internal sealed class UserCopyTestBed
{
    /// <summary>The DACL of an account as AD creates it, as far as the password matters: SELF and Everyone may change it.</summary>
    private static readonly FakeAce[] DefaultAccountAces =
    [
        new(FakeAce.AccessAllowedObject, 0, 0x100, PasswordChangeRights.SelfSid, ExtendedRights.ChangePassword),
        new(FakeAce.AccessAllowedObject, 0, 0x100, PasswordChangeRights.EveryoneSid, ExtendedRights.ChangePassword),
    ];

    public UserCopyTestBed()
    {
        Time = new ManualTimeProvider();
        Builder = new FakeDirectoryBuilder(timeProvider: Time, schema: FakeSchema.CreateForCopyUser());
        Company = Builder.AddSampleCompany();
        Sample = Builder.AddBulkCreateSample(Company);
        Session.PrimaryGroupRules = true;
        DomainAdminsSid = $"{Builder.DomainSid}-{WellKnownRids.DomainAdmins}";
        Session.NewObjectSecurityDescriptor = _ => FakeSecurityDescriptor.Build(DomainAdminsSid, DomainAdminsSid,
            [FakeAce.FullControl(DomainAdminsSid), .. DefaultAccountAces]);

        // Groups of the template: an ordinary one, a protected one (adminCount), a built-in one and the one that is primary.
        ProjectGroup = Builder.AddGroup("GG_Projekt_Żółw", Company.GroupsOu);
        ProtectedGroup = Builder.AddGroup("GG_Admini_Serwerów", Company.GroupsOu, attributes: new Dictionary<string, object?> { [Attr.AdminCount] = 1 });
        BackupOperators = Builder.AddGroup("Backup Operators", Builder.BuiltinDn, GroupScope.BuiltinLocal,
            attributes: new Dictionary<string, object?> { [Attr.ObjectSid] = "S-1-5-32-551" });
        PrimaryGroup = Builder.AddGroup("GG_Pracownicy_IT", Company.GroupsOu);

        Template = Builder.AddUser("Anna", "Nowak", Company.ItOu, new Dictionary<string, object?>
        {
            [Attr.UserPrincipalName] = "anna.nowak@firma.pl",
            [Attr.UserAccountControl] = (int)UserAccountControl.NormalAccount,
            [Attr.Department] = "Dział IT",
            [Attr.Company] = "Contoso Sp. z o.o.",
            [Attr.City] = "Łódź",
            [Attr.State] = "łódzkie",
            [Attr.PostalCode] = "90-001",
            [Attr.Country] = "PL",
            [Attr.CountryName] = "Poland",
            [Attr.CountryCode] = 616,
            [Attr.Title] = "Administratorka",
            [Attr.StreetAddress] = "ul. Piotrkowska 1",
            [Attr.Mail] = "anna.nowak@contoso.test",
            [Attr.EmployeeId] = "E-77",
            ["msRADIUSFramedIPAddress"] = 167772161,
            ["assistant"] = Company.ZbigniewKazmierczak,
            [FakeSchema.CopiedCustomAttribute] = "MPK-100",
            [FakeSchema.UncopiedCustomAttribute] = "12",
            [Attr.Manager] = Company.JanKowalski,
            [Attr.HomeDirectory] = @"\\fs01\home$\anna.nowak",
            [Attr.HomeDrive] = "H:",
            [Attr.ProfilePath] = @"\\fs01\profiles$\%UserName%",
            [Attr.ScriptPath] = "anna.nowak.bat",
            [Attr.UserWorkstations] = "WAW-PC001,WAW-PC002",
            [Attr.LogonHours] = OfficeHours,
            [Attr.AccountExpires] = AdConvert.ToFileTime(Expiry),
        });
        Builder.AddMembers(Company.GroupIt, Template);
        Builder.AddMembers(ProjectGroup, Template);
        Builder.AddMembers(ProtectedGroup, Template);
        Builder.AddMembers(BackupOperators, Template);
        Builder.SetSecurityDescriptor(Template, DomainAdminsSid, DefaultAccountAces);

        Reader = new UserCopyReader(Time);
        Planner = new UserCopyPlanner(new BulkCreatePlanner(new PasswordGenerator(), Time));
        Session.ClearOperations();
    }

    public static DateTimeOffset Expiry { get; } = new(2027, 6, 30, 22, 0, 0, TimeSpan.Zero);

    /// <summary>Monday to Friday 8–16 UTC (21 bytes).</summary>
    public static byte[] OfficeHours { get; } = LogonHours.FromLocalGrid(
        LogonHoursGrid.Create((day, hour) => day is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && hour is >= 8 and < 16), 0).ToBytes();

    public ManualTimeProvider Time { get; }

    public FakeDirectoryBuilder Builder { get; }

    public SampleCompany Company { get; }

    public BulkCreateSample Sample { get; }

    public FakeDirectorySession Session => Builder.Session;

    public string DomainAdminsSid { get; }

    public string Template { get; }

    public string ProjectGroup { get; }

    public string ProtectedGroup { get; }

    public string BackupOperators { get; }

    public string PrimaryGroup { get; }

    public UserCopyReader Reader { get; }

    public UserCopyPlanner Planner { get; }

    public BulkCreateLookups Lookups { get; } = new();

    public InMemoryAuditLog Audit { get; } = new();

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>The naming part of the standard profile: names from the person, the login <c>imię.nazwisko</c>.</summary>
    public static BulkCreateRules StandardRules { get; } = new()
    {
        Attributes =
        [
            new(Attr.Cn, "{givenName} {sn}"),
            new(Attr.DisplayName, "{givenName} {sn}"),
            new(Attr.SamAccountName, "{givenName|sam|lower}.{sn|sam|lower}"),
            new(Attr.UserPrincipalName, "{sAMAccountName}"),
        ],
    };

    public static UserCopyPerson Person(string givenName, string surname) => new() { GivenName = givenName, Surname = surname };

    /// <summary>Makes <see cref="PrimaryGroup"/> the template's primary group (as AD stores it: not in member).</summary>
    public void UsePrimaryGroup(bool keepDomainUsers)
    {
        var rid = AdConvert.GetRid(Session.GetValues(PrimaryGroup, Attr.ObjectSid)[0]);
        Session.SetValues(Template, Attr.PrimaryGroupId, rid!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (keepDomainUsers)
        {
            Builder.AddMembers(Builder.DomainUsersDn, Template);
        }
    }

    public Task<UserCopyTemplate> ReadAsync(string? dn = null) => Reader.ReadAsync(Session, dn ?? Template, Ct);

    /// <summary>A request as the dialog starts it, into the OU <em>Nowi pracownicy</em>, with the forest's UPN suffixes.</summary>
    public UserCopyRequest Request(UserCopyTemplate template, params UserCopyPerson[] people) =>
        UserCopyRequest.From(template, Sample.NewEmployeesOu, people.Length == 0 ? [Person("Zofia", "Żak")] : people) with
        {
            Rules = StandardRules,
            UpnSuffixes = FakeDirectoryBuilder.BulkCreateUpnSuffixes,
        };

    public Task<UserCopyComputation> ComputeAsync(UserCopyRequest request) => Planner.ComputeAsync(Session, request, Lookups, null, Ct);

    public Task<BatchResult> ExecuteAsync(ChangePlan plan) =>
        new BatchExecutor(Audit, Time).ExecuteAsync(Session, plan, new BatchOptions { InitialRetryDelay = TimeSpan.FromMilliseconds(1) }, null, Ct);

    public IReadOnlyList<string> Values(string dn, string attribute) => Session.GetValues(dn, attribute);

    public byte[]? SecurityDescriptor(string dn) => Session.Snapshot(dn)!.GetBytes(Attr.NtSecurityDescriptor);
}
