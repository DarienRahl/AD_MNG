using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Security;
using AdMng.Presentation.CopyUser;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.CopyUser;

/// <summary>
/// The fixture of the "copy user" view model tests: the real services and engines of <see cref="B2Harness"/> over the copy
/// schema, AD's primary group rules and a template <em>Anna Nowak</em> in OU IT with every kind of value the window shows.
/// </summary>
internal sealed class CopyUserTestBed
{
    /// <summary>The DACL of an account as AD creates it, as far as the password matters: SELF and Everyone may change it.</summary>
    private static readonly FakeAce[] DefaultAccountAces =
    [
        new(FakeAce.AccessAllowedObject, 0, 0x100, PasswordChangeRights.SelfSid, ExtendedRights.ChangePassword),
        new(FakeAce.AccessAllowedObject, 0, 0x100, PasswordChangeRights.EveryoneSid, ExtendedRights.ChangePassword),
    ];

    private CopyUserTestBed(B2Harness harness)
    {
        Harness = harness;
        var builder = harness.Builder;
        var company = harness.Company;
        Sample = builder.AddBulkCreateSample(company);
        Session.PrimaryGroupRules = true;
        var domainAdmins = $"{builder.DomainSid}-{WellKnownRids.DomainAdmins}";
        Session.NewObjectSecurityDescriptor = _ => FakeSecurityDescriptor.Build(domainAdmins, domainAdmins,
            [FakeAce.FullControl(domainAdmins), .. DefaultAccountAces]);

        ProjectGroup = builder.AddGroup("GG_Projekt_Żółw", company.GroupsOu);
        ProtectedGroup = builder.AddGroup("GG_Admini_Serwerów", company.GroupsOu, attributes: new Dictionary<string, object?> { [Attr.AdminCount] = 1 });
        PrimaryGroup = builder.AddGroup("GG_Pracownicy_IT", company.GroupsOu);

        Template = builder.AddUser("Anna", "Nowak", company.ItOu, new Dictionary<string, object?>
        {
            [Attr.UserPrincipalName] = "anna.nowak@firma.pl",
            [Attr.UserAccountControl] = (int)UserAccountControl.NormalAccount,
            [Attr.Department] = "Dział IT",
            [Attr.Company] = "Contoso Sp. z o.o.",
            [Attr.City] = "Łódź",
            [Attr.Mail] = "anna.nowak@contoso.test",
            [Attr.EmployeeId] = "E-77",
            [Attr.Manager] = company.JanKowalski,
            [Attr.HomeDirectory] = @"\\fs01\home$\anna.nowak",
            [Attr.HomeDrive] = "H:",
            [Attr.ProfilePath] = @"\\fs01\profiles$\wspolny",
            [Attr.ScriptPath] = "logon.bat",
            [Attr.LogonHours] = OfficeHours,
            [Attr.AccountExpires] = AdConvert.ToFileTime(Expiry),
        });
        builder.AddMembers(company.GroupIt, Template);
        builder.AddMembers(ProjectGroup, Template);
        builder.AddMembers(ProtectedGroup, Template);
        builder.SetSecurityDescriptor(Template, domainAdmins, DefaultAccountAces);
        Session.ClearOperations();
    }

    public static DateTimeOffset Expiry { get; } = new(2027, 6, 30, 22, 0, 0, TimeSpan.Zero);

    /// <summary>Monday to Friday 8–16 UTC (21 bytes).</summary>
    public static byte[] OfficeHours { get; } = LogonHours.FromLocalGrid(
        LogonHoursGrid.Create((day, hour) => day is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && hour is >= 8 and < 16), 0).ToBytes();

    public B2Harness Harness { get; }

    public FakeDirectorySession Session => Harness.Session;

    public BulkCreateSample Sample { get; }

    public string Template { get; }

    public string ProjectGroup { get; }

    public string ProtectedGroup { get; }

    public string PrimaryGroup { get; }

    public static async Task<CopyUserTestBed> CreateAsync(CultureInfo? culture = null) =>
        new(await B2Harness.CreateAsync(culture, copyUserSchema: true));

    /// <summary>A window over <paramref name="dn"/> (default: the template) that checks without the debounce delay.</summary>
    public CopyUserViewModel Create(string? dn = null)
    {
        var window = Harness.Factory.CreateCopyUser(dn ?? Template);
        window.ComputeDelay = TimeSpan.Zero;
        return window;
    }

    /// <summary>A window that has read its template.</summary>
    public async Task<CopyUserViewModel> OpenAsync(string? dn = null)
    {
        var window = Create(dn);
        await window.InitializeAsync();
        await window.PendingComputation;
        return window;
    }

    /// <summary>Types the person's name, each field checked before the next one is typed.</summary>
    public static async Task EnterNameAsync(CopyUserViewModel window, string givenName = "Zofia", string surname = "Żak")
    {
        window.GivenName = givenName;
        await window.PendingComputation;
        window.Surname = surname;
        await window.PendingComputation;
    }

    /// <summary>Makes <see cref="PrimaryGroup"/> the template's primary group (as AD stores it: not in member).</summary>
    public void UsePrimaryGroup()
    {
        var rid = AdConvert.GetRid(Session.GetValues(PrimaryGroup, Attr.ObjectSid)[0]);
        Session.SetValues(Template, Attr.PrimaryGroupId, rid!.Value.ToString(CultureInfo.InvariantCulture));
    }
}
