using System.Security.Cryptography;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Audit;
using AdMng.Core.Batch;
using AdMng.Core.Cards;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Directory.IntegrationTests.Infrastructure;

namespace AdMng.Directory.IntegrationTests.Integration;

/// <summary>
/// The card walk's Core against the Samba lab (docs/dev/phase3-card-assignment.md 5, unit 1): serialNumber written in
/// lower case, the assigned-card read, how the DC matches the attribute, and a value plan written, checked and undone.
/// Card values are random per run, so leftovers of other runs never match.
/// </summary>
public sealed class CardAssignmentLabTests(LabFixture lab)
{
    private static string RandomCard() => Convert.ToHexString(RandomNumberGenerator.GetBytes(4));

    /// <summary>A random 4-byte card whose hex has a letter, so its lower and upper case differ.</summary>
    private static string RandomCardWithLetter() => "A" + RandomCard()[1..];

    [Fact]
    public async Task ALowerCaseSerialNumber_IsFoundByTheAssignedCardRead_ThoughTheDcMatchesItCaseExactly()
    {
        LabSettings.RequireLab();
        var ct = TestContext.Current.CancellationToken;
        var ou = await lab.CreateOuAsync(TestNames.Unique("Karty"));
        var dn = await lab.CreateUserAsync(ou, "Jadwiga Łęcka");
        var card = RandomCardWithLetter();
        var lower = card.ToLowerInvariant();
        try
        {
            await lab.Admin.ModifyAsync(dn, [AttributeModification.Replace(Attr.SerialNumber, lower)], null, ct);
            Assert.Equal([lower], (await lab.Admin.GetAsync(dn, [Attr.SerialNumber], ct))!.GetStrings(Attr.SerialNumber));

            var index = await CardHolderIndex.ReadAsync(lab.Admin, Attr.SerialNumber, null, ct);
            var match = Assert.Single(index.Find(new CardUid(Convert.FromHexString(card))), m => DistinguishedName.AreEqual(m.Holder.DistinguishedName, dn));
            Assert.Equal((lower, "hex", "Jadwiga Łęcka"), (match.StoredValue, match.Reading, match.Holder.Name));

            // Recorded behaviour of the Samba lab: equality matching of serialNumber (PrintableString) is case-exact – the
            // upper-case filter does not find the lower-case value. Nothing in the walk or the planner depends on it: the
            // assigned-card read and the plan's check read every value with a presence filter and compare in memory.
            Assert.Single(await SearchAsync(ou, LdapFilter.Equal(Attr.SerialNumber, lower), ct));
            Assert.Empty(await SearchAsync(ou, LdapFilter.Equal(Attr.SerialNumber, card), ct));
        }
        finally
        {
            await lab.Admin.DeleteAsync(dn, subtree: false, CancellationToken.None);
        }
    }

    [Fact]
    public async Task AValuePlan_IsWritten_CheckedAgainstOtherHolders_AndUndone()
    {
        LabSettings.RequireLab();
        var ct = TestContext.Current.CancellationToken;
        var ou = await lab.CreateOuAsync(TestNames.Unique("Przypisywanie kart"));
        var jan = await lab.CreateUserAsync(ou, "Jan Kowalski");
        var anna = await lab.CreateUserAsync(ou, "Anna Nowak");
        var card = RandomCard();
        var taken = RandomCard();
        var annaValue = string.Join("-", Convert.FromHexString(taken).Select(b => b.ToString("x2", System.Globalization.CultureInfo.InvariantCulture)));
        await lab.Admin.ModifyAsync(anna, [AttributeModification.Replace(Attr.SerialNumber, annaValue)], null, ct);
        var janGuid = (await lab.Admin.GetAsync(jan, [Attr.ObjectGuid], ct))!.ObjectGuid!.Value;
        var planner = new ValueAssignmentPlanner(TimeProvider.System);
        var executor = new BatchExecutor(new InMemoryAuditLog(), TimeProvider.System);

        ValueAssignmentRequest Request(string value) =>
            new(Attr.SerialNumber, [new ValueAssignment(janGuid, jan, value, 1)])
            {
                Title = "Assign cards (serialNumber)",
                Uniqueness = CardUidKeyer.Instance,
            };

        // Anna holds the other card in lower case with dashes: the plan finds it through the one presence search.
        var inUse = await planner.PlanAsync(lab.Admin, Request(taken), null, null, ct);
        var issue = Assert.Single(inUse.Objects[0].Changes.SelectMany(c => c.Issues).Concat(inUse.Objects[0].Issues), i => i.Code == IssueCodes.InUse);
        Assert.Equal("Anna Nowak", issue.Arguments[0]);
        Assert.True(DistinguishedName.AreEqual(anna, issue.Arguments[1]));
        Assert.Equal([annaValue, "hex"], issue.Arguments.Skip(2));

        var plan = await planner.PlanAsync(lab.Admin, Request(card), null, null, ct);
        Assert.Equal(0, plan.ErrorCount);
        var result = await executor.ExecuteAsync(lab.Admin, plan, null, null, ct);
        Assert.Equal(1, result.SucceededCount);
        Assert.Equal([card], (await lab.Admin.GetAsync(jan, [Attr.SerialNumber], ct))!.GetStrings(Attr.SerialNumber));

        // The same card in another format is already held: nothing to write.
        var reversedDecimal = new System.Numerics.BigInteger(Convert.FromHexString(card), isUnsigned: true, isBigEndian: false)
            .ToString(System.Globalization.CultureInfo.InvariantCulture);
        var again = await planner.PlanAsync(lab.Admin, Request(reversedDecimal), null, null, ct);
        Assert.True(again.Objects[0].IsNoOp);
        Assert.Contains(again.Objects[0].Issues, i => i.Code == IssueCodes.AlreadyHolds);

        var undo = await executor.ExecuteAsync(lab.Admin, new RollbackPlanner().CreateRollbackPlan(result), null, null, ct);
        Assert.Equal(1, undo.SucceededCount);
        Assert.False((await lab.Admin.GetAsync(jan, [Attr.SerialNumber], ct))!.Has(Attr.SerialNumber));
    }

    private async Task<List<DirectoryObject>> SearchAsync(string baseDn, string filter, CancellationToken ct)
    {
        var found = new List<DirectoryObject>();
        await foreach (var entry in lab.Admin.SearchAsync(new DirectorySearch { BaseDn = baseDn, Filter = filter }, ct))
        {
            found.Add(entry);
        }

        return found;
    }
}
