using AdMng.Core.Directory;
using AdMng.Core.Helpdesk;
using AdMng.Testing;

namespace AdMng.Core.Tests.Helpdesk;

/// <summary>BitLocker recovery keys: lists and searches without passwords, one password on demand, key ID input.</summary>
public class BitLockerTests
{
    private const string Password = "111111-222222-333333-444444-555555-666666-777777-888888";
    private static readonly Guid KeyA = new("8bc93f3b-2f9a-4b37-9c3e-0123456789ab");
    private static readonly Guid KeyB = new("8bc93f3b-aaaa-4b37-9c3e-0123456789ab");
    private static readonly Guid KeyC = new("1f00c000-2f9a-4b37-9c3e-0123456789ab");
    private static readonly DateTimeOffset Older = new(2025, 3, 4, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Newer = new(2026, 5, 4, 9, 15, 0, TimeSpan.FromHours(2));

    private readonly FakeDirectoryBuilder _builder;
    private readonly SampleCompany _company;

    public BitLockerTests()
    {
        _builder = new FakeDirectoryBuilder(schema: FakeSchema.Create(helpdesk: true));
        _company = _builder.AddSampleCompany();
        _builder.AddBitLockerKey(_company.Computer1, KeyA, Password, Older);
        _builder.AddBitLockerKey(_company.Computer1, KeyC, Password, Newer);
        _builder.AddBitLockerKey(_company.Laptop, KeyB, Password, Older);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private FakeDirectorySession Session => _builder.Session;

    private void AssertNeverReadTheSecrets() =>
        Assert.All(Session.Operations, o => Assert.DoesNotContain(o.Attributes ?? [], a => a is "msFVE-RecoveryPassword" or "msFVE-KeyPackage" or "*"));

    [Theory]
    [InlineData("8bc93f3b", "8BC93F3B")]
    [InlineData("  {8BC93F3B} ", "8BC93F3B")]
    [InlineData("8BC93F3B-2F9A-4B37-9C3E-0123456789AB", "8BC93F3B-2F9A-4B37-9C3E-0123456789AB")]
    [InlineData("{8bc93f3b-2f9a-4b37-9c3e-0123456789ab}", "8BC93F3B-2F9A-4B37-9C3E-0123456789AB")]
    [InlineData("8bc93f3b2f9a4b379c3e0123456789ab", "8BC93F3B-2F9A-4B37-9C3E-0123456789AB")]
    public void KeyId_AcceptsTheFirstEightCharactersOrAGuid(string input, string normalized)
    {
        Assert.True(BitLockerKeyId.TryParse(input, out var keyId));
        Assert.Equal(normalized, keyId.ToString());
        Assert.Equal(normalized.Length == 8, keyId.Prefix is not null);
        Assert.Equal(normalized.Length != 8, keyId.Guid is not null);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("8bc93f3")]
    [InlineData("8bc93f3bb")]
    [InlineData("8bc93f3z")]
    [InlineData("8bc93f3b-2f9a")]
    [InlineData("(objectClass=*)")]
    public void KeyId_RejectsAnythingElse(string? input)
    {
        Assert.False(BitLockerKeyId.TryParse(input, out var keyId));
        Assert.Null(keyId);
    }

    [Fact]
    public async Task List_GivesTheKeysOfTheComputer_NewestFirst_WithoutPasswords()
    {
        Session.ClearOperations();

        var keys = await BitLockerReader.ListAsync(Session, _company.Computer1, Ct);

        Assert.Equal([KeyC, KeyA], keys.Select(k => k.RecoveryGuid!.Value));
        Assert.All(keys, k => Assert.Equal("WAW-PC001", k.ComputerName));
        Assert.All(keys, k => Assert.Equal(_company.Computer1, k.ComputerDn));
        Assert.Equal(Newer.ToUniversalTime(), keys[0].Created);
        Assert.NotNull(keys[0].VolumeGuid);
        var search = Assert.Single(Session.Operations);
        Assert.Equal(SearchScope.OneLevel, search.Search!.Scope);
        Assert.Equal("(objectClass=msFVE-RecoveryInformation)", search.Search.Filter);
        AssertNeverReadTheSecrets();
    }

    [Fact]
    public async Task List_TheKeyIdFallsBackToTheObjectName()
    {
        var keys = await BitLockerReader.ListAsync(Session, _company.Laptop, Ct);
        Session.HideAttributes(keys[0].DistinguishedName, "msFVE-RecoveryGuid", "msFVE-VolumeGuid");

        var hidden = Assert.Single(await BitLockerReader.ListAsync(Session, _company.Laptop, Ct));

        Assert.Equal(KeyB, hidden.RecoveryGuid);
        Assert.Null(hidden.VolumeGuid);
    }

    [Fact]
    public async Task Search_ByTheFirstEightCharacters_MatchesTheNames()
    {
        Assert.True(BitLockerKeyId.TryParse("8bc93f3b", out var keyId));
        Session.ClearOperations();

        var result = await BitLockerReader.SearchAsync(Session, keyId, Ct);

        Assert.False(result.Truncated);
        Assert.Equal([KeyA, KeyB], result.Keys.Select(k => k.RecoveryGuid!.Value).Order());
        Assert.Equal(["KRK-LT001", "WAW-PC001"], result.Keys.Select(k => k.ComputerName).Order(StringComparer.Ordinal));
        var search = Assert.Single(Session.Operations).Search!;
        Assert.Equal(_builder.DomainDn, search.BaseDn);
        Assert.Equal("(&(objectClass=msFVE-RecoveryInformation)(name=*{8BC93F3B-*))", search.Filter);
        Assert.Equal(BitLockerReader.MaxSearchResults + 1, search.SizeLimit);
        AssertNeverReadTheSecrets();
    }

    [Fact]
    public async Task Search_ByTheWholeGuid_MatchesTheRecoveryGuid()
    {
        Assert.True(BitLockerKeyId.TryParse(KeyB.ToString(), out var keyId));
        Session.ClearOperations();

        var result = await BitLockerReader.SearchAsync(Session, keyId, Ct);

        Assert.Equal("KRK-LT001", Assert.Single(result.Keys).ComputerName);
        Assert.Contains("(msFVE-RecoveryGuid=\\", Assert.Single(Session.Operations).Search!.Filter, StringComparison.Ordinal);
        AssertNeverReadTheSecrets();
    }

    [Fact]
    public async Task Search_StopsAtOneHundredResults()
    {
        for (var i = 0; i < BitLockerReader.MaxSearchResults; i++)
        {
            _builder.AddBitLockerKey(_company.Computer2, Guid.Parse($"8bc93f3b-0000-0000-0000-{i:x12}"), Password, Older.AddMinutes(i));
        }

        Assert.True(BitLockerKeyId.TryParse("8BC93F3B", out var keyId));

        var result = await BitLockerReader.SearchAsync(Session, keyId, Ct);

        Assert.Equal(BitLockerReader.MaxSearchResults, result.Keys.Count);
        Assert.True(result.Truncated);
    }

    [Fact]
    public async Task ReadPassword_ReadsOnlyThatAttributeOfOneKey()
    {
        var key = Assert.Single(await BitLockerReader.ListAsync(Session, _company.Laptop, Ct));
        Session.ClearOperations();

        var password = await BitLockerReader.ReadPasswordAsync(Session, key.DistinguishedName, Ct);

        Assert.Equal(Password, password);
        Assert.Equal(["msFVE-RecoveryPassword"], Assert.Single(Session.Operations).Attributes);
        Assert.DoesNotContain(Password, key.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadPassword_WithoutTheRight_GivesNull_AndAMissingKeyFails()
    {
        var key = Assert.Single(await BitLockerReader.ListAsync(Session, _company.Laptop, Ct));
        Session.HideAttributes(key.DistinguishedName, "msFVE-RecoveryPassword");

        Assert.Null(await BitLockerReader.ReadPasswordAsync(Session, key.DistinguishedName, Ct));
        var error = await Assert.ThrowsAsync<DirectoryException>(
            () => BitLockerReader.ReadPasswordAsync(Session, $"CN=Nie ma,{_company.Laptop}", Ct));
        Assert.Equal(DirectoryErrorKind.NoSuchObject, error.Kind);
    }
}
