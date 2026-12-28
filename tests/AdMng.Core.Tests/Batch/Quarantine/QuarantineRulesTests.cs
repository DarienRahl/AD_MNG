using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch.Quarantine;
using AdMng.Core.Model;
using AdMng.Testing;

namespace AdMng.Core.Tests.Batch.Quarantine;

public class QuarantineRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);

    private static readonly QuarantineRuleOptions Options = new();

    private static readonly QuarantineRuleOptions NoSwitches = new()
    {
        ExcludeServiceAccounts = false,
        ExcludeRecentlyCreated = false,
        ExcludeRecentPasswordChange = false,
    };

    private static AccountStatus Status(
        int? logonDaysAgo = 200,
        int createdDaysAgo = 800,
        int passwordDaysAgo = 500,
        bool passwordNeverExpires = false) => new()
        {
            Now = Now,
            LastLogon = logonDaysAgo is { } l ? Now.AddDays(-l) : null,
            DaysSinceLogon = logonDaysAgo,
            Created = Now.AddDays(-createdDaysAgo),
            DaysSinceCreated = createdDaysAgo,
            PasswordAgeDays = passwordDaysAgo,
            HasPasswordNeverExpiresFlag = passwordNeverExpires,
        };

    private static QuarantineAccount Account(AccountStatus? status = null, ObjectKind kind = ObjectKind.User) => new()
    {
        DistinguishedName = "CN=Łukasz Żółty,OU=Biuro,DC=contoso,DC=test",
        Name = "Łukasz Żółty",
        SamAccountName = "lukasz.zolty",
        UserPrincipalName = "lukasz.zolty@contoso.test",
        Kind = kind,
        ObjectSid = $"{FakeDirectorySession.DefaultDomainSid}-2001",
        Control = UserAccountControl.NormalAccount,
        Status = status ?? Status(),
    };

    [Fact]
    public void AnOrdinaryInactiveAccount_HasNoReasonAndIsSuggested()
    {
        var reasons = QuarantineRules.ReasonsOf(Account(), Options);

        Assert.Equal(QuarantineReasons.None, reasons);
        Assert.True(QuarantineRules.IsSuggested(reasons, Options));
    }

    [Fact]
    public void Privileged_Protected_Unreadable_AndNoted_AreNeverSuggested()
    {
        var cases = new (QuarantineAccount Account, QuarantineReasons Reason)[]
        {
            (Account() with { IsPrivileged = true }, QuarantineReasons.Privileged),
            (Account() with { Protection = QuarantineProtection.Protected }, QuarantineReasons.Protected),
            (Account() with { Protection = QuarantineProtection.Unreadable }, QuarantineReasons.ProtectionUnreadable),
            (Account().WithExactLastLogon(Now.AddDays(-3)), QuarantineReasons.RecentLogon),
            (Account() with { Descriptions = ["x [Sternik AD quarantine 2026-11-01]"] }, QuarantineReasons.AlreadyNoted),
        };

        foreach (var (account, reason) in cases)
        {
            var reasons = QuarantineRules.ReasonsOf(account, NoSwitches);
            Assert.Equal(reason, reasons);
            Assert.False(QuarantineRules.IsSuggested(reasons, Options));
            Assert.False(QuarantineRules.IsSuggested(reasons, NoSwitches));
        }
    }

    [Fact]
    public void SwitchableReasons_CountOnlyWhileTheirSwitchIsOn()
    {
        var service = Account() with { ServicePrincipalNames = ["MSSQLSvc/sql01.contoso.test"] };
        var created = Account(Status(logonDaysAgo: null, createdDaysAgo: 179));
        var password = Account(Status(passwordDaysAgo: 89));

        foreach (var (account, reason) in new[]
        {
            (service, QuarantineReasons.ServiceAccount),
            (created, QuarantineReasons.RecentlyCreated),
            (password, QuarantineReasons.RecentPasswordChange),
        })
        {
            var reasons = QuarantineRules.ReasonsOf(account, Options);
            Assert.Equal(reason, reasons);
            Assert.False(QuarantineRules.IsSuggested(reasons, Options));
            Assert.True(QuarantineRules.IsSuggested(reasons, NoSwitches));
        }

        Assert.Equal(QuarantineReasons.None, QuarantineRules.ReasonsOf(Account(Status(createdDaysAgo: 180)), Options));
        Assert.Equal(QuarantineReasons.None, QuarantineRules.ReasonsOf(Account(Status(passwordDaysAgo: 90)), Options));
    }

    [Fact]
    public void ALogonWithinThePeriod_WhereverItWasRead_IsNeverSuggested()
    {
        // lastLogonTimestamp newer than the period: the second read found that the account is used after all.
        var reasons = QuarantineRules.ReasonsOf(Account(Status(logonDaysAgo: 89)), NoSwitches);

        Assert.Equal(QuarantineReasons.RecentLogon, reasons);
        Assert.False(QuarantineRules.IsSuggested(reasons, NoSwitches));
        Assert.Equal(QuarantineReasons.None, QuarantineRules.ReasonsOf(Account(Status(logonDaysAgo: 90)), NoSwitches));
        Assert.Equal(
            QuarantineReasons.RecentLogon,
            QuarantineRules.ReasonsOf(Account(Status(logonDaysAgo: null)).WithExactLastLogon(Now.AddDays(-89)), NoSwitches));
    }

    [Fact]
    public void ServiceAccount_UserWithSpnOrPasswordNeverExpires_OrAClusterComputer()
    {
        Assert.True(QuarantineRules.IsServiceAccount(Account(Status(passwordNeverExpires: true))));
        Assert.True(QuarantineRules.IsServiceAccount(Account() with { ServicePrincipalNames = ["HTTP/www"] }));

        var computer = Account(Status(passwordNeverExpires: true), ObjectKind.Computer) with
        {
            ServicePrincipalNames = ["HOST/SRV01", "RestrictedKrbHost/SRV01"],
        };
        Assert.False(QuarantineRules.IsServiceAccount(computer));
        Assert.True(QuarantineRules.IsServiceAccount(computer with { ServicePrincipalNames = ["msclustervirtualserver/KLASTER"] }));
    }

    [Fact]
    public void Exclusions_NeverOffered()
    {
        var info = FakeDirectorySession.CreateInfo();
        var account = Account();
        var domainSid = FakeDirectorySession.DefaultDomainSid;

        Assert.Equal(QuarantineExclusion.None, QuarantineRules.ExclusionOf(account, info));
        Assert.Equal(QuarantineExclusion.OwnAccount,
            QuarantineRules.ExclusionOf(account with { DistinguishedName = info.BoundUserDn! }, info));
        Assert.Equal(QuarantineExclusion.BuiltinAccount, QuarantineRules.ExclusionOf(account with { ObjectSid = $"{domainSid}-500" }, info));
        Assert.Equal(QuarantineExclusion.BuiltinAccount, QuarantineRules.ExclusionOf(account with { ObjectSid = $"{domainSid}-501" }, info));
        Assert.Equal(QuarantineExclusion.BuiltinAccount, QuarantineRules.ExclusionOf(account with { ObjectSid = $"{domainSid}-502" }, info));
        Assert.Equal(QuarantineExclusion.BuiltinAccount, QuarantineRules.ExclusionOf(account with { SamAccountName = "krbtgt_12345" }, info));
        Assert.Equal(QuarantineExclusion.CriticalSystemObject,
            QuarantineRules.ExclusionOf(account with { IsCriticalSystemObject = true }, info));
        Assert.Equal(QuarantineExclusion.DomainController,
            QuarantineRules.ExclusionOf(account with { Control = UserAccountControl.ServerTrustAccount }, info));
        Assert.Equal(QuarantineExclusion.DomainController,
            QuarantineRules.ExclusionOf(account with { Control = UserAccountControl.PartialSecretsAccount }, info));
        Assert.Equal(QuarantineExclusion.DomainController,
            QuarantineRules.ExclusionOf(account with { Kind = ObjectKind.Computer, PrimaryGroupId = 521 }, info));
        // Microsoft Entra Seamless SSO: by its name or by its service principal name.
        var computer = account with { Kind = ObjectKind.Computer };
        Assert.Equal(QuarantineExclusion.SingleSignOnAccount,
            QuarantineRules.ExclusionOf(computer with { SamAccountName = "azureadssoacc$" }, info));
        Assert.Equal(QuarantineExclusion.SingleSignOnAccount, QuarantineRules.ExclusionOf(
            computer with { ServicePrincipalNames = ["HOST/autologon.microsoftazuread-sso.com"] }, info));
        Assert.Equal(QuarantineExclusion.TrustAccount,
            QuarantineRules.ExclusionOf(account with { Control = UserAccountControl.InterdomainTrustAccount }, info));
        Assert.Equal(QuarantineExclusion.ManagedServiceAccount,
            QuarantineRules.ExclusionOf(account with { Kind = ObjectKind.GroupManagedServiceAccount }, info));
    }

    [Theory]
    [InlineData(@"CONTOSO\lukasz.zolty", true)]
    [InlineData(@"contoso\LUKASZ.ZOLTY", true)]
    [InlineData("lukasz.zolty@contoso.test", true)]
    [InlineData(@"INNA\lukasz.zolty", false)]
    [InlineData(@"CONTOSO\jan.kowalski", false)]
    public void WithoutTheDnOfTheSignedInAccount_TheBoundIdentityDecides(string identity, bool own)
    {
        var info = FakeDirectorySession.CreateInfo() with { BoundUserDn = null, BoundIdentity = identity };

        Assert.Equal(own ? QuarantineExclusion.OwnAccount : QuarantineExclusion.None, QuarantineRules.ExclusionOf(Account(), info));
    }

    [Fact]
    public void IsInactive_UsesTheNewestLogonOrTheCreation()
    {
        Assert.True(QuarantineRules.IsInactive(Account(Status(logonDaysAgo: 90)), 90));
        Assert.False(QuarantineRules.IsInactive(Account(Status(logonDaysAgo: 89)), 90));
        Assert.True(QuarantineRules.IsInactive(Account(Status(logonDaysAgo: null, createdDaysAgo: 90)), 90));
        Assert.False(QuarantineRules.IsInactive(Account(Status(logonDaysAgo: null, createdDaysAgo: 89)), 90));
        Assert.False(QuarantineRules.IsInactive(Account().WithExactLastLogon(Now.AddDays(-1)), 90));
        Assert.True(QuarantineRules.IsInactive(Account().WithExactLastLogon(null), 90));
    }

    [Fact]
    public void Compare_TellsWhatChanged()
    {
        var listed = Account();

        Assert.Equal(QuarantineChange.None, QuarantineRules.Compare(listed, listed, Options));
        Assert.Equal(QuarantineChange.Gone, QuarantineRules.Compare(listed, null, Options));
        Assert.Equal(QuarantineChange.Gone,
            QuarantineRules.Compare(listed, listed with { ObjectSid = $"{FakeDirectorySession.DefaultDomainSid}-2002" }, Options));
        Assert.Equal(QuarantineChange.NewerLogon, QuarantineRules.Compare(listed, Account(Status(logonDaysAgo: 10)), Options));
        Assert.Equal(QuarantineChange.NewerLogon,
            QuarantineRules.Compare(Account(Status(logonDaysAgo: null)), Account(Status(logonDaysAgo: 300)), Options));
        Assert.Equal(QuarantineChange.NewReason, QuarantineRules.Compare(listed, listed with { IsPrivileged = true }, Options));
        Assert.Equal(QuarantineChange.NewReason,
            QuarantineRules.Compare(listed, listed with { Protection = QuarantineProtection.Protected }, Options));

        // A reason that went away is no change.
        Assert.Equal(QuarantineChange.None, QuarantineRules.Compare(listed with { IsPrivileged = true }, listed, Options));
    }

    [Fact]
    public void Compare_CarriesTheExactLogonOverToTheSecondRead()
    {
        var listed = Account().WithExactLastLogon(Now.AddDays(-2));

        Assert.Equal(QuarantineChange.None, QuarantineRules.Compare(listed, Account(), Options));
    }

    [Fact]
    public void ToString_PrintsNoNamesOrDns()
    {
        var text = Account().ToString() + new QuarantineCriteria { BaseDn = "OU=Tajne,DC=contoso,DC=test" };

        Assert.DoesNotContain("Łukasz", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Tajne", text, StringComparison.Ordinal);
    }
}
