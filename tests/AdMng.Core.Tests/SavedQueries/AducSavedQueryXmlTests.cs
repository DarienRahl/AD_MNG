using System.Text;
using AdMng.Core.Directory;
using AdMng.Core.SavedQueries;

namespace AdMng.Core.Tests.SavedQueries;

public sealed class AducSavedQueryXmlTests
{
    private const string Filter = "(&(objectCategory=person)(userAccountControl:1.2.840.113556.1.4.803:=2))";
    private const string Domain = "{domain}";

    [Fact]
    public void Read_TheExampleOfTheDesignNote()
    {
        var import = Read(
            """
            <?xml version="1.0" encoding="utf-8"?>
            <FOLDER>
              <NAME>Konta</NAME>
              <QUERY>
                <NAME>Wyłączone konta</NAME>
                <DESCRIPTION>Konta do przeglądu</DESCRIPTION>
                <DN>OU=Firma,DC=contoso,DC=test</DN>
                <SCOPE>subtree</SCOPE>
                <LDAPQUERY>(&amp;(objectCategory=person)(userAccountControl:1.2.840.113556.1.4.803:=2))</LDAPQUERY>
              </QUERY>
            </FOLDER>
            """);

        Assert.Equal("Konta", import.Root.Name);
        Assert.Empty(import.Root.Folders);
        Assert.Empty(import.Rejected);
        Assert.Equal(1, import.QueryCount);
        var query = Assert.Single(import.Root.Queries);
        Assert.Equal(
            new SavedQueryDefinition("Wyłączone konta", "Konta do przeglądu", "OU=Firma,DC=contoso,DC=test", SearchScope.Subtree, Filter),
            query);
    }

    [Fact]
    public void Read_ASingleQueryRoot()
    {
        var import = Read("<QUERY><NAME>Grupy</NAME><LDAPQUERY>(objectClass=group)</LDAPQUERY></QUERY>");

        Assert.Equal(string.Empty, import.Root.Name);
        var query = Assert.Single(import.Root.Queries);
        Assert.Equal(("Grupy", Domain, SearchScope.Subtree, "(objectClass=group)"), (query.Name, query.BaseDn, query.Scope, query.Filter));
        Assert.Null(query.Description);
    }

    [Fact]
    public void Read_NamesByLocalNameWhateverTheCaseAndNamespace()
    {
        var import = Read(
            """
            <x:queries xmlns:x="urn:contoso.test" Name="Zapisane">
              <x:Folder name="Komputery">
                <x:Query name="Stacje"><x:LdapFilter>objectCategory=computer</x:LdapFilter></x:Query>
              </x:Folder>
            </x:queries>
            """);

        Assert.Equal("Zapisane", import.Root.Name);
        var folder = Assert.Single(import.Root.Folders);
        Assert.Equal("Komputery", folder.Name);
        var query = Assert.Single(folder.Queries);
        Assert.Equal("Stacje", query.Name);
        Assert.Equal("(objectCategory=computer)", query.Filter);
    }

    [Theory]
    [InlineData("LDAPQUERY")]
    [InlineData("LDAPFILTER")]
    [InlineData("FILTER")]
    [InlineData("QUERYSTRING")]
    public void Read_AnyElementWithADirectFilterChild(string element)
    {
        var import = Read($"<root><Entry><Name>Grupy</Name><{element}>(objectClass=group)</{element}></Entry></root>");

        Assert.Equal("(objectClass=group)", Assert.Single(import.Root.Queries).Filter);
    }

    [Fact]
    public void Read_PrefersTheNamedFilterOverAnotherOne()
    {
        var import = Read("<QUERY><NAME>n</NAME><FILTER>(cn=a)</FILTER><LDAPQUERY>(cn=b)</LDAPQUERY></QUERY>");

        Assert.Equal("(cn=b)", Assert.Single(import.Root.Queries).Filter);
    }

    [Fact]
    public void Read_FindsTheValuesInsideAQueryWithOtherNames()
    {
        var import = Read(
            """
            <root><QUERY>
              <NAME>Konta</NAME>
              <DESCRIPTION>(dla audytu = tak)</DESCRIPTION>
              <data>
                <where>CN=Users,DC=contoso,DC=test</where>
                <what>(objectClass=user)</what>
              </data>
              <SUBCONTAINERS>false</SUBCONTAINERS>
            </QUERY></root>
            """);

        var query = Assert.Single(import.Root.Queries);
        Assert.Equal("(objectClass=user)", query.Filter);
        Assert.Equal("CN=Users,DC=contoso,DC=test", query.BaseDn);
        Assert.Equal(SearchScope.OneLevel, query.Scope);
        Assert.Equal("(dla audytu = tak)", query.Description);
    }

    [Fact]
    public void Read_DoesNotTakeAFilterFromADescriptionOrFromFourLevelsDown()
    {
        var import = Read(
            """
            <root>
              <QUERY><NAME>Opis</NAME><DESCRIPTION>(a=b)</DESCRIPTION></QUERY>
              <QUERY><NAME>Głęboko</NAME><a><b><c><LDAPQUERY>(cn=a)</LDAPQUERY></c></b></a></QUERY>
              <QUERY><NAME>Trzy</NAME><a><b><LDAPQUERY>(cn=a)</LDAPQUERY></b></a></QUERY>
            </root>
            """);

        Assert.Equal("Trzy", Assert.Single(import.Root.Queries).Name);
        Assert.Equal(
            [new("Opis", SavedQueryRejectionReason.NoFilter), new SavedQueryRejection("Głęboko", SavedQueryRejectionReason.NoFilter)],
            import.Rejected);
    }

    [Theory]
    [InlineData("<SCOPE>onelevel</SCOPE>", SearchScope.OneLevel)]
    [InlineData("<SCOPE>ONE</SCOPE>", SearchScope.OneLevel)]
    [InlineData("<SCOPE>1</SCOPE>", SearchScope.OneLevel)]
    [InlineData("<SUBCONTAINERS>0</SUBCONTAINERS>", SearchScope.OneLevel)]
    [InlineData("<SUBCONTAINERS>False</SUBCONTAINERS>", SearchScope.OneLevel)]
    [InlineData("<SUBCONTAINERS>true</SUBCONTAINERS>", SearchScope.Subtree)]
    [InlineData("<SCOPE>subtree</SCOPE>", SearchScope.Subtree)]
    [InlineData("<SCOPE>2</SCOPE>", SearchScope.Subtree)]
    [InlineData("", SearchScope.Subtree)]
    public void Read_Scope(string element, SearchScope expected)
    {
        var import = Read($"<QUERY><NAME>n</NAME>{element}<LDAPQUERY>(cn=a)</LDAPQUERY></QUERY>");

        Assert.Equal(expected, Assert.Single(import.Root.Queries).Scope);
    }

    [Theory]
    [InlineData("DN")]
    [InlineData("DNBASE")]
    [InlineData("BASEDN")]
    [InlineData("ROOT")]
    public void Read_Base(string element)
    {
        var import = Read($"<QUERY><{element}> OU=Łódź,DC=contoso,DC=test </{element}><LDAPQUERY>(cn=a)</LDAPQUERY></QUERY>");

        Assert.Equal("OU=Łódź,DC=contoso,DC=test", Assert.Single(import.Root.Queries).BaseDn);
    }

    [Fact]
    public void Read_AnEmptyBaseIsTheWholeDomain()
    {
        var import = Read("<QUERY><DN/><LDAPQUERY>(cn=a)</LDAPQUERY></QUERY>");

        Assert.Equal(Domain, Assert.Single(import.Root.Queries).BaseDn);
    }

    [Fact]
    public void Read_NumbersQueriesWithoutANameByTheirPlaceInTheFile()
    {
        const string xml =
            """
            <FOLDER>
              <QUERY><NAME>Pierwsze</NAME><LDAPQUERY>(cn=a)</LDAPQUERY></QUERY>
              <QUERY><LDAPQUERY>(cn=b)</LDAPQUERY></QUERY>
              <QUERY><NAME> </NAME></QUERY>
            </FOLDER>
            """;

        var import = Read(xml);
        Assert.Equal(["Pierwsze", "#2"], import.Root.Queries.Select(q => q.Name));
        Assert.Equal("#3", Assert.Single(import.Rejected).Name);

        var named = AducSavedQueryXml.Read(Utf8(xml), n => $"Zapytanie {n}");
        Assert.Equal(["Pierwsze", "Zapytanie 2"], named.Root.Queries.Select(q => q.Name));
    }

    [Fact]
    public void Read_WalksThroughOtherElementsAndMergesFoldersOfOneName()
    {
        var import = Read(
            """
            <console>
              <list>
                <FOLDER><NAME>Konta</NAME><QUERY><NAME>a</NAME><LDAPQUERY>(cn=a)</LDAPQUERY></QUERY></FOLDER>
                <FOLDER><NAME>konta</NAME>
                  <QUERY><NAME>b</NAME><LDAPQUERY>(cn=b)</LDAPQUERY></QUERY>
                  <FOLDER><NAME>Puste</NAME></FOLDER>
                </FOLDER>
                <FOLDER><QUERY><NAME>c</NAME><LDAPQUERY>(cn=c)</LDAPQUERY></QUERY></FOLDER>
                <group><NAME>Pominięte</NAME><item/></group>
                <group><NAME>Grupa</NAME><QUERY><NAME>d</NAME><LDAPQUERY>(cn=d)</LDAPQUERY></QUERY></group>
              </list>
            </console>
            """);

        Assert.Equal(string.Empty, import.Root.Name);
        Assert.Equal(["c"], import.Root.Queries.Select(q => q.Name));
        Assert.Equal(["Konta", "Grupa"], import.Root.Folders.Select(f => f.Name));
        var accounts = import.Root.Folders[0];
        Assert.Equal(["a", "b"], accounts.Queries.Select(q => q.Name));
        Assert.Equal("Puste", Assert.Single(accounts.Folders).Name);
        Assert.Equal(4, import.QueryCount);
    }

    [Fact]
    public void Read_AFolderWithAFilterChildKeepsItsQueries()
    {
        var import = Read(
            """
            <root><FOLDER><NAME>A</NAME><FILTER>(cn=x)</FILTER>
              <QUERY><NAME>q</NAME><LDAPQUERY>(cn=a)</LDAPQUERY></QUERY>
            </FOLDER></root>
            """);

        var folder = Assert.Single(import.Root.Folders);
        Assert.Equal("q", Assert.Single(folder.Queries).Name);
    }

    [Theory]
    [InlineData("<QUERY><NAME>n</NAME></QUERY>", SavedQueryRejectionReason.NoFilter)]
    [InlineData("<QUERY><NAME>n</NAME><LDAPQUERY/></QUERY>", SavedQueryRejectionReason.NoFilter)]
    [InlineData("<QUERY><NAME>n</NAME><LDAPQUERY>(&amp;(cn=a)</LDAPQUERY></QUERY>", SavedQueryRejectionReason.BadFilter)]
    [InlineData("<QUERY><NAME>n</NAME><LDAPQUERY>(cn=a)(cn=b)</LDAPQUERY></QUERY>", SavedQueryRejectionReason.BadFilter)]
    [InlineData("<QUERY><NAME>n</NAME><FILTER>Users</FILTER></QUERY>", SavedQueryRejectionReason.BadFilter)]
    [InlineData("<QUERY><NAME>n</NAME><LDAPQUERY>(cn=a&#x0;)</LDAPQUERY></QUERY>", SavedQueryRejectionReason.BadFilter)]
    [InlineData("<QUERY><NAME>n</NAME><DN>Firma</DN><LDAPQUERY>(cn=a)</LDAPQUERY></QUERY>", SavedQueryRejectionReason.BadBaseDn)]
    [InlineData("<QUERY><NAME>n</NAME><DN>LDAP://DC=contoso,DC=test</DN><LDAPQUERY>(cn=a)</LDAPQUERY></QUERY>", SavedQueryRejectionReason.BadBaseDn)]
    [InlineData("<QUERY><NAME>n</NAME><DN>OU=a&#x1;,DC=contoso,DC=test</DN><LDAPQUERY>(cn=a)</LDAPQUERY></QUERY>", SavedQueryRejectionReason.BadBaseDn)]
    public void Read_RejectsAQueryThatCannotBeUsed(string query, SavedQueryRejectionReason reason)
    {
        var import = Read($"<FOLDER>{query}</FOLDER>");

        Assert.Equal(new SavedQueryRejection("n", reason), Assert.Single(import.Rejected));
        Assert.Empty(import.Root.Queries);
        Assert.Equal(0, import.QueryCount);
    }

    [Fact]
    public void Read_RejectsAFilterThatIsTooLong()
    {
        var longest = "(cn=" + new string('a', AducSavedQueryXml.MaxFilterLength - 5) + ")";

        Assert.Equal(1, Read($"<QUERY><LDAPQUERY>{longest}</LDAPQUERY></QUERY>").QueryCount);
        var import = Read($"<QUERY><LDAPQUERY>(cn=a{longest[4..]}</LDAPQUERY></QUERY>");
        Assert.Equal(SavedQueryRejectionReason.FilterTooLong, Assert.Single(import.Rejected).Reason);
    }

    [Fact]
    public void Read_CutsLongNamesAndDescriptions()
    {
        var import = Read(
            $"<QUERY><NAME>{new string('n', 300)}</NAME><DESCRIPTION>{new string('d', 2000)}</DESCRIPTION>"
            + "<LDAPQUERY>(cn=a)</LDAPQUERY></QUERY>");

        var query = Assert.Single(import.Root.Queries);
        Assert.Equal(SavedQueryFolders.MaxNameLength, query.Name.Length);
        Assert.Equal(AducSavedQueryXml.MaxDescriptionLength, query.Description!.Length);
    }

    [Theory]
    [InlineData("utf-16")]
    [InlineData("utf-16BE")]
    [InlineData("utf-8")]
    public void Read_TheEncodingOfTheByteOrderMark(string name)
    {
        var encoding = Encoding.GetEncoding(name);
        var xml = $"<?xml version=\"1.0\" encoding=\"{name}\"?><QUERY><NAME>Zażółć</NAME><LDAPQUERY>(cn=gęś)</LDAPQUERY></QUERY>";

        var import = AducSavedQueryXml.Read([.. encoding.GetPreamble(), .. encoding.GetBytes(xml)]);

        var query = Assert.Single(import.Root.Queries);
        Assert.Equal(("Zażółć", "(cn=gęś)"), (query.Name, query.Filter));
    }

    [Theory]
    [InlineData("")]
    [InlineData("to nie jest XML")]
    [InlineData("<FOLDER><QUERY><NAME>a</NAME><LDAPQUERY>(cn=a)</LDAPQUERY>")]
    [InlineData("<FOLDER/><FOLDER/>")]
    [InlineData("<!DOCTYPE FOLDER><FOLDER/>")]
    [InlineData("<!DOCTYPE x [<!ENTITY a SYSTEM \"file:///etc/passwd\">]><QUERY><LDAPQUERY>(cn=&a;)</LDAPQUERY></QUERY>")]
    [InlineData("<?xml version=\"1.0\" encoding=\"nie-ma-takiego\"?><FOLDER/>")]
    public void Read_WhatIsNotReadableXml(string xml) => AssertProblem(SavedQueryFileProblem.NotXml, Utf8(xml));

    [Fact]
    public void Read_AnEntityBombFails()
    {
        var bomb = new StringBuilder("<?xml version=\"1.0\"?><!DOCTYPE lolz [<!ENTITY a0 \"ha\">");
        for (var i = 1; i < 10; i++)
        {
            bomb.Append($"<!ENTITY a{i} \"{string.Concat(Enumerable.Repeat($"&a{i - 1};", 10))}\">");
        }

        bomb.Append("]><QUERY><NAME>&a9;</NAME><LDAPQUERY>(cn=a)</LDAPQUERY></QUERY>");

        AssertProblem(SavedQueryFileProblem.NotXml, Utf8(bomb.ToString()));
    }

    [Fact]
    public void Read_BytesThatAreNotTheDeclaredEncoding()
    {
        // "ąę" in a single byte code page, in a file that says nothing (so it must be UTF-8).
        byte[] bytes = [.. Utf8("<QUERY><NAME>"), 0xB9, 0xEA, .. Utf8("</NAME><LDAPQUERY>(cn=a)</LDAPQUERY></QUERY>")];

        AssertProblem(SavedQueryFileProblem.NotXml, bytes);
    }

    [Fact]
    public void Read_NestedTooDeeply()
    {
        var xml = string.Concat(Enumerable.Repeat("<a>", 100)) + string.Concat(Enumerable.Repeat("</a>", 100));

        AssertProblem(SavedQueryFileProblem.NotXml, Utf8(xml));
    }

    [Fact]
    public void Read_LargerThanTheLimit()
    {
        var bytes = Utf8("<FOLDER/>".PadRight(AducSavedQueryXml.MaxFileBytes + 1));

        AssertProblem(SavedQueryFileProblem.TooLarge, bytes);
        AssertProblem(SavedQueryFileProblem.NoQuery, bytes[..AducSavedQueryXml.MaxFileBytes]);
    }

    [Theory]
    [InlineData("<FOLDER/>")]
    [InlineData("<FOLDER><NAME>A</NAME><FOLDER><NAME>B</NAME></FOLDER></FOLDER>")]
    [InlineData("<html><body><p>Zapytania</p></body></html>")]
    [InlineData("<QUERY>(cn=a)</QUERY>")]
    public void Read_NoQuery(string xml) => AssertProblem(SavedQueryFileProblem.NoQuery, Utf8(xml));

    [Fact]
    public void Read_TooManyQueries()
    {
        static string File(int count) =>
            "<FOLDER>" + string.Concat(Enumerable.Repeat("<QUERY><LDAPQUERY>(cn=a)</LDAPQUERY></QUERY>", count)) + "</FOLDER>";

        Assert.Equal(AducSavedQueryXml.MaxQueries, Read(File(AducSavedQueryXml.MaxQueries)).QueryCount);
        AssertProblem(SavedQueryFileProblem.TooMany, Utf8(File(AducSavedQueryXml.MaxQueries + 1)));
    }

    [Fact]
    public void Read_TooManyFolders()
    {
        static string File(int count) =>
            "<FOLDER><QUERY><LDAPQUERY>(cn=a)</LDAPQUERY></QUERY>"
            + string.Concat(Enumerable.Range(0, count).Select(i => $"<FOLDER><NAME>{i}</NAME></FOLDER>"))
            + "</FOLDER>";

        Assert.Equal(SavedQueryFolders.MaxFolders, Read(File(SavedQueryFolders.MaxFolders)).Root.Folders.Count);
        AssertProblem(SavedQueryFileProblem.TooMany, Utf8(File(SavedQueryFolders.MaxFolders + 1)));
    }

    [Fact]
    public void Read_ProblemsCarryNoTextOfTheFile()
    {
        var error = Assert.Throws<SavedQueryFileException>(() => Read("<FOLDER><TajnaNazwa></FOLDER>"));

        Assert.Null(error.InnerException);
        Assert.DoesNotContain("TajnaNazwa", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Read_DamagedFilesEndInTheFilesOwnException()
    {
        var good = AducSavedQueryXml.Write(SampleTree());
        var random = new Random(4);
        for (var i = 0; i < 3000; i++)
        {
            var bytes = (byte[])good.Clone();
            for (var change = random.Next(1, 6); change > 0; change--)
            {
                bytes[random.Next(bytes.Length)] = (byte)random.Next(256);
            }

            if (i % 3 == 0)
            {
                bytes = bytes[..random.Next(bytes.Length)];
            }

            try
            {
                AducSavedQueryXml.Read(bytes);
            }
            catch (SavedQueryFileException)
            {
                // The only failure a file may cause.
            }
        }
    }

    [Fact]
    public void WriteThenRead_GivesTheSameTree()
    {
        var tree = SampleTree();

        var bytes = AducSavedQueryXml.Write(tree);
        var import = AducSavedQueryXml.Read(bytes);

        Assert.Empty(import.Rejected);
        Assert.Equal(4, import.QueryCount);
        AssertSame(tree, import.Root);
    }

    [Fact]
    public void Write_IsUtf8XmlWithTheElementsOfTheDesignNote()
    {
        var bytes = AducSavedQueryXml.Write(new SavedQueryBranch(
            "Konta",
            [],
            [new("Wyłączone konta", "Konta do przeglądu", "OU=Firma,DC=contoso,DC=test", SearchScope.Subtree, Filter)]));

        Assert.Equal((byte)'<', bytes[0]);
        var expected =
            """
            <?xml version="1.0" encoding="utf-8"?>
            <FOLDER>
              <NAME>Konta</NAME>
              <QUERY>
                <NAME>Wyłączone konta</NAME>
                <DESCRIPTION>Konta do przeglądu</DESCRIPTION>
                <DN>OU=Firma,DC=contoso,DC=test</DN>
                <SCOPE>subtree</SCOPE>
                <LDAPQUERY>(&amp;(objectCategory=person)(userAccountControl:1.2.840.113556.1.4.803:=2))</LDAPQUERY>
              </QUERY>
            </FOLDER>
            """;
        Assert.Equal(expected.ReplaceLineEndings("\r\n"), Encoding.UTF8.GetString(bytes));
    }

    [Fact]
    public void Write_OneQueryWithoutAFolderNameIsAQueryRoot()
    {
        var branch = new SavedQueryBranch(string.Empty, [], [new("q", null, Domain, SearchScope.OneLevel, "cn=a")]);

        var bytes = AducSavedQueryXml.Write(branch);

        var text = Encoding.UTF8.GetString(bytes);
        Assert.Contains("\r\n<QUERY>", text, StringComparison.Ordinal);
        Assert.DoesNotContain("<DESCRIPTION", text, StringComparison.Ordinal);
        var query = Assert.Single(AducSavedQueryXml.Read(bytes).Root.Queries);
        Assert.Equal(("(cn=a)", SearchScope.OneLevel, Domain), (query.Filter, query.Scope, query.BaseDn));
    }

    [Fact]
    public void Write_SeveralQueriesWithoutAFolderNameShareAFolderRoot()
    {
        var branch = new SavedQueryBranch(
            string.Empty,
            [],
            [new("a", null, Domain, SearchScope.Subtree, "(cn=a)"), new("b", null, Domain, SearchScope.Subtree, "(cn=b)")]);

        var import = AducSavedQueryXml.Read(AducSavedQueryXml.Write(branch));

        AssertSame(branch, import.Root);
    }

    [Fact]
    public void Write_NeverFailsOnCharactersXmlCannotHold()
    {
        var branch = new SavedQueryBranch(
            "Fol\u0001der",
            [],
            [new("q\uFFFF", "o\u0000pis\uD800", "OU=a\u0001,DC=contoso,DC=test", SearchScope.Subtree, "(cn=a\u0002b\U0001F4C1)")]);

        var import = AducSavedQueryXml.Read(AducSavedQueryXml.Write(branch));

        Assert.Equal("Folder", import.Root.Name);
        var query = Assert.Single(import.Root.Queries);
        Assert.Equal("q", query.Name);
        Assert.Equal("opis", query.Description);
        // In a filter and in a DN the escape means the same character.
        Assert.Equal("(cn=a\\02b\U0001F4C1)", query.Filter);
        Assert.Equal("OU=a\\01,DC=contoso,DC=test", query.BaseDn);
    }

    [Fact]
    public void Flatten_MovesDeeperQueriesIntoTheLastAllowedLevel()
    {
        var tree = SampleTree();

        var one = tree.Flatten(1);
        var folder = one.Folders[0];
        Assert.Empty(folder.Folders);
        Assert.Equal(["Zablokowane", "Stare"], folder.Queries.Select(q => q.Name));

        var none = tree.Flatten(0);
        Assert.Empty(none.Folders);
        Assert.Equal(["Wszystko", "Zablokowane", "Stare", "Grupy <&> \"cudzysłów\""], none.Queries.Select(q => q.Name));

        AssertSame(tree, tree.Flatten(SavedQueryFolders.MaxDepth));
    }

    private static SavedQueryBranch SampleTree() => new(
        "Zapisane zapytania",
        [
            new(
                "Konta",
                [new("Stare", [], [new("Stare", null, Domain, SearchScope.OneLevel, "(&(cn=*)(!(lastLogonTimestamp>=1)))")])],
                [new("Zablokowane", "Pierwsza linia\nDruga linia\t(tabulator)", "OU=Księgowość\\, płace,DC=contoso,DC=test", SearchScope.Subtree, "(lockoutTime>=1)")]),
            new("Puste", [], []),
            new(
                "Grupy",
                [],
                [new("Grupy <&> \"cudzysłów\"", null, "CN=Users," + Domain, SearchScope.Subtree, "(|(cn=a\\2a)\r\n  (cn=]]>))")]),
        ],
        [new("Wszystko", "Zażółć gęślą jaźń", Domain, SearchScope.Subtree, "(objectClass=*)")]);

    private static void AssertSame(SavedQueryBranch expected, SavedQueryBranch actual)
    {
        Assert.Equal(expected.Name, actual.Name);
        Assert.Equal(expected.Queries, actual.Queries);
        Assert.Equal(expected.Folders.Select(f => f.Name), actual.Folders.Select(f => f.Name));
        foreach (var (e, a) in expected.Folders.Zip(actual.Folders))
        {
            AssertSame(e, a);
        }
    }

    private static void AssertProblem(SavedQueryFileProblem expected, byte[] bytes) =>
        Assert.Equal(expected, Assert.Throws<SavedQueryFileException>(() => AducSavedQueryXml.Read(bytes)).Problem);

    private static SavedQueryImport Read(string xml) => AducSavedQueryXml.Read(Utf8(xml));

    private static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);
}
