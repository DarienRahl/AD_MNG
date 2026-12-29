using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.EventLogs.Analysis;
using AdMng.Core.Model;

namespace AdMng.Core.Tests.EventLogs.Analysis;

/// <summary>The rules on one account entry (design note e3-hardening-readiness.md 2.1).</summary>
public sealed class AccountKeyRulesTests
{
    private static readonly DateTimeOffset AesSince = new(2012, 5, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Recent = new(2026, 9, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void NothingSet_IsNoReason()
    {
        var entry = Account(uac: 0x200, types: null, passwordSet: Recent);

        Assert.Equal(AccountKeyRisk.None, AccountKeyRules.Evaluate(entry, AesSince));
        Assert.Null(AccountKeyRules.AllowedTypes(entry));
    }

    [Theory]
    // No ticket type bit counts as not set: nothing is guessed about the DC's defaults.
    [InlineData(0, false, AccountKeyRisk.None)]
    [InlineData(0x20, false, AccountKeyRisk.None)]
    [InlineData(0x10000, false, AccountKeyRisk.None)]
    [InlineData(0x1, true, AccountKeyRisk.NoAes)]
    [InlineData(0x4, true, AccountKeyRisk.NoAes)]
    [InlineData(0x7, true, AccountKeyRisk.NoAes)]
    // AES session keys do not change the ticket types: RC4 tickets still stop.
    [InlineData(0x24, true, AccountKeyRisk.NoAes)]
    [InlineData(0x8, true, AccountKeyRisk.None)]
    [InlineData(0x1C, true, AccountKeyRisk.None)]
    [InlineData(0x10, true, AccountKeyRisk.None)]
    public void EncryptionTypes_WithoutAes(int value, bool set, AccountKeyRisk expected)
    {
        var entry = Account(uac: 0x200, types: value, passwordSet: Recent);

        Assert.Equal(expected, AccountKeyRules.Evaluate(entry, AesSince));
        Assert.Equal(set, AccountKeyRules.AllowedTypes(entry) is not null);
    }

    [Fact]
    public void AllowedTypes_DropsTheFeatureBits()
    {
        Assert.Equal(EncryptionTypes.Rc4 | EncryptionTypes.Aes256SessionKey,
            AccountKeyRules.AllowedTypes(Account(uac: 0x200, types: 0xF0024, passwordSet: null)));
    }

    [Fact]
    public void DesKeyOnly()
    {
        var entry = Account(uac: 0x200 | (int)UserAccountControl.UseDesKeyOnly, types: 0x1C, passwordSet: Recent);

        Assert.Equal(AccountKeyRisk.DesOnly, AccountKeyRules.Evaluate(entry, AesSince));
    }

    [Fact]
    public void PasswordBeforeTheAesKeys()
    {
        var old = Account(uac: 0x200, types: null, passwordSet: AesSince.AddDays(-1));

        Assert.Equal(AccountKeyRisk.OldPassword, AccountKeyRules.Evaluate(old, AesSince));
        Assert.Equal(AccountKeyRisk.None, AccountKeyRules.Evaluate(Account(uac: 0x200, types: null, passwordSet: AesSince), AesSince));
        // Without the date the age is not judged.
        Assert.Equal(AccountKeyRisk.None, AccountKeyRules.Evaluate(old, null));
        // pwdLastSet 0 (must change at next logon) has no date.
        Assert.Equal(AccountKeyRisk.None, AccountKeyRules.Evaluate(Account(uac: 0x200, types: null, passwordSet: null, pwdLastSetZero: true), AesSince));
    }

    [Fact]
    public void EveryReasonTogether()
    {
        var entry = Account(uac: 0x200 | (int)UserAccountControl.UseDesKeyOnly, types: 0x3, passwordSet: AesSince.AddYears(-1));

        Assert.Equal(AccountKeyRisk.DesOnly | AccountKeyRisk.NoAes | AccountKeyRisk.OldPassword, AccountKeyRules.Evaluate(entry, AesSince));
    }

    [Theory]
    [InlineData("user", null, false, AccountKeyKind.User)]
    [InlineData("user", "MSSQLSvc/db.contoso.test", false, AccountKeyKind.ServiceAccount)]
    [InlineData("computer", "HOST/pc.contoso.test", false, AccountKeyKind.Computer)]
    [InlineData("msDS-GroupManagedServiceAccount", "HTTP/app.contoso.test", false, AccountKeyKind.ServiceAccount)]
    [InlineData("user", null, true, AccountKeyKind.Krbtgt)]
    public void Kinds(string objectClass, string? spn, bool krbtgt, AccountKeyKind expected)
    {
        var classes = objectClass == "msDS-GroupManagedServiceAccount"
            ? new[] { "top", "person", "organizationalPerson", "user", "computer", objectClass }
            : ["top", "person", "organizationalPerson", "user", objectClass];
        var attributes = new List<AttributeValues>
        {
            new(Attr.ObjectClass, classes),
            new(Attr.ObjectSid, [AdConvert.SidToBytes("S-1-5-21-1-2-3-" + (krbtgt ? "502" : "1105"))]),
        };
        if (spn is not null)
        {
            attributes.Add(new AttributeValues(Attr.ServicePrincipalName, [spn]));
        }

        Assert.Equal(expected, AccountKeyRules.KindOf(new DirectoryObject("CN=x,DC=contoso,DC=test", attributes)));
    }

    [Fact]
    public void Info_ToStringCarriesNoValue()
    {
        var info = AccountKeyInfo.From(Account(uac: 0x202, types: 0x4, passwordSet: Recent), AesSince);

        Assert.Equal((AccountKeyRisk.NoAes, true, "jan.kowalski"), (info.Risk, info.IsDisabled, info.SamAccountName));
        Assert.Equal("User: NoAes", info.ToString());
    }

    private static DirectoryObject Account(int uac, int? types, DateTimeOffset? passwordSet, bool pwdLastSetZero = false)
    {
        var attributes = new List<AttributeValues>
        {
            new(Attr.ObjectClass, ["top", "person", "organizationalPerson", "user"]),
            new(Attr.SamAccountName, ["jan.kowalski"]),
            new(Attr.UserAccountControl, [uac.ToString(CultureInfo.InvariantCulture)]),
        };
        if (types is { } value)
        {
            attributes.Add(new AttributeValues(Attr.SupportedEncryptionTypes, [value.ToString(CultureInfo.InvariantCulture)]));
        }

        if (passwordSet is { } set)
        {
            attributes.Add(new AttributeValues(Attr.PwdLastSet, [AdConvert.ToFileTime(set).ToString(CultureInfo.InvariantCulture)]));
        }
        else if (pwdLastSetZero)
        {
            attributes.Add(new AttributeValues(Attr.PwdLastSet, ["0"]));
        }

        return new DirectoryObject("CN=Jan Kowalski,DC=contoso,DC=test", attributes);
    }
}
