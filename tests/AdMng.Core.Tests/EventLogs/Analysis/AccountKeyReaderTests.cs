using AdMng.Core.ActiveDirectory;
using AdMng.Core.EventLogs.Analysis;
using AdMng.Testing;

namespace AdMng.Core.Tests.EventLogs.Analysis;

/// <summary>The LDAP reads of the hardening readiness check against the fake directory (design note e3-hardening-readiness.md 2.1).</summary>
public sealed class AccountKeyReaderTests
{
    private static readonly DateTimeOffset AesSince = new(2012, 5, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Context_HasTheDomainSidTheAesDateAndKrbtgt()
    {
        var builder = Domain();

        var context = await AccountKeyReader.ReadContextAsync(builder.Session, TestContext.Current.CancellationToken);

        Assert.Equal(builder.DomainSid, context.DomainSid);
        Assert.Equal(AesSince, context.AesSince);
        Assert.Equal(("krbtgt", AccountKeyKind.Krbtgt, AccountKeyRisk.None), (context.Krbtgt!.SamAccountName, context.Krbtgt.Kind, context.Krbtgt.Risk));
        Assert.True(context.Krbtgt.IsDisabled);
    }

    [Fact]
    public async Task Context_WithoutTheGroup_DoesNotJudgeThePasswordAge()
    {
        var builder = new FakeDirectoryBuilder();
        builder.Session.SeedAttributes(builder.KrbtgtDn, new Dictionary<string, object?> { [Attr.PwdLastSet] = AesSince.AddYears(-5) });

        var context = await AccountKeyReader.ReadContextAsync(builder.Session, TestContext.Current.CancellationToken);

        Assert.Null(context.AesSince);
        Assert.Equal(AccountKeyRisk.None, context.Krbtgt!.Risk);
    }

    [Fact]
    public async Task Context_KrbtgtWithAnOldPassword_HasAReason()
    {
        var builder = Domain();
        builder.Session.SeedAttributes(builder.KrbtgtDn, new Dictionary<string, object?> { [Attr.PwdLastSet] = AesSince.AddYears(-1) });

        var context = await AccountKeyReader.ReadContextAsync(builder.Session, TestContext.Current.CancellationToken);

        Assert.Equal(AccountKeyRisk.OldPassword, context.Krbtgt!.Risk);
    }

    [Fact]
    public async Task AtRisk_EnabledUsersAndComputersWithAReason()
    {
        var builder = Domain();
        var des = builder.AddUser("Paweł", "Lewandowski", attributes: Types(uac: 0x200 | (int)UserAccountControl.UseDesKeyOnly));
        var rc4 = builder.AddUser("Zofia", "Żak", attributes: Types(types: 0x4, spn: "MSSQLSvc/db.contoso.test"));
        var old = builder.AddUser("Jan", "Kowalski", attributes: new Dictionary<string, object?> { [Attr.PwdLastSet] = AesSince.AddDays(-30) });
        var computer = builder.AddComputer("SRV-APP01", attributes: new Dictionary<string, object?> { [Attr.SupportedEncryptionTypes] = 0x7 });
        // None of these: AES, not set, zero, only feature bits, disabled, must change at next logon.
        builder.AddUser("Grażyna", "Dąbrowska", attributes: Types(types: 0x1C));
        builder.AddUser("Łukasz", "Wiśniewski");
        builder.AddUser("Małgorzata", "Wójcik", attributes: Types(types: 0));
        builder.AddUser("Zbigniew", "Kaźmierczak", attributes: Types(types: 0x10000));
        builder.AddUser("Żaneta", "Szymańska", attributes: Types(uac: 0x202, types: 0x4));
        builder.AddUser("Bartłomiej", "Kozłowski", attributes: new Dictionary<string, object?> { [Attr.PwdLastSet] = 0L });
        var context = await AccountKeyReader.ReadContextAsync(builder.Session, TestContext.Current.CancellationToken);
        var found = new List<AccountKeyInfo>();

        var cut = await AccountKeyReader.ReadAtRiskAsync(builder.Session, context, found.Add, TestContext.Current.CancellationToken);

        Assert.False(cut);
        Assert.Equal(
            new[] { (des, AccountKeyRisk.DesOnly), (rc4, AccountKeyRisk.NoAes), (old, AccountKeyRisk.OldPassword), (computer, AccountKeyRisk.NoAes) }
                .OrderBy(a => a.Item1, StringComparer.Ordinal),
            found.Select(a => (a.DistinguishedName, a.Risk)).OrderBy(a => a.DistinguishedName, StringComparer.Ordinal));
        Assert.Equal(AccountKeyKind.ServiceAccount, found.Single(a => a.DistinguishedName == rc4).Kind);
        Assert.Equal(AccountKeyKind.Computer, found.Single(a => a.DistinguishedName == computer).Kind);
    }

    [Fact]
    public async Task AtRisk_TheListIsCutAtTheCap()
    {
        var builder = Domain();
        for (var i = 0; i < 4; i++)
        {
            builder.AddUser("Jan", "Kowalski" + i, attributes: Types(types: 0x4));
        }

        var context = await AccountKeyReader.ReadContextAsync(builder.Session, TestContext.Current.CancellationToken);
        var found = new List<AccountKeyInfo>();

        Assert.True(await AccountKeyReader.ReadAtRiskAsync(builder.Session, context, found.Add, 3, TestContext.Current.CancellationToken));
        Assert.Equal(3, found.Count);
        found.Clear();
        Assert.False(await AccountKeyReader.ReadAtRiskAsync(builder.Session, context, found.Add, 4, TestContext.Current.CancellationToken));
        Assert.Equal(4, found.Count);
    }

    [Fact]
    public async Task AtRisk_Cancelled_KeepsWhatArrived()
    {
        var builder = Domain();
        builder.AddUser("Jan", "Kowalski", attributes: Types(types: 0x4));
        builder.AddUser("Zofia", "Żak", attributes: Types(types: 0x4));
        var context = await AccountKeyReader.ReadContextAsync(builder.Session, TestContext.Current.CancellationToken);
        using var cancellation = new CancellationTokenSource();
        var found = new List<AccountKeyInfo>();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => AccountKeyReader.ReadAtRiskAsync(builder.Session, context, account =>
        {
            found.Add(account);
            cancellation.Cancel();
        }, cancellation.Token));

        Assert.Single(found);
    }

    [Fact]
    public void AtRiskFilter_LeavesOutTheAgeWithoutTheDate()
    {
        Assert.DoesNotContain("pwdLastSet", AccountKeyReader.AtRiskFilter(null), StringComparison.Ordinal);
        Assert.Contains("(pwdLastSet>=1)", AccountKeyReader.AtRiskFilter(AesSince), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ByNames_FindsAccountsWithAndWithoutAReason_AndEscapesTheNames()
    {
        var builder = Domain();
        builder.AddUser("Jan", "Kowalski", attributes: Types(types: 0x1C));
        builder.AddUser("Zofia", "Żak", attributes: Types(uac: 0x202, types: 0x4));
        builder.AddComputer("SRV-APP01");
        var context = await AccountKeyReader.ReadContextAsync(builder.Session, TestContext.Current.CancellationToken);
        // Names from events are data: a filter character must match itself, never widen the search.
        var names = new List<string> { "jan.kowalski", "zofia.zak", "SRV-APP01$", "nieznany", "*", "a)(objectClass=*", "  ", "JAN.KOWALSKI" };

        var accounts = await AccountKeyReader.ReadByNamesAsync(builder.Session, context, names, TestContext.Current.CancellationToken);

        Assert.Equal(["jan.kowalski", "SRV-APP01$", "zofia.zak"], accounts.Select(a => a.SamAccountName).Order(StringComparer.OrdinalIgnoreCase));
        Assert.Equal(AccountKeyRisk.None, accounts.Single(a => a.SamAccountName == "jan.kowalski").Risk);
        Assert.Equal(AccountKeyRisk.NoAes, accounts.Single(a => a.SamAccountName == "zofia.zak").Risk);
        Assert.Empty(await AccountKeyReader.ReadByNamesAsync(builder.Session, context, [], TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ByNames_AsksForAtMost200_FiftyAtATime()
    {
        var builder = Domain();
        for (var i = 0; i < 205; i++)
        {
            builder.AddUser("Jan", "K" + i.ToString("D3", System.Globalization.CultureInfo.InvariantCulture));
        }

        var context = await AccountKeyReader.ReadContextAsync(builder.Session, TestContext.Current.CancellationToken);
        var names = Enumerable.Range(0, 205).Select(i => $"jan.k{i:D3}").ToList();

        var accounts = await AccountKeyReader.ReadByNamesAsync(builder.Session, context, names, TestContext.Current.CancellationToken);

        Assert.Equal(AccountKeyReader.MaxNames, accounts.Count);
        Assert.DoesNotContain(accounts, a => a.SamAccountName == "jan.k204");
    }

    /// <summary>A domain whose Read-only Domain Controllers group dates from <see cref="AesSince"/>.</summary>
    private static FakeDirectoryBuilder Domain()
    {
        var builder = new FakeDirectoryBuilder();
        builder.AddGroup("Read-only Domain Controllers", attributes: new Dictionary<string, object?>
        {
            [Attr.ObjectSid] = $"{builder.DomainSid}-{WellKnownRids.ReadOnlyDomainControllers}",
            [Attr.WhenCreated] = AdConvert.ToGeneralizedTime(AesSince),
        });
        return builder;
    }

    private static Dictionary<string, object?> Types(int? uac = null, int? types = null, string? spn = null)
    {
        var attributes = new Dictionary<string, object?>();
        if (uac is { } control)
        {
            attributes[Attr.UserAccountControl] = control;
        }

        if (types is { } value)
        {
            attributes[Attr.SupportedEncryptionTypes] = value;
        }

        if (spn is not null)
        {
            attributes[Attr.ServicePrincipalName] = spn;
        }

        return attributes;
    }
}
