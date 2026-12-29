using AdMng.Core.Schema;

namespace AdMng.Core.Batch.Pending;

/// <summary>
/// The rules of the operations of one object of the pending plan (docs/dev/r2-powershell-writes.md 5.1): what may be in it at
/// all and how a later command's operations join the earlier ones. Pure.
/// </summary>
public static class PendingOperations
{
    /// <summary>
    /// False for an operation that carries a secret as plain text or produces one: a <see cref="ResetPasswordOperation"/>, a
    /// computer reset and a value of a well-known secret attribute (also in a new object). A password is in the pending plan
    /// only as a <see cref="PendingPassword"/> (<see cref="PendingPasswordResetOperation"/>, <see cref="NewAccountSettings"/>).
    /// The secrets of a domain's schema (confidential attributes) are refused by the command that knows the schema.
    /// </summary>
    public static bool IsAllowed(BatchOperation operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return operation switch
        {
            ResetPasswordOperation or ResetComputerAccountOperation => false,
            NewObjectOperation create => !create.Attributes.Any(a => SecretAttributes.IsSecret(a.Attribute)),
            SetAttributeOperation set => !SecretAttributes.IsSecret(set.Attribute),
            SetValuesOperation set => set.Values.Count == 0 || !SecretAttributes.IsSecret(set.Attribute),
            AddValuesOperation add => !SecretAttributes.IsSecret(add.Attribute),
            RemoveValuesOperation remove => !SecretAttributes.IsSecret(remove.Attribute),
            FindReplaceOperation replace => !SecretAttributes.IsSecret(replace.Attribute),
            _ => true,
        };
    }

    /// <summary>The password an operation carries, or null. The pending set disposes it when the operation leaves the set.</summary>
    public static PendingPassword? PasswordOf(BatchOperation operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        return operation switch
        {
            PendingPasswordResetOperation reset => reset.Password,
            NewObjectOperation create => create.Account?.Password,
            _ => null,
        };
    }

    /// <summary>
    /// False when the two lists put a delete together with another change of the same object (the planner refuses that,
    /// <see cref="IssueCodes.InvalidCombination"/>): an object is either deleted or changed. Two deletes combine. A new object
    /// is the only operation of its entry.
    /// </summary>
    public static bool CanCombine(IReadOnlyList<BatchOperation> existing, IReadOnlyList<BatchOperation> added)
    {
        ArgumentNullException.ThrowIfNull(existing);
        ArgumentNullException.ThrowIfNull(added);
        var all = existing.Concat(added).ToList();
        if (all.Count > 1 && all.Any(o => o is NewObjectOperation))
        {
            return false;
        }

        return !all.Any(o => o is DeleteOperation) || all.All(o => o is DeleteOperation);
    }

    /// <summary>
    /// <paramref name="existing"/> followed by <paramref name="added"/>, without the earlier operations that a later one makes
    /// irrelevant: a move, rename, delete, enable/disable or unlock replaces an earlier one (the planner allows one move and
    /// one rename per object), a replace or clear of an attribute drops the earlier changes of it, and a membership change
    /// replaces an earlier one of the same groups. The result of planning the list is the same as of planning both in order.
    /// </summary>
    public static IReadOnlyList<BatchOperation> Append(IReadOnlyList<BatchOperation> existing, IReadOnlyList<BatchOperation> added)
    {
        ArgumentNullException.ThrowIfNull(existing);
        ArgumentNullException.ThrowIfNull(added);
        var result = new List<BatchOperation>(existing);
        foreach (var operation in added)
        {
            ArgumentNullException.ThrowIfNull(operation, nameof(added));
            result.RemoveAll(earlier => IsSupersededBy(earlier, operation));
            result.Add(operation);
        }

        return result;
    }

    private static bool IsSupersededBy(BatchOperation earlier, BatchOperation later) => later switch
    {
        MoveOperation => earlier is MoveOperation,
        RenameOperation => earlier is RenameOperation,
        DeleteOperation => earlier is DeleteOperation,
        SetAccountEnabledOperation => earlier is SetAccountEnabledOperation,
        UnlockAccountOperation => earlier is UnlockAccountOperation,
        PendingPasswordResetOperation => earlier is PendingPasswordResetOperation,
        SetValuesOperation set => Touches(earlier, set.Attribute),
        ClearAttributeOperation clear => Touches(earlier, clear.Attribute),
        AddToGroupsOperation add => ChangesOnly(earlier, add.GroupDns),
        RemoveFromGroupsOperation remove => ChangesOnly(earlier, remove.GroupDns),
        _ => false,
    };

    /// <summary>The operation changes <paramref name="attribute"/> and nothing else.</summary>
    private static bool Touches(BatchOperation operation, string attribute)
    {
        var name = operation switch
        {
            SetValuesOperation set => set.Attribute,
            ClearAttributeOperation clear => clear.Attribute,
            AddValuesOperation add => add.Attribute,
            RemoveValuesOperation remove => remove.Attribute,
            SetAttributeOperation set => set.Attribute,
            _ => null,
        };
        return string.Equals(name, attribute, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The operation changes membership of groups that are all among <paramref name="groupDns"/>.</summary>
    private static bool ChangesOnly(BatchOperation operation, IReadOnlyList<string> groupDns)
    {
        var groups = operation switch
        {
            AddToGroupsOperation add => add.GroupDns,
            RemoveFromGroupsOperation remove => remove.GroupDns,
            _ => null,
        };
        return groups is not null
            && groups.All(g => groupDns.Any(other => Ldap.DistinguishedName.AreEqual(g, other)));
    }
}
