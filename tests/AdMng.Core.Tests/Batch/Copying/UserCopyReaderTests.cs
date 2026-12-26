using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Batch.Copying;
using AdMng.Core.Model;
using AdMng.Core.Schema;
using AdMng.Core.Security;
using AdMng.Testing;

namespace AdMng.Core.Tests.Batch.Copying;

/// <summary>Reading a template (docs/dev/p3-copy-user.md 4): the copied values, the options, the groups, what is refused.</summary>
public sealed class UserCopyReaderTests
{
    private readonly UserCopyTestBed _bed = new();

    private static string[] Names(IEnumerable<UserCopyAttribute> attributes) => [.. attributes.Select(a => a.Attribute)];

    [Fact]
    public async Task ReadsTheMarkedValues_AndNothingElse()
    {
        var template = await _bed.ReadAsync();

        Assert.True(template.CanCopy);
        Assert.Equal((ObjectKind.User, "Anna Nowak", "anna.nowak", "anna.nowak@firma.pl"),
            (template.Kind, template.Name, template.SamAccountName, template.UserPrincipalName));
        Assert.Equal(
            ["assistant", "c", "co", "company", "contosoCostCenter", "countryCode", "department", "homeDirectory", "homeDrive", "l",
                "logonHours", "manager", "postalCode", "profilePath", "scriptPath", "st", "userWorkstations"],
            Names(template.Attributes));
        Assert.Equal([_bed.Company.JanKowalski], template.Attributes.Single(a => a.Attribute == Attr.Manager).Values);
        Assert.Equal([Convert.ToHexStringLower(UserCopyTestBed.OfficeHours)], template.Attributes.Single(a => a.Attribute == Attr.LogonHours).Values);
        var skipped = Assert.Single(template.Skipped);
        Assert.Equal(("msRADIUSFramedIPAddress", UserCopySkipReason.OnePerson), (skipped.Attribute, skipped.Reason));
        Assert.Equal(UserCopyTestBed.Expiry, template.ExpiresAt);
        Assert.Null(template.ExpiredAt);
        Assert.Equal(new UserCopyFlags(), template.Flags);
        Assert.True(template.PermissionsReadable);
        Assert.Empty(template.Issues);
    }

    [Fact]
    public async Task Groups_PrivilegedOnesStartUnchecked_AndTheirRulesAreByCatalogueOrAdminCount()
    {
        var template = await _bed.ReadAsync();

        Assert.Equal(["Backup Operators", "GG_Admini_Serwerów", "GG_IT", "GG_Projekt_Żółw"], template.Groups.Select(g => g.Name));
        Assert.Equal([true, true, false, false], template.Groups.Select(g => g.IsPrivileged));
        Assert.Equal([_bed.Company.GroupIt, _bed.ProjectGroup], template.DefaultGroupDns);
        Assert.True(template.PrimaryGroup!.IsDomainUsers);
        Assert.True(template.PrimaryGroup.IsPrimary);
        Assert.Equal(_bed.Builder.DomainUsersDn, template.DomainUsersDn);
        Assert.False(template.IsDomainUsersMember);
    }

    [Fact]
    public async Task ThePrimaryGroup_OtherThanDomainUsers_IsReadAndChecked()
    {
        _bed.UsePrimaryGroup(keepDomainUsers: true);

        var template = await _bed.ReadAsync();

        Assert.Equal("GG_Pracownicy_IT", template.PrimaryGroup!.Name);
        Assert.False(template.PrimaryGroup.IsDomainUsers);
        Assert.True(template.IsDomainUsersMember);
        Assert.DoesNotContain(template.Groups, g => g.IsDomainUsers || g.Name == "GG_Pracownicy_IT");
        Assert.Equal(_bed.PrimaryGroup, template.DefaultGroupDns[^1]);
    }

    [Fact]
    public async Task MemberOf_IsReadInRanges()
    {
        for (var i = 1; i <= 4; i++)
        {
            _bed.Builder.AddMembers(_bed.Builder.AddGroup($"GG_Dodatkowa_{i}", _bed.Company.GroupsOu), _bed.Template);
        }

        // As beyond 1500 values in AD: a base read returns only a range, the ranged retrieval everything.
        _bed.Session.MaxValueRange = 5;

        var template = await _bed.ReadAsync();

        Assert.Equal(8, template.Groups.Count);
    }

    [Fact]
    public async Task GroupsOutsideTheDomain_AreCounted_NotListed()
    {
        var foreign = $"CN=Obcy,CN=Users,{_bed.Session.Info.ConfigurationNamingContext}";
        _bed.Session.Seed($"CN=Users,{_bed.Session.Info.ConfigurationNamingContext}", new Dictionary<string, object?> { [Attr.ObjectClass] = new[] { "top", "container" } });
        _bed.Session.Seed(foreign, new Dictionary<string, object?> { [Attr.ObjectClass] = new[] { "top", "group" }, [Attr.Member] = _bed.Template });

        var template = await _bed.ReadAsync();

        var issue = Assert.Single(template.Issues);
        Assert.Equal((UserCopyIssueCodes.GroupNotRead, IssueSeverity.Warning, "1"), (issue.Code, issue.Severity, issue.Arguments[0]));
        Assert.Equal(4, template.Groups.Count);
    }

    [Fact]
    public async Task AValueThatPointsAtTheTemplate_IsDropped()
    {
        _bed.Session.SetValues(_bed.Template, "assistant", _bed.Template);
        _bed.Session.SetValues(_bed.Template, Attr.Manager, _bed.Template);

        var template = await _bed.ReadAsync();

        Assert.DoesNotContain("assistant", Names(template.Attributes));
        Assert.DoesNotContain(Attr.Manager, Names(template.Attributes));
    }

    [Fact]
    public async Task CannotChangePassword_IsReadFromTheDenyEntries()
    {
        _bed.Builder.SetSecurityDescriptor(_bed.Template, _bed.DomainAdminsSid,
            new FakeAce(FakeAce.AccessDeniedObject, 0, 0x100, PasswordChangeRights.EveryoneSid, ExtendedRights.ChangePassword));

        var template = await _bed.ReadAsync();

        Assert.True(template.Flags.CannotChangePassword);
        Assert.True(template.PermissionsReadable);
    }

    [Fact]
    public async Task UnreadablePermissions_LeaveTheOptionOff_WithANote()
    {
        _bed.Session.SetValues(_bed.Template, Attr.NtSecurityDescriptor);

        var template = await _bed.ReadAsync();

        Assert.False(template.Flags.CannotChangePassword);
        Assert.False(template.PermissionsReadable);
        Assert.Equal(UserCopyIssueCodes.PermissionsNotReadable, Assert.Single(template.Issues).Code);
        Assert.True(template.CanCopy);
    }

    [Fact]
    public async Task WeakOptions_AreListed_NotCopied()
    {
        var uac = UserAccountControl.NormalAccount | UserAccountControl.DontRequirePreauth | UserAccountControl.TrustedForDelegation
            | UserAccountControl.DontExpirePassword | UserAccountControl.NotDelegated | UserAccountControl.SmartcardRequired
            | UserAccountControl.AccountDisable;
        _bed.Session.SetValues(_bed.Template, Attr.UserAccountControl, (int)uac);

        var template = await _bed.ReadAsync();

        Assert.Equal(new UserCopyFlags(Disabled: true, PasswordNeverExpires: true, SmartCardRequired: true, NotDelegated: true), template.Flags);
        Assert.Equal(UserAccountControl.DontRequirePreauth | UserAccountControl.TrustedForDelegation, template.RefusedFlags);
        Assert.Equal(["TRUSTED_FOR_DELEGATION", "DONT_REQ_PREAUTH"],
            template.Issues.Where(i => i.Code == UserCopyIssueCodes.FlagNotCopied).Select(i => i.Arguments[0]));
    }

    [Fact]
    public async Task APastExpiry_IsNotCopied_AndAdminCountWarns()
    {
        var past = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        _bed.Session.SetValues(_bed.Template, Attr.AccountExpires, AdConvert.ToFileTime(past).ToString(System.Globalization.CultureInfo.InvariantCulture));
        _bed.Session.SetValues(_bed.Template, Attr.AdminCount, 1);

        var template = await _bed.ReadAsync();

        Assert.Null(template.ExpiresAt);
        Assert.Equal(past, template.ExpiredAt);
        Assert.Equal([UserCopyIssueCodes.TemplateExpired, UserCopyIssueCodes.TemplateAdminCount], template.Issues.Select(i => i.Code));
    }

    [Theory]
    [InlineData("computer")]
    [InlineData("contact")]
    [InlineData("gmsa")]
    [InlineData("trust")]
    public async Task ComputersContactsAndServiceAccounts_AreRefused(string what)
    {
        var dn = what switch
        {
            "computer" => _bed.Company.Computer1,
            "contact" => _bed.Builder.AddContact("Ewa", "Zewnętrzna", _bed.Company.ItOu),
            "gmsa" => _bed.Builder.AddComputer("svc-raporty", _bed.Company.ItOu, new Dictionary<string, object?>
            {
                [Attr.ObjectClass] = new[] { "top", "person", "organizationalPerson", "user", "computer", "msDS-GroupManagedServiceAccount" },
            }),
            _ => _bed.Builder.AddUser("Obca", "Domena", _bed.Company.ItOu, new Dictionary<string, object?>
            {
                [Attr.SamAccountType] = SamAccountType.TrustAccount,
                [Attr.UserAccountControl] = (int)UserAccountControl.InterdomainTrustAccount,
            }),
        };

        var template = await _bed.ReadAsync(dn);

        Assert.False(template.CanCopy);
        Assert.Equal(UserCopyIssueCodes.TemplateKindNotSupported, Assert.Single(template.Issues).Code);
        Assert.Empty(template.Attributes);
    }

    [Fact]
    public async Task AMissingTemplate_AndAnUnloadedSchema_AreErrors()
    {
        var missing = await _bed.ReadAsync($"CN=Nikt,{_bed.Company.ItOu}");
        var empty = new FakeDirectorySession(schema: SchemaCatalog.Empty);
        var noSchema = await _bed.Reader.ReadAsync(empty, _bed.Template, UserCopyTestBed.Ct);

        Assert.Equal(UserCopyIssueCodes.TemplateNotFound, Assert.Single(missing.Issues).Code);
        Assert.Equal(UserCopyIssueCodes.SchemaNotLoaded, Assert.Single(noSchema.Issues).Code);
        Assert.Empty(empty.Operations);
        Assert.False(missing.CanCopy);
    }

    [Fact]
    public async Task SecretAndConfidentialAttributes_AreNeverRequested()
    {
        var schema = FakeSchema.CreateForCopyUser();
        var confidential = new AttributeDefinition
        {
            LdapName = "contosoPin",
            Syntax = AttributeSyntax.UnicodeString,
            IsSingleValued = true,
            IsCopiedOnDuplicate = true,
            IsConfidential = true,
        };
        var secret = schema.FindAttribute(Attr.UnicodePwd)! with { IsCopiedOnDuplicate = true };
        var catalog = new SchemaCatalog(
            [.. schema.Attributes.Where(a => a.LdapName != Attr.UnicodePwd), confidential, secret], schema.Classes);
        var builder = new FakeDirectoryBuilder(schema: catalog);
        var company = builder.AddSampleCompany();
        builder.Session.ClearOperations();

        var template = await _bed.Reader.ReadAsync(builder.Session, company.JanKowalski, UserCopyTestBed.Ct);

        Assert.True(template.CanCopy);
        var requested = builder.Session.Operations.SelectMany(o => o.Attributes ?? []).ToList();
        Assert.Contains(Attr.Department, requested);
        Assert.DoesNotContain("contosoPin", requested, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain(requested, a => SecretAttributes.IsSecret(a, catalog));
    }

    [Fact]
    public async Task ToString_HoldsNoDirectoryValue()
    {
        var template = await _bed.ReadAsync();
        var texts = new[]
        {
            template.ToString(), template.Groups[0].ToString(), template.Attributes[0].ToString(), template.Skipped[0].ToString(),
            template.PrimaryGroup!.ToString(), template.Flags.ToString(),
        };

        foreach (var text in texts)
        {
            Assert.DoesNotContain("Anna", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("contoso.test", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("DC=", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Admini", text, StringComparison.Ordinal);
            Assert.DoesNotContain("MPK", text, StringComparison.Ordinal);
        }
    }
}
