using AdMng.Core.Batch;
using AdMng.Core.Batch.Pending;
using AdMng.Core.Model;
using AdMng.Core.Templates;

namespace AdMng.Core.Tests.Batch.Pending;

/// <summary>How later commands join earlier ones, the conflicts between objects, the typed-confirmation rule and the literal escape.</summary>
public sealed class PendingOperationsTests
{
    private const string Domain = "DC=contoso,DC=test";
    private const string Ou = "OU=IT,OU=Firma," + Domain;
    private const string Jan = "CN=Jan Kowalski," + Ou;
    private const string Group = "CN=GG_IT,OU=Grupy,OU=Firma," + Domain;
    private const string Archive = "OU=Archiwum,OU=Firma," + Domain;

    private static IReadOnlyList<BatchOperation> Append(BatchOperation[] existing, params BatchOperation[] added) =>
        PendingOperations.Append(existing, added);

    [Fact]
    public void A_later_move_rename_delete_enable_or_unlock_replaces_the_earlier_one()
    {
        var other = new SetValuesOperation("description", ["x"]);
        var move = new MoveOperation(Archive);
        var rename = new RenameOperation("Nowa nazwa");
        var disable = new SetAccountEnabledOperation(false);
        var unlock = new UnlockAccountOperation();
        var delete = new DeleteOperation(true);

        Assert.Equal([other, move], Append([new MoveOperation(Ou), other], move));
        Assert.Equal([other, rename], Append([new RenameOperation("Stara"), other], rename));
        Assert.Equal([other, disable], Append([new SetAccountEnabledOperation(true), other], disable));
        Assert.Equal([unlock], Append([new UnlockAccountOperation()], unlock));
        Assert.Equal([delete], Append([new DeleteOperation()], delete));
    }

    [Fact]
    public void A_replace_or_clear_drops_the_earlier_changes_of_the_attribute_only()
    {
        var title = new SetValuesOperation("title", ["a"]);
        var add = new AddValuesOperation("description", ["b"]);
        var remove = new RemoveValuesOperation("description", ["c"]);
        var set = new SetValuesOperation("Description", ["d"]);
        var clear = new ClearAttributeOperation("DESCRIPTION");

        Assert.Equal([title, set], Append([title, add, remove], set));
        Assert.Equal([title, clear], Append([title, set], clear));
        Assert.Equal([set, add], Append([set], add));
    }

    [Fact]
    public void A_membership_change_replaces_an_earlier_one_of_the_same_group()
    {
        var otherGroup = new AddToGroupsOperation(["CN=GG_B," + Domain]);
        var add = new AddToGroupsOperation([Group]);
        var remove = new RemoveFromGroupsOperation([Group.ToUpperInvariant()]);
        var both = new AddToGroupsOperation([Group, "CN=GG_B," + Domain]);

        Assert.Equal([otherGroup, remove], Append([add, otherGroup], remove));
        Assert.Equal([both, remove], Append([both], remove));
    }

    [Fact]
    public void A_delete_is_not_combined_with_other_changes()
    {
        var delete = new DeleteOperation();
        var set = new SetValuesOperation("title", ["a"]);

        Assert.True(PendingOperations.CanCombine([], [delete]));
        Assert.True(PendingOperations.CanCombine([delete], [new DeleteOperation(true)]));
        Assert.True(PendingOperations.CanCombine([set], [set]));
        Assert.False(PendingOperations.CanCombine([set], [delete]));
        Assert.False(PendingOperations.CanCombine([delete], [set]));
    }

    private static PendingChange Change(int number, string dn, params BatchOperation[] operations) =>
        new(new PendingTarget(Guid.Parse($"{number:x8}-0000-0000-0000-000000000000"), dn, "n" + number, ObjectKind.User), operations);

    private static (int Dependent, int Blocker)[] Conflicts(params PendingChange[] changes) =>
        [.. PendingConflicts.Find(changes).Select(c => (Number(c.Dependent), Number(c.Blocker)))];

    private static int Number(Guid guid) => int.Parse(guid.ToString("N")[..8], System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture);

    [Theory]
    [InlineData("delete")]
    [InlineData("move")]
    [InlineData("rename")]
    public void An_object_under_one_that_the_plan_takes_away_depends_on_it(string kind)
    {
        BatchOperation operation = kind switch
        {
            "delete" => new DeleteOperation(true),
            "move" => new MoveOperation(Archive),
            _ => new RenameOperation("IT2"),
        };

        var conflicts = Conflicts(Change(1, Jan, new SetValuesOperation("title", ["a"])), Change(2, Ou, operation));

        Assert.Equal([(1, 2)], conflicts);
    }

    [Fact]
    public void The_group_the_move_target_and_a_named_value_are_needed_too()
    {
        var renamedGroup = Change(9, Group, new RenameOperation("GG_X"));

        Assert.Equal([(1, 9)], Conflicts(Change(1, Jan, new AddToGroupsOperation([Group])), renamedGroup));
        Assert.Equal([(1, 9)], Conflicts(Change(1, Jan, new RemoveFromGroupsOperation([Group])), renamedGroup));
        Assert.Equal([(1, 9)], Conflicts(Change(1, Jan, new SetValuesOperation("manager", [Group])), renamedGroup));
        Assert.Equal([(1, 9)], Conflicts(Change(1, Jan, new AddValuesOperation("member", [Group])), renamedGroup));
        Assert.Equal([(1, 9)], Conflicts(Change(1, Jan, new MoveOperation(Archive)), Change(9, Archive, new DeleteOperation())));
        Assert.Equal([(1, 9)], Conflicts(Change(1, Jan, new MoveOperation("OU=Sub," + Archive)), Change(9, Archive, new MoveOperation(Ou))));
    }

    [Fact]
    public void An_added_value_is_compared_as_the_text_it_renders()
    {
        const string Braced = "OU=Zes{1} {{A}},OU=Firma," + Domain;

        var conflicts = Conflicts(
            Change(1, Jan, new AddValuesOperation("member", [TemplateLiteral.Escape(Braced)])),
            Change(9, Braced, new DeleteOperation()));

        Assert.Equal([(1, 9)], conflicts);
    }

    [Fact]
    public void Changes_that_do_not_need_each_other_do_not_conflict()
    {
        Assert.Empty(Conflicts(
            Change(1, Jan, new AddToGroupsOperation([Group]), new MoveOperation(Archive)),
            Change(2, "CN=Ewa Nowak," + Ou, new SetValuesOperation("description", ["a = b, c"])),
            Change(3, Group, new SetValuesOperation("description", ["x"]))));
    }

    [Fact]
    public void An_object_that_is_moved_and_changed_does_not_conflict_with_itself()
    {
        Assert.Empty(Conflicts(Change(1, Jan, new SetValuesOperation("title", ["a"]), new MoveOperation(Archive), new RenameOperation("Jan N"))));
    }

    private static ChangePlan Plan(params (ChangeAction Action, bool Error)[] objects) => new()
    {
        Objects = [.. objects.Select((o, i) => new ObjectPlan
        {
            DistinguishedName = $"CN={i},{Domain}",
            DisplayName = i.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Changes = [new PlannedChange { Action = o.Action, Attributes = o.Action == ChangeAction.Modify
                ? [new AttributeChange("title", AttributeChangeKind.Replace, [], ["x"])] : [] }],
            Issues = o.Error ? [new ValidationIssue(IssueSeverity.Error, IssueCodes.NotFound, "x")] : [],
        })],
    };

    [Theory]
    [InlineData(ChangeAction.Delete)]
    [InlineData(ChangeAction.Move)]
    [InlineData(ChangeAction.ResetPassword)]
    public void One_delete_move_or_reset_is_confirmed_by_typing(ChangeAction action)
    {
        Assert.True(ChangePlanRisk.NeedsTypedConfirmation(Plan((action, false)), 10));
        Assert.False(ChangePlanRisk.NeedsTypedConfirmation(Plan((action, true)), 10));
    }

    [Fact]
    public void More_objects_than_the_threshold_are_confirmed_by_typing()
    {
        var three = Plan((ChangeAction.Modify, false), (ChangeAction.Modify, false), (ChangeAction.Modify, false));

        Assert.True(ChangePlanRisk.NeedsTypedConfirmation(three, 2));
        Assert.False(ChangePlanRisk.NeedsTypedConfirmation(three, 3));
        Assert.False(ChangePlanRisk.NeedsTypedConfirmation(Plan((ChangeAction.Modify, false), (ChangeAction.Modify, true)), 1));
        Assert.False(ChangePlanRisk.NeedsTypedConfirmation(Plan(), 0));
    }

    [Theory]
    [InlineData("plain")]
    [InlineData("{givenName}")]
    [InlineData("a { b } c {{d}} }}{{")]
    [InlineData("{$counter:000}")]
    public void An_escaped_literal_renders_as_it_was_typed(string text)
    {
        var engine = new TemplateEngine();
        var escaped = TemplateLiteral.Escape(text);

        Assert.True(engine.Parse(escaped).IsValid);
        Assert.Empty(engine.Parse(escaped).ReferencedAttributes);
        Assert.Equal(text, engine.Render(escaped, new TemplateContext { Attribute = _ => ["nothing"] }));
        Assert.Equal(text, TemplateLiteral.Unescape(escaped));
    }
}
