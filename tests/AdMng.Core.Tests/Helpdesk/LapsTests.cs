using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Audit;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Helpdesk;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Core.Security;
using AdMng.Core.Templates;
using AdMng.Testing;

namespace AdMng.Core.Tests.Helpdesk;

/// <summary>Windows LAPS and legacy LAPS: parsers, outcomes, what is read when, "Expire now" (p5-helpdesk.md 2, LAPS).</summary>
public class LapsTests
{
    private const string Password = "Zażółć-gęślą#42";
    private const string LegacyPassword = "Stare!Hasło-7";
    private static readonly DateTimeOffset Updated = new(2026, 11, 1, 6, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Expiry = new(2026, 12, 1, 6, 0, 0, TimeSpan.Zero);

    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 11, 15, 10, 0, 0, TimeSpan.Zero));
    private readonly FakeDirectoryBuilder _builder;
    private readonly SampleCompany _company;

    public LapsTests()
    {
        _builder = new FakeDirectoryBuilder(schema: FakeSchema.Create(helpdesk: true), timeProvider: _time);
        _company = _builder.AddSampleCompany();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private FakeDirectorySession Session => _builder.Session;

    private string Computer => _company.Computer1;

    private static string FileTime(DateTimeOffset time) => AdConvert.ToFileTime(time).ToString(CultureInfo.InvariantCulture);

    private void SetWindows(string? json, byte[]? encrypted, DateTimeOffset? expiry = null)
    {
        Session.SetValues(Computer, LapsAttributes.WindowsExpiration, expiry is { } e ? [FileTime(e)] : []);
        Session.SetValues(Computer, LapsAttributes.WindowsPassword, json is null ? [] : [json]);
        Session.SetValues(Computer, LapsAttributes.WindowsEncryptedPassword, encrypted is null ? [] : [encrypted]);
    }

    private Task<LapsReadResult> ReadAsync(ILapsPasswordDecryptor? decryptor = null) =>
        new LapsReader(decryptor).ReadPasswordAsync(Session, Computer, Ct);

    [Fact]
    public void Json_ReadsAccountTimeAndPassword_AndNeverPrintsThem()
    {
        var json = FakeDirectoryBuilder.LapsJson("Administrator", Password, Updated);

        Assert.True(LapsPasswordJson.TryParse(json, out var secret));

        Assert.Equal("Administrator", secret!.Account);
        Assert.Equal(Password, secret.Password);
        Assert.Equal(Updated, secret.UpdateTime);
        Assert.Equal("LapsSecret", secret.ToString());
        Assert.DoesNotContain(Password, $"{secret}", StringComparison.Ordinal);
    }

    [Fact]
    public void Json_TheMicrosoftExample_Parses()
    {
        Assert.True(LapsPasswordJson.TryParse("""{"n":"Administrator","t":"1d8161b5d45e0e7","p":"A6a3#7%eb!57be4a4B95Z43394ba956de69e5d8975#$8a6d)4f82da6ad500HGx","i":{"x":1}}""", out var secret));

        Assert.Equal("Administrator", secret!.Account);
        Assert.Equal(2022, secret.UpdateTime!.Value.Year);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("hasło")]
    [InlineData("[1,2]")]
    [InlineData("""{"n":"a","t":"1"}""")]
    [InlineData("""{"p":""}""")]
    [InlineData("""{"p":5}""")]
    [InlineData("""{"p":"x"} extra""")]
    [InlineData("""{"p":"x" """)]
    public void Json_RejectsWhatIsNotTheLapsJson(string? json)
    {
        Assert.False(LapsPasswordJson.TryParse(json, out var secret));
        Assert.Null(secret);
    }

    [Fact]
    public void Utf16_TrailingNulAndMissingTime_Parse()
    {
        var bytes = Encoding.Unicode.GetBytes($$"""{"n":"a","p":"{{Password}}"}""" + "\0");

        Assert.True(LapsPasswordJson.TryParseUtf16(bytes, out var secret));
        Assert.Equal(Password, secret!.Password);
        Assert.Null(secret.UpdateTime);
        Assert.False(LapsPasswordJson.TryParseUtf16(bytes.AsSpan(1), out _));
    }

    [Fact]
    public void Blob_ReadsTimeAndProtectedData()
    {
        var value = FakeDirectoryBuilder.LapsEncryptedValue(Updated, [1, 2, 3, 4]);

        Assert.True(LapsEncryptedBlob.TryParse(value, out var blob));

        Assert.Equal(Updated, blob!.UpdateTime);
        Assert.Equal(0u, blob.Flags);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, blob.ProtectedData.ToArray());
        Assert.Equal("LapsEncryptedBlob(4 B)", blob.ToString());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(16)]
    [InlineData(19)]
    public void Blob_RejectsAShortValueOrALengthThatDoesNotFit(int length)
    {
        var value = FakeDirectoryBuilder.LapsEncryptedValue(Updated, [1, 2, 3, 4]).AsMemory(0, length);

        Assert.False(LapsEncryptedBlob.TryParse(value, out var blob));
        Assert.Null(blob);
    }

    [Fact]
    public async Task Status_ReadsOnlyTheExpiryTimes()
    {
        SetWindows(FakeDirectoryBuilder.LapsJson("Administrator", Password, Updated), null, Expiry);
        Session.ClearOperations();

        var status = await new LapsReader().ReadStatusAsync(Session, Computer, Ct);

        Assert.True(status.WindowsInSchema);
        Assert.True(status.LegacyInSchema);
        Assert.Equal(Expiry, status.WindowsExpiration);
        Assert.Null(status.LegacyExpiration);
        var read = Assert.Single(Session.Operations);
        Assert.Equal([LapsAttributes.WindowsExpiration, LapsAttributes.LegacyExpiration], read.Attributes);
        Assert.DoesNotContain(read.Attributes, a => a.Contains("Password", StringComparison.OrdinalIgnoreCase) && !a.Contains("Expiration", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ASchemaWithoutLaps_ReadsNothing()
    {
        var builder = new FakeDirectoryBuilder();
        var computer = builder.AddSampleCompany().Computer1;
        builder.Session.ClearOperations();

        var status = await new LapsReader().ReadStatusAsync(builder.Session, computer, Ct);
        var passwords = await new LapsReader().ReadPasswordAsync(builder.Session, computer, Ct);

        Assert.False(status.InSchema);
        Assert.Empty(passwords.Entries);
        Assert.Empty(builder.Session.Operations);
    }

    [Fact]
    public async Task Read_ClearWindowsPassword()
    {
        SetWindows(FakeDirectoryBuilder.LapsJson("Administrator", Password, Updated), null, Expiry);

        var result = await ReadAsync();

        var windows = result.Entry(LapsSource.WindowsLaps)!;
        Assert.Equal(LapsOutcome.Password, windows.Outcome);
        Assert.Equal(Password, windows.Secret!.Password);
        Assert.Equal(Updated, windows.UpdateTime);
        Assert.Equal(Expiry, windows.Expiration);
        Assert.Equal(LapsOutcome.NotStored, result.Entry(LapsSource.LegacyLaps)!.Outcome);
        Assert.DoesNotContain(Password, result.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Password, windows.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Read_LegacyPassword_IsAnEntryOfItsOwn()
    {
        Session.SetValues(Computer, LapsAttributes.LegacyPassword, LegacyPassword);
        Session.SetValues(Computer, LapsAttributes.LegacyExpiration, FileTime(Expiry));

        var result = await ReadAsync();

        var legacy = result.Entry(LapsSource.LegacyLaps)!;
        Assert.Equal(LapsOutcome.Password, legacy.Outcome);
        Assert.Equal(LegacyPassword, legacy.Secret!.Password);
        Assert.Null(legacy.Secret.Account);
        Assert.Equal(Expiry, legacy.Expiration);
        Assert.Equal(LapsOutcome.NotStored, result.Entry(LapsSource.WindowsLaps)!.Outcome);
    }

    [Fact]
    public async Task Read_AnExpiryWithoutAPassword_IsNotReadable()
    {
        SetWindows(FakeDirectoryBuilder.LapsJson("Administrator", Password, Updated), null, Expiry);
        Session.SetValues(Computer, LapsAttributes.LegacyExpiration, FileTime(Expiry));
        Session.HideAttributes(Computer, LapsAttributes.WindowsPassword, LapsAttributes.LegacyPassword);

        var result = await ReadAsync();

        Assert.All(result.Entries, e => Assert.Equal(LapsOutcome.NotReadable, e.Outcome));
        Assert.All(result.Entries, e => Assert.Null(e.Secret));
    }

    [Fact]
    public async Task Read_EncryptedWithoutADecryptor_SaysEncrypted()
    {
        SetWindows(null, FakeDirectoryBuilder.LapsEncryptedValue(Updated, FakeDirectoryBuilder.LapsProtectedData("Administrator", Password, Updated)), Expiry);

        var windows = (await ReadAsync()).Entry(LapsSource.WindowsLaps)!;

        Assert.Equal(LapsOutcome.Encrypted, windows.Outcome);
        Assert.False(windows.DecryptionFailed);
        Assert.Null(windows.Secret);
        Assert.Equal(Updated, windows.UpdateTime);
        Assert.Equal(Expiry, windows.Expiration);
    }

    [Fact]
    public async Task Read_EncryptedWithADecryptor_GivesThePasswordAndZeroesTheBuffer()
    {
        SetWindows(null, FakeDirectoryBuilder.LapsEncryptedValue(Updated, FakeDirectoryBuilder.LapsProtectedData("admin", Password, Updated)));
        var decryptor = new EchoDecryptor();

        var windows = (await ReadAsync(decryptor)).Entry(LapsSource.WindowsLaps)!;

        Assert.Equal(LapsOutcome.Password, windows.Outcome);
        Assert.Equal(Password, windows.Secret!.Password);
        Assert.Equal("admin", windows.Secret.Account);
        Assert.True(decryptor.Last!.IsDisposed);
    }

    [Fact]
    public async Task Read_AnAccountThatCannotDecrypt_SaysEncrypted()
    {
        SetWindows(null, FakeDirectoryBuilder.LapsEncryptedValue(Updated, [1, 2]));

        foreach (var decryptor in new ILapsPasswordDecryptor[] { new RefusingDecryptor(), new ThrowingDecryptor() })
        {
            var windows = (await ReadAsync(decryptor)).Entry(LapsSource.WindowsLaps)!;
            Assert.Equal(LapsOutcome.Encrypted, windows.Outcome);
            Assert.True(windows.DecryptionFailed);
        }
    }

    [Theory]
    [InlineData(1, LapsOutcome.Password)]
    [InlineData(-1, LapsOutcome.Encrypted)]
    [InlineData(0, LapsOutcome.Password)]
    public async Task Read_BothWindowsValues_TheNewerUpdateTimeWins(int clearNewerByDays, LapsOutcome expected)
    {
        var encrypted = FakeDirectoryBuilder.LapsEncryptedValue(Updated, [1, 2]);
        SetWindows(FakeDirectoryBuilder.LapsJson("Administrator", Password, Updated.AddDays(clearNewerByDays)), encrypted);

        Assert.Equal(expected, (await ReadAsync()).Entry(LapsSource.WindowsLaps)!.Outcome);
    }

    [Fact]
    public async Task Read_AValueInAnUnknownFormat_IsSaidSo()
    {
        SetWindows("not json", null, Expiry);
        Assert.Equal(LapsOutcome.UnknownFormat, (await ReadAsync()).Entry(LapsSource.WindowsLaps)!.Outcome);

        SetWindows(null, [1, 2, 3], Expiry);
        Assert.Equal(LapsOutcome.UnknownFormat, (await ReadAsync()).Entry(LapsSource.WindowsLaps)!.Outcome);

        SetWindows(null, FakeDirectoryBuilder.LapsEncryptedValue(Updated, [1, 2]), Expiry);
        Assert.Equal(LapsOutcome.UnknownFormat, (await ReadAsync(new EchoDecryptor())).Entry(LapsSource.WindowsLaps)!.Outcome);
    }

    [Fact]
    public async Task Read_AMissingComputer_Fails()
    {
        var error = await Assert.ThrowsAsync<DirectoryException>(() => new LapsReader().ReadPasswordAsync(Session, $"CN=Nie ma,{_builder.ComputersDn}", Ct));

        Assert.Equal(DirectoryErrorKind.NoSuchObject, error.Kind);
    }

    [Fact]
    public async Task ExpireNow_WritesTheCurrentTimeToTheExpiryAttributesTheComputerHas()
    {
        SetWindows(FakeDirectoryBuilder.LapsJson("Administrator", Password, Updated), null, Expiry);
        var status = await new LapsReader().ReadStatusAsync(Session, Computer, Ct);

        var operations = LapsExpiry.ExpireNow(status, _time.GetUtcNow());
        var plan = await new ChangePlanner(new TemplateEngine(), new PasswordGenerator(), _time)
            .PlanAsync(Session, new BatchRequest([Computer], operations) { Title = "Wygaś hasło LAPS" }, null, null, Ct);
        var audit = new InMemoryAuditLog();
        var result = await new BatchExecutor(audit, _time).ExecuteAsync(Session, plan, new BatchOptions(), null, Ct);

        Assert.Equal(1, result.SucceededCount);
        Assert.Equal([LapsAttributes.WindowsExpiration], LapsExpiry.Attributes(status));
        // The change plan replaces the value it read (delete old, add new): only the expiry attribute is written.
        var write = Assert.Single(Session.Writes);
        Assert.All(write.Modifications!, m => Assert.Equal(LapsAttributes.WindowsExpiration, m.Attribute));
        var added = Assert.Single(write.Modifications!, m => m.Operation == ModificationOperation.Add);
        Assert.Equal(FileTime(_time.GetUtcNow()), Assert.Single(added.Values));
        Assert.Equal(FileTime(_time.GetUtcNow()), Assert.Single(Session.GetValues(Computer, LapsAttributes.WindowsExpiration)));
        Assert.Empty(Session.GetValues(Computer, LapsAttributes.LegacyExpiration));
        Assert.All(audit.Entries, e => Assert.DoesNotContain(Password, $"{e.OldValue}{e.NewValue}", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ExpireNow_BothLaps_WritesBoth_AndAComputerWithoutExpiryGivesNoOperation()
    {
        Session.SetValues(Computer, LapsAttributes.LegacyExpiration, FileTime(Expiry));
        SetWindows(null, null, Expiry);
        var status = await new LapsReader().ReadStatusAsync(Session, Computer, Ct);
        var empty = await new LapsReader().ReadStatusAsync(Session, _company.Computer2, Ct);

        Assert.Equal(2, LapsExpiry.ExpireNow(status, _time.GetUtcNow()).Count);
        var one = Assert.Single(LapsExpiry.ExpireNow(status, _time.GetUtcNow(), a => a == LapsAttributes.LegacyExpiration));
        Assert.Equal(LapsAttributes.LegacyExpiration, Assert.IsType<SetValuesOperation>(one).Attribute);
        Assert.Empty(LapsExpiry.ExpireNow(empty, _time.GetUtcNow()));
    }

    /// <summary>Returns the protected data as the clear bytes (the fake values are not really encrypted).</summary>
    private sealed class EchoDecryptor : ILapsPasswordDecryptor
    {
        public SensitiveBuffer? Last { get; private set; }

        public Task<SensitiveBuffer?> DecryptAsync(ReadOnlyMemory<byte> protectedData, CancellationToken cancellationToken)
        {
            Last = SensitiveBuffer.Copy(protectedData.Span);
            return Task.FromResult<SensitiveBuffer?>(Last);
        }
    }

    private sealed class RefusingDecryptor : ILapsPasswordDecryptor
    {
        public Task<SensitiveBuffer?> DecryptAsync(ReadOnlyMemory<byte> protectedData, CancellationToken cancellationToken) =>
            Task.FromResult<SensitiveBuffer?>(null);
    }

    private sealed class ThrowingDecryptor : ILapsPasswordDecryptor
    {
        public Task<SensitiveBuffer?> DecryptAsync(ReadOnlyMemory<byte> protectedData, CancellationToken cancellationToken) =>
            throw new CryptographicException("Nie można odszyfrować.");
    }
}
