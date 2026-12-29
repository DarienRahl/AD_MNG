using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Csv;
using AdMng.Core.MailAddresses;
using AdMng.Testing;
using static AdMng.Core.Tests.MailAddresses.MailTestBed;

namespace AdMng.Core.Tests.MailAddresses;

/// <summary>
/// The sheet and CSV planners run the address checks when <see cref="PlanningOptions.CheckMailAddresses"/> is on and are
/// unchanged when it is off (docs/dev/p3-exchange-attributes.md 4, 6).
/// </summary>
public sealed class RecipientAttributePlannerTests
{
    private static readonly PlanningOptions Checks = new() { CheckMailAddresses = true };

    private readonly MailTestBed _bed = new(() => FakeSchema.CreateForExchangeRecipients());

    private SampleCompany Company => _bed.Company;

    private string Jan => Company.JanKowalski;

    private string Lukasz => Company.LukaszWisniewski;

    private Task<ChangePlan> SheetAsync(PlanningOptions? options, params (string Dn, string Attribute, string? Value)[] cells)
    {
        var objects = cells
            .GroupBy(c => c.Dn)
            .Select((g, i) => new SheetObjectEdit(
                _bed.Session.Snapshot(g.Key)!.ObjectGuid!.Value,
                g.Key,
                i + 1,
                [.. g.Select(c => new SheetCellEdit(c.Attribute, _bed.Session.GetValues(g.Key, c.Attribute).SingleOrDefault(), c.Value))]))
            .ToList();
        return new SheetPlanner(TimeProvider.System).PlanAsync(
            _bed.Session, new SheetPlanRequest(objects) { Title = "Arkusz" }, options, null, Ct);
    }

    private Task<ChangePlan> CsvAsync(PlanningOptions? options, string text, params (string Column, string Attribute)[] columns) =>
        new CsvImportPlanner(TimeProvider.System).PlanAsync(
            _bed.Session,
            new CsvCodec().Read(new StringReader(text)),
            new CsvImportMapping
            {
                KeyColumn = "login",
                KeyAttribute = Attr.SamAccountName,
                Columns = columns.ToDictionary(c => c.Column, c => c.Attribute),
            },
            options,
            null,
            Ct);

    // ------------------------------------------------------------------ the sheet

    [Fact]
    public async Task TheSheet_WithTheChecksStopsATakenAlias()
    {
        _bed.Session.SetValues(Lukasz, Attr.MailNickname, "lw");

        var plan = await SheetAsync(Checks, (Jan, Attr.MailNickname, "LW"));

        var jan = Assert.Single(plan.Objects);
        Assert.Equal(["LW", "Łukasz Wiśniewski"], Issue(jan, MailIssueCodes.NicknameInUse).Arguments);
        Assert.Equal(0, plan.ExecutableCount);
    }

    [Fact]
    public async Task TheSheet_WithTheChecksStopsOneAliasOrAddressForTwoRows()
    {
        var plan = await SheetAsync(Checks,
            (Jan, Attr.MailNickname, "kontakt"), (Jan, Attr.TargetAddress, "SMTP:k@partner.test"),
            (Lukasz, Attr.MailNickname, "Kontakt"), (Lukasz, Attr.TargetAddress, "SMTP:K@partner.test"));

        Assert.All(plan.Objects, o =>
        {
            Assert.True(Has(o, MailIssueCodes.NicknameInBatch));
            Assert.True(Has(o, MailIssueCodes.AddressInBatch));
            Assert.True(o.HasErrors);
        });
    }

    [Fact]
    public async Task TheSheet_WithTheChecksSaysATakenMailOnce()
    {
        var plan = await SheetAsync(Checks, (Jan, Attr.Mail, "lukasz.wisniewski@contoso.test"));

        var jan = Assert.Single(plan.Objects);
        Assert.True(Has(jan, MailIssueCodes.AddressInUse));
        Assert.False(Has(jan, IssueCodes.Duplicate));
    }

    [Fact]
    public async Task TheSheet_WithTheChecksStillChecksTheLogonName()
    {
        var plan = await SheetAsync(Checks, (Jan, Attr.SamAccountName, "lukasz.wisniewski"), (Jan, Attr.MailNickname, "jk"));

        Assert.Equal(Attr.SamAccountName, Issue(Assert.Single(plan.Objects), IssueCodes.Duplicate).Attribute);
    }

    [Fact]
    public async Task TheSheet_ReadsTheMailAttributesWithTheChecksOnly()
    {
        _bed.Session.SetValues(Lukasz, Attr.MailNickname, "lw");
        _bed.Session.SetValues(Jan, MailAddressRules.HomeMailboxDatabaseAttribute, "CN=DB1,DC=contoso,DC=test");
        _bed.Session.ClearOperations();

        var off = await SheetAsync(null, (Jan, Attr.MailNickname, "lw"), (Jan, Attr.TargetAddress, "jan@partner.test"));

        Assert.False(Assert.Single(off.Objects).HasErrors);
        Assert.Empty(MailCodes(off.Objects[0]));
        Assert.DoesNotContain(_bed.Session.Operations, o =>
            o.Search?.Attributes.Contains(MailAddressRules.HomeMailboxDatabaseAttribute) == true);

        var on = await SheetAsync(Checks, (Jan, Attr.TargetAddress, "SMTP:jan@partner.test"));

        Assert.True(Has(Assert.Single(on.Objects), MailIssueCodes.TargetAddressOnMailbox));
    }

    // ------------------------------------------------------------------ CSV import

    [Fact]
    public async Task CsvImport_WithTheChecksStopsATakenAliasAndTargetAddress()
    {
        _bed.Session.SetValues(Lukasz, Attr.MailNickname, "lw");
        _bed.Builder.AddContact("Jan", "Partner", Company.ItOu,
            new Dictionary<string, object?> { [Attr.TargetAddress] = "SMTP:jan@partner.test" });

        var plan = await CsvAsync(Checks,
            "login;alias;adres\njan.kowalski;lw;SMTP:jan@partner.test\n",
            ("alias", Attr.MailNickname), ("adres", Attr.TargetAddress));

        var jan = Assert.Single(plan.Objects);
        Assert.Equal(["lw", "Łukasz Wiśniewski"], Issue(jan, MailIssueCodes.NicknameInUse).Arguments);
        Assert.Equal(["jan@partner.test", "Jan Partner"], Issue(jan, MailIssueCodes.AddressInUse).Arguments);
        Assert.Equal(0, plan.ExecutableCount);
    }

    [Fact]
    public async Task CsvImport_WithTheChecksStopsOneAddressForTwoRowsAndTwoPrimaries()
    {
        var plan = await CsvAsync(Checks,
            "login;adresy\njan.kowalski;SMTP:a@contoso.test|smtp:k@contoso.test\n"
            + "lukasz.wisniewski;SMTP:K@contoso.test|SMTP:b@contoso.test\n",
            ("adresy", Attr.ProxyAddresses));

        Assert.True(Has(plan.Objects[0], MailIssueCodes.AddressInBatch));
        Assert.False(Has(plan.Objects[0], MailIssueCodes.PrimaryCount));
        Assert.True(Has(plan.Objects[1], MailIssueCodes.AddressInBatch));
        Assert.True(Has(plan.Objects[1], MailIssueCodes.PrimaryCount));
    }

    [Fact]
    public async Task CsvImport_WithoutTheChecksIsAsBefore()
    {
        _bed.Session.SetValues(Lukasz, Attr.MailNickname, "lw");
        _bed.Session.ClearOperations();

        var plan = await CsvAsync(null,
            "login;alias;poczta\njan.kowalski;lw;lukasz.wisniewski@contoso.test\n",
            ("alias", Attr.MailNickname), ("poczta", Attr.Mail));

        var jan = Assert.Single(plan.Objects);
        Assert.Empty(MailCodes(jan));
        // The domain-only check of mail stays.
        Assert.True(Has(jan, IssueCodes.Duplicate));
        Assert.DoesNotContain(_bed.Session.Operations, o => o.Search?.Filter.Contains("mailNickname", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task CsvImport_WithoutTheUniquenessCheck_SearchesNothing()
    {
        _bed.Session.SetValues(Lukasz, Attr.MailNickname, "lw");
        _bed.Session.ClearOperations();

        var plan = await CsvAsync(new PlanningOptions { CheckMailAddresses = true, CheckUniqueness = false },
            "login;alias\njan.kowalski;lw\n", ("alias", Attr.MailNickname));

        Assert.Empty(MailCodes(Assert.Single(plan.Objects)));
        Assert.DoesNotContain(_bed.Session.Operations, o => o.Search?.Filter.Contains("mailNickname", StringComparison.Ordinal) == true);
    }
}
