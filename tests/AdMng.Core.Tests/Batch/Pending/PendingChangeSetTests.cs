using AdMng.Core.Batch;
using AdMng.Core.Batch.Pending;
using AdMng.Core.Model;

namespace AdMng.Core.Tests.Batch.Pending;

public sealed class PendingChangeSetTests
{
    private readonly PendingChangeSet _set = new();
    private int _raised;

    public PendingChangeSetTests() => _set.Changed += (_, _) => _raised++;

    private static PendingTarget Target(int number, string name = "Łukasz Wiśniewski") =>
        new(Guid.Parse($"{number:x8}-0000-0000-0000-000000000000"), $"CN={name} {number},OU=IT,DC=contoso,DC=test", $"{name} {number}", ObjectKind.User);

    private static PendingUpdate Add(PendingTarget target, params BatchOperation[] operations) => new(target, [], operations);

    [Fact]
    public void Objects_keep_the_order_of_their_first_command_and_later_changes_keep_the_place()
    {
        var first = new SetValuesOperation("description", ["a"]);
        var second = new SetValuesOperation("title", ["b"]);

        Assert.Equal(PendingUpdateOutcome.Applied, _set.TryUpdate([Add(Target(2), first), Add(Target(1), first)]));
        Assert.Equal(PendingUpdateOutcome.Applied, _set.TryUpdate([new PendingUpdate(Target(2), [first], [first, second])]));

        var snapshot = _set.Snapshot();
        Assert.Equal([Target(2).ObjectGuid, Target(1).ObjectGuid], snapshot.Select(c => c.Target.ObjectGuid));
        Assert.Equal([first, second], snapshot[0].Operations);
        Assert.Equal(2, _set.Count);
        Assert.Equal(2, _raised);
    }

    [Fact]
    public void An_update_that_saw_other_operations_changes_nothing()
    {
        var operation = new UnlockAccountOperation();
        Assert.Equal(PendingUpdateOutcome.Applied, _set.TryUpdate([Add(Target(1), operation)]));
        _set.Clear();
        _raised = 0;

        // Cleared meanwhile: the whole step is refused, also the object that was not touched.
        var outcome = _set.TryUpdate([Add(Target(3), operation), new PendingUpdate(Target(1), [operation], [new UnlockAccountOperation()])]);

        Assert.Equal(PendingUpdateOutcome.Changed, outcome);
        Assert.Equal(0, _set.Count);
        Assert.Equal(0, _raised);
    }

    [Fact]
    public void Two_equal_operations_are_not_the_same_operation()
    {
        Assert.Equal(PendingUpdateOutcome.Applied, _set.TryUpdate([Add(Target(1), new UnlockAccountOperation())]));

        var outcome = _set.TryUpdate([new PendingUpdate(Target(1), [new UnlockAccountOperation()], [])]);

        Assert.Equal(PendingUpdateOutcome.Changed, outcome);
        Assert.Equal(1, _set.Count);
    }

    [Fact]
    public void An_object_with_no_operations_left_leaves_the_set()
    {
        var operation = new SetAccountEnabledOperation(false);
        _set.TryUpdate([Add(Target(1), operation)]);

        Assert.Equal(PendingUpdateOutcome.Applied, _set.TryUpdate([new PendingUpdate(Target(1), [operation], [])]));

        Assert.Equal(0, _set.Count);
    }

    [Fact]
    public void The_set_holds_at_most_the_maximum_number_of_objects()
    {
        var operation = new UnlockAccountOperation();
        var many = Enumerable.Range(1, PendingChangeSet.MaxObjects).Select(i => Add(Target(i), operation)).ToList();
        Assert.Equal(PendingUpdateOutcome.Applied, _set.TryUpdate(many));

        Assert.Equal(PendingUpdateOutcome.TooMany, _set.TryUpdate([Add(Target(PendingChangeSet.MaxObjects + 1), operation)]));
        Assert.Equal(PendingChangeSet.MaxObjects, _set.Count);

        // Removing one and adding one in the same step is not over the limit.
        var swap = _set.TryUpdate([new PendingUpdate(Target(1), [operation], []), Add(Target(PendingChangeSet.MaxObjects + 1), operation)]);
        Assert.Equal(PendingUpdateOutcome.Applied, swap);
        Assert.Equal(PendingChangeSet.MaxObjects, _set.Count);
    }

    [Fact]
    public void Removing_an_executed_plan_keeps_what_was_added_after_it_was_made()
    {
        var planned = new SetValuesOperation("description", ["a"]);
        var later = new SetValuesOperation("title", ["b"]);
        var only = new UnlockAccountOperation();
        _set.TryUpdate([Add(Target(1), planned), Add(Target(2), only)]);
        var snapshot = _set.Snapshot();
        _set.TryUpdate([new PendingUpdate(Target(1), [planned], [planned, later])]);
        _raised = 0;

        _set.RemoveApplied(snapshot);

        var rest = Assert.Single(_set.Snapshot());
        Assert.Equal(Target(1).ObjectGuid, rest.Target.ObjectGuid);
        Assert.Equal([later], rest.Operations);
        Assert.Equal(1, _raised);
    }

    [Fact]
    public void Removing_what_is_not_there_changes_nothing()
    {
        var operation = new UnlockAccountOperation();
        _set.TryUpdate([Add(Target(1), operation)]);
        _raised = 0;

        _set.RemoveApplied([new PendingChange(Target(1), [new UnlockAccountOperation()]), new PendingChange(Target(2), [operation])]);
        _set.Clear();
        _set.Clear();

        Assert.Equal(1, _raised);
        Assert.Equal(0, _set.Count);
    }

    public static TheoryData<BatchOperation> Refused { get; } =
    [
        new ResetPasswordOperation(PasswordMode.Fixed, "Zażółć-gęślą-1"),
        new ResetPasswordOperation(PasswordMode.GenerateUnique),
        new ResetComputerAccountOperation(),
        new SetValuesOperation("userPassword", ["x"]),
        new SetValuesOperation("unicodePwd", ["x"]),
        new AddValuesOperation("ms-Mcs-AdmPwd", ["x"]),
        new RemoveValuesOperation("msLAPS-Password", ["x"]),
    ];

    [Theory]
    [MemberData(nameof(Refused))]
    public void No_password_and_no_secret_value_enters_the_set(BatchOperation operation)
    {
        Assert.False(PendingOperations.IsAllowed(operation));
        Assert.Throws<ArgumentException>(() => _set.TryUpdate([Add(Target(1), operation)]));
        Assert.Equal(0, _set.Count);
    }

    [Fact]
    public void Clearing_a_secret_attribute_carries_no_secret()
    {
        Assert.True(PendingOperations.IsAllowed(new ClearAttributeOperation("userPassword")));
        Assert.True(PendingOperations.IsAllowed(new SetValuesOperation("userPassword", [])));
    }

    [Fact]
    public void An_object_appears_once_in_an_update()
    {
        var operation = new UnlockAccountOperation();

        Assert.Throws<ArgumentException>(() => _set.TryUpdate([Add(Target(1), operation), Add(Target(1), operation)]));
    }

    [Fact]
    public void ToString_gives_counts_and_kinds_only()
    {
        var target = Target(1);
        var change = new PendingChange(target, [new SetValuesOperation("description", ["Zażółć gęślą jaźń"])]);
        var update = new PendingUpdate(target, [], change.Operations);
        _set.TryUpdate([update]);

        foreach (var text in new[] { target.ToString(), change.ToString(), update.ToString(), _set.ToString()! })
        {
            Assert.DoesNotContain("Łukasz", text, StringComparison.Ordinal);
            Assert.DoesNotContain("contoso", text, StringComparison.Ordinal);
            Assert.DoesNotContain("jaźń", text, StringComparison.Ordinal);
            Assert.DoesNotContain("0000-0000", text, StringComparison.Ordinal);
        }

        Assert.Equal("PendingChange { Kind = User, Operations = 1 }", change.ToString());
    }
}
