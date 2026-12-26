using AdMng.Core.ActiveDirectory;
using AdMng.Core.Extraction;
using AdMng.Testing;

namespace AdMng.Core.Tests.Extraction;

public sealed class ExtractionAttributesTests
{
    [Theory]
    [InlineData("mail", true)]
    [InlineData("MAIL", true)]
    [InlineData("objectGUID", true)]
    [InlineData("objectSid", true)]
    [InlineData("manager", true)]
    [InlineData("contosoNotatka", false)]
    [InlineData("unicodePwd", false)]
    [InlineData("thumbnailPhoto", false)]
    [InlineData("sIDHistory", false)]
    [InlineData("nTSecurityDescriptor", false)]
    [InlineData("nieznanyAtrybut", false)]
    [InlineData("1.2.840.113556.1.4.782", false)]
    [InlineData("+", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_readable_non_secret_non_binary_attributes_of_the_schema(string? name, bool expected)
    {
        Assert.Equal(expected, ExtractionAttributes.IsAvailable(name, ExtractionReaderTests.SchemaWithConfidentialNote()));
    }

    [Fact]
    public void Suggestions_follow_the_types_without_repetitions()
    {
        var schema = FakeSchema.Create();

        var users = ExtractionAttributes.Suggested(ExtractionObjectTypes.Users, schema);
        var both = ExtractionAttributes.Suggested(ExtractionObjectTypes.Users | ExtractionObjectTypes.Computers, schema);

        Assert.Contains(users, c => c.Attribute == Attr.Mail);
        Assert.Contains(users, c => c.Kind == ExtractionColumnKind.DomainLogon);
        Assert.DoesNotContain(users, c => c.Attribute == Attr.DnsHostName);
        Assert.Contains(both, c => c.Attribute == Attr.DnsHostName);
        Assert.Equal(both.Count, both.Distinct().Count());
        Assert.Equal(1, both.Count(c => c.Kind == ExtractionColumnKind.DomainLogon));
        Assert.Equal(1, both.Count(c => c.Attribute == Attr.SamAccountName));
        Assert.Equal([ExtractionColumnKind.DistinguishedName, ExtractionColumnKind.CanonicalPath], both.TakeLast(2).Select(c => c.Kind));
        Assert.All(both.Where(c => c.Kind == ExtractionColumnKind.Attribute), c => Assert.True(ExtractionAttributes.IsAvailable(c.Attribute, schema)));
        Assert.Empty(ExtractionAttributes.Suggested(ExtractionObjectTypes.None, schema));
    }

    [Fact]
    public void The_LDAP_names_of_the_columns()
    {
        Assert.Equal("mail", ExtractionColumn.Of(Attr.Mail).LdapName);
        Assert.Equal("domainLogon", new ExtractionColumn(ExtractionColumnKind.DomainLogon).LdapName);
        Assert.Equal("distinguishedName", new ExtractionColumn(ExtractionColumnKind.DistinguishedName).LdapName);
        Assert.Equal("canonicalName", new ExtractionColumn(ExtractionColumnKind.CanonicalPath).LdapName);
    }
}
