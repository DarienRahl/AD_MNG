using AdMng.Core.Directory;
using AdMng.Core.Helpdesk;
using AdMng.Testing;

namespace AdMng.Core.Tests.Helpdesk;

/// <summary>The resultant password policy of a user and the fine-grained policies (p5-helpdesk.md 2, Password policy).</summary>
public class PasswordPolicyReaderTests
{
    private readonly FakeDirectoryBuilder _builder = new();
    private readonly SampleCompany _company;
    private readonly string _strict;

    public PasswordPolicyReaderTests()
    {
        _company = _builder.AddSampleCompany();
        _builder.AddWatchdogInfrastructure();
        _strict = _builder.AddPasswordSettings("Administratorzy", 10, TimeSpan.FromHours(1), [_company.GroupIt]);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private FakeDirectorySession Session => _builder.Session;

    [Fact]
    public async Task WithoutAResultantPso_TheDomainPolicyApplies()
    {
        var result = await PasswordPolicyReader.ReadResultantAsync(Session, _company.JanKowalski, Ct);

        Assert.Equal(PasswordPolicySource.Domain, result.Source);
        Assert.Null(result.PsoDn);
        var policy = result.Policy!;
        Assert.Equal(7, policy.MinimumLength);
        Assert.Equal(24, policy.HistoryLength);
        Assert.True(policy.ComplexityRequired);
        Assert.False(policy.ReversibleEncryption);
        Assert.Equal(TimeSpan.FromDays(1), policy.MinimumAge);
        Assert.Equal(TimeSpan.FromDays(42), policy.MaximumAge);
        Assert.Equal(5, policy.LockoutThreshold);
        Assert.Equal(TimeSpan.FromMinutes(30), policy.LockoutDuration);
        Assert.Equal(TimeSpan.FromMinutes(30), policy.LockoutObservationWindow);
    }

    [Fact]
    public async Task TheDomainPolicy_NeverExpiresAndUntilUnlocked_AreNull()
    {
        Session.SetValues(_builder.DomainDn, "maxPwdAge", "-9223372036854775808");
        Session.SetValues(_builder.DomainDn, "lockoutDuration", "-9223372036854775808");
        Session.SetValues(_builder.DomainDn, "pwdProperties", "17");
        Session.SetValues(_builder.DomainDn, "minPwdAge", "0");

        var policy = (await PasswordPolicyReader.ReadDomainPolicyAsync(Session, Ct))!;

        Assert.Null(policy.MaximumAge);
        Assert.Null(policy.LockoutDuration);
        Assert.Equal(TimeSpan.Zero, policy.MinimumAge);
        Assert.True(policy.ComplexityRequired);
        Assert.True(policy.ReversibleEncryption);
    }

    [Fact]
    public async Task AnIncompleteDomainHead_IsUnknown()
    {
        Session.HideAttributes(_builder.DomainDn, "lockoutThreshold");

        var result = await PasswordPolicyReader.ReadResultantAsync(Session, _company.JanKowalski, Ct);

        Assert.Equal(PasswordPolicySource.Unknown, result.Source);
        Assert.Null(result.Policy);
        Assert.Null(result.PsoDn);
    }

    [Fact]
    public async Task WithAReadablePso_ItsSettingsApply()
    {
        Session.SetResultantPso(_company.JanKowalski, _strict);

        var result = await PasswordPolicyReader.ReadResultantAsync(Session, _company.JanKowalski, Ct);

        Assert.Equal(PasswordPolicySource.FineGrained, result.Source);
        Assert.Equal(_strict, result.PsoDn);
        Assert.Equal("Administratorzy", result.PsoName);
        Assert.Equal(10, result.Precedence);
        Assert.Equal(14, result.Policy!.MinimumLength);
        Assert.Equal(TimeSpan.FromDays(60), result.Policy.MaximumAge);
        Assert.Equal(TimeSpan.FromHours(1), result.Policy.LockoutDuration);
        Assert.Equal(3, result.Policy.LockoutThreshold);
    }

    [Theory]
    [InlineData(DirectoryErrorKind.AccessDenied)]
    [InlineData(DirectoryErrorKind.NoSuchObject)]
    public async Task AnUnreadablePso_IsUnknown_NeverTheDomainPolicy(DirectoryErrorKind error)
    {
        Session.SetResultantPso(_company.JanKowalski, _strict);
        Session.FailNext(FakeOperationKind.Get, _strict, error);
        Session.ClearOperations();

        var result = await PasswordPolicyReader.ReadResultantAsync(Session, _company.JanKowalski, Ct);

        Assert.Equal(PasswordPolicySource.Unknown, result.Source);
        Assert.Null(result.Policy);
        Assert.Equal(_strict, result.PsoDn);
        Assert.Equal("Administratorzy", result.PsoName);
        Assert.DoesNotContain(Session.Operations, o => Core.Ldap.DistinguishedName.AreEqual(o.DistinguishedName, _builder.DomainDn));
    }

    [Fact]
    public async Task APsoWithoutReadableSettings_IsUnknown()
    {
        Session.SetResultantPso(_company.JanKowalski, _strict);
        Session.HideAttributes(_strict, "msDS-LockoutThreshold");

        var result = await PasswordPolicyReader.ReadResultantAsync(Session, _company.JanKowalski, Ct);

        Assert.Equal(PasswordPolicySource.Unknown, result.Source);
        Assert.Null(result.Policy);
        Assert.Equal("Administratorzy", result.PsoName);
    }

    [Fact]
    public async Task OtherFailuresAreNotHidden()
    {
        Session.SetResultantPso(_company.JanKowalski, _strict);
        Session.FailNext(FakeOperationKind.Get, _strict, DirectoryErrorKind.ServerUnavailable);

        var error = await Assert.ThrowsAsync<DirectoryException>(() => PasswordPolicyReader.ReadResultantAsync(Session, _company.JanKowalski, Ct));

        Assert.Equal(DirectoryErrorKind.ServerUnavailable, error.Kind);
    }

    [Fact]
    public async Task FineGrainedPolicies_AreListedByPrecedenceThenName_WithWhereTheyApply()
    {
        _builder.AddPasswordSettings("Zarząd", 5, TimeSpan.FromMinutes(15), [_company.JanKowalski, _company.PawelLewandowski]);
        _builder.AddPasswordSettings("Archiwum", 10, TimeSpan.FromMinutes(15));

        var policies = await PasswordPolicyReader.ReadFineGrainedAsync(Session, Ct);

        Assert.Equal(["Zarząd", "Administratorzy", "Archiwum"], policies.Select(p => p.Name));
        Assert.Equal(5, policies[0].Precedence);
        Assert.Equal([_company.JanKowalski, _company.PawelLewandowski], policies[0].AppliesTo);
        Assert.Equal(14, policies[0].Policy!.MinimumLength);
        Assert.Empty(policies[2].AppliesTo);
        Assert.Equal($"CN=Password Settings Container,CN=System,{_builder.DomainDn}", PasswordPolicyReader.ContainerDn(Session.Info));
    }

    [Fact]
    public async Task FineGrainedPolicies_ReadEveryValueOfALargeAppliesTo()
    {
        var policy = _builder.AddPasswordSettings("Wielka", 1, TimeSpan.FromMinutes(15),
            [_company.JanKowalski, _company.PawelLewandowski, _company.ZanetaSzymanska]);
        Session.MaxValueRange = 2;

        var found = Assert.Single(await PasswordPolicyReader.ReadFineGrainedAsync(Session, Ct), p => p.DistinguishedName == policy);

        Assert.Equal(3, found.AppliesTo.Count);
    }
}
