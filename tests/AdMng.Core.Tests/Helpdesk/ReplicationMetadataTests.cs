using AdMng.Core.ActiveDirectory;
using AdMng.Core.Helpdesk;
using AdMng.Testing;

namespace AdMng.Core.Tests.Helpdesk;

/// <summary>Parsers of the replication metadata XML of attributes and linked values (p5-helpdesk.md 2, History).</summary>
public class ReplicationMetadataTests
{
    private const string Dsa = "CN=NTDS Settings,CN=DC02,CN=Servers,CN=Kraków,CN=Sites,CN=Configuration,DC=contoso,DC=test";
    private const string Member = "CN=Łukasz Wiśniewski,OU=IT,DC=contoso,DC=test";
    private static readonly Guid Invocation = new("2f0f0f0f-1111-2222-3333-444455556666");
    private static readonly DateTimeOffset Changed = new(2026, 11, 3, 7, 34, 1, TimeSpan.Zero);

    private static string AttributeValue(string attribute, string? invocation) =>
        "<DS_REPL_ATTR_META_DATA>\n"
        + $"\t<pszAttributeName>{attribute}</pszAttributeName>\n"
        + "\t<dwVersion>3</dwVersion>\n"
        + "\t<ftimeLastOriginatingChange>2026-11-03T07:34:01Z</ftimeLastOriginatingChange>\n"
        + (invocation is null ? string.Empty : $"\t<uuidLastOriginatingDsaInvocationID>{invocation}</uuidLastOriginatingDsaInvocationID>\n")
        + $"\t<pszLastOriginatingDsaDN>{Dsa}</pszLastOriginatingDsaDN>\n"
        + "</DS_REPL_ATTR_META_DATA>\n\0";

    [Fact]
    public void ParseAll_KeepsTheOrder_CountsTheBrokenValues_AndReadsTheInvocationId()
    {
        var entries = AttributeReplicationMetadata.ParseAll(
            [AttributeValue("title", Invocation.ToString("D")), "not xml", AttributeValue("department", null), string.Empty],
            out var rejected);

        Assert.Equal(["title", "department"], entries.Select(e => e.AttributeName));
        Assert.Equal(2, rejected);
        Assert.Equal(Invocation, entries[0].InvocationId);
        Assert.Null(entries[1].InvocationId);
        Assert.Equal(Changed, entries[0].LastOriginatingChange);
    }

    [Fact]
    public void TryParse_AnAllZeroInvocationId_IsUnknown()
    {
        Assert.True(AttributeReplicationMetadata.TryParse(AttributeValue("title", Guid.Empty.ToString("D")), out var entry));

        Assert.Null(entry!.InvocationId);
    }

    [Fact]
    public void LinkValue_ReadsNameObjectVersionTimesAndOrigin()
    {
        var value = FakeDirectoryBuilder.LinkValueMetadataXml("member", Member, 2, Changed, Dsa, Invocation, created: Changed.AddDays(-30));

        Assert.True(LinkValueReplicationMetadata.TryParse(value, out var entry));

        Assert.Equal("member", entry!.AttributeName);
        Assert.Equal(Member, entry.ObjectDn);
        Assert.Equal(2, entry.Version);
        Assert.Equal(Changed, entry.LastOriginatingChange);
        Assert.Equal(Changed.AddDays(-30), entry.Created);
        Assert.Null(entry.Deleted);
        Assert.False(entry.IsRemoved);
        Assert.Equal(Dsa, entry.OriginatingDsaDn);
        Assert.Equal(Invocation, entry.InvocationId);
        Assert.Equal("member", entry.ToString());
    }

    [Fact]
    public void LinkValue_ARemovedValue_HasItsDeletionTime()
    {
        var value = FakeDirectoryBuilder.LinkValueMetadataXml("member", Member, 3, Changed, Dsa, deleted: Changed);

        Assert.True(LinkValueReplicationMetadata.TryParse(value, out var entry));

        Assert.True(entry!.IsRemoved);
        Assert.Equal(Changed, entry.Deleted);
        Assert.Equal("member (removed)", entry.ToString());
    }

    [Theory]
    [InlineData("CN=R&D Łódź,OU=Grupy,DC=contoso,DC=test")]
    [InlineData(@"CN=Dział \<sprzedaży\>,OU=Grupy,DC=contoso,DC=test")]
    [InlineData(@"CN=Kowalski\, Jan \\\<test\>,OU=Grupy,DC=contoso,DC=test")]
    [InlineData(@"CN=Ukośnik na końcu\\,OU=Grupy,DC=contoso,DC=test")]
    public void LinkValue_RepairsWhatWindowsDoesNotEscape(string dn)
    {
        Assert.True(LinkValueReplicationMetadata.TryParse(FakeDirectoryBuilder.LinkValueMetadataXml("member", dn, 1, Changed, Dsa), out var entry));

        Assert.Equal(dn, entry!.ObjectDn);
    }

    [Fact]
    public void LinkValue_TheBinaryDataOfADnBinaryValue_IsIgnored()
    {
        var value = FakeDirectoryBuilder.LinkValueMetadataXml("msDS-KeyCredentialLink", Member, 1, Changed, Dsa, data: new string('A', 100_000));

        Assert.True(LinkValueReplicationMetadata.TryParse(value, out var entry));

        Assert.Equal("msDS-KeyCredentialLink", entry!.AttributeName);
        Assert.DoesNotContain(new string('A', 20), entry.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("<DS_REPL_VALUE_META_DATA><pszAttributeName>member</pszAttributeName></DS_REPL_VALUE_META_DATA>")]
    [InlineData("<DS_REPL_VALUE_META_DATA><pszAttributeName>member</pszAttributeName>")]
    [InlineData("<!DOCTYPE x [<!ENTITY a 'b'>]><DS_REPL_VALUE_META_DATA><pszAttributeName>&a;</pszAttributeName></DS_REPL_VALUE_META_DATA>")]
    public void LinkValue_RejectsIncompleteAndMalformedValues(string? value)
    {
        Assert.False(LinkValueReplicationMetadata.TryParse(value, out var entry));
        Assert.Null(entry);
    }
}
