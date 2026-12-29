using AdMng.Core.Security;

namespace AdMng.Core.Delegation;

/// <summary>The common tasks of the Delegate Control wizard (docs/dev/p6-delegation.md 3), in the order of the list.</summary>
public enum DelegationTask
{
    /// <summary>Create, delete and manage user accounts.</summary>
    ManageUsers,

    /// <summary>Reset user passwords and force a change at next logon.</summary>
    ResetPasswords,

    /// <summary>Read all user information.</summary>
    ReadUsers,

    /// <summary>Create, delete and manage groups.</summary>
    ManageGroups,

    /// <summary>Modify the membership of a group.</summary>
    ModifyMembership,

    /// <summary>Join computers (create computer objects).</summary>
    JoinComputers,

    /// <summary>Manage Group Policy links.</summary>
    LinkPolicies,
}

/// <summary>
/// The access entries of each task, as the templates of ADUC's wizard publish them (delegwiz.inf). Every entry is an
/// allow entry, for this object and everything below it, or for the descendant objects of one class. Full control is the
/// mask 0xF01FF, not generic all. Pure.
/// </summary>
public static class DelegationTaskCatalog
{
    private const byte Subtree = SecurityDescriptorAce.ContainerInheritFlag;
    private const byte Descendants = SecurityDescriptorAce.ContainerInheritFlag | SecurityDescriptorAce.InheritOnlyFlag;
    private const int ReadWrite = DirectoryAccessMask.ReadProperty | DirectoryAccessMask.WriteProperty;
    private const int CreateDelete = DirectoryAccessMask.CreateChild | DirectoryAccessMask.DeleteChild;

    /// <summary>Every task, in the order of the list.</summary>
    public static IReadOnlyList<DelegationTask> All { get; } = Enum.GetValues<DelegationTask>();

    /// <summary>The entries of <paramref name="task"/> for one principal.</summary>
    /// <param name="task">The task.</param>
    /// <param name="trusteeSid">The principal's SID.</param>
    /// <param name="trusteeName">The principal's name for the preview (never written).</param>
    public static IReadOnlyList<AceSpec> Entries(DelegationTask task, string trusteeSid, string? trusteeName = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(trusteeSid);
        return task switch
        {
            DelegationTask.ManageUsers =>
            [
                Entry(CreateDelete, SchemaIds.User, null, Subtree),
                Entry(DirectoryAccessMask.FullControl, null, SchemaIds.User, Descendants),
            ],
            DelegationTask.ResetPasswords =>
            [
                Entry(DirectoryAccessMask.ControlAccess, ExtendedRightIds.ResetPassword, SchemaIds.User, Descendants),
                Entry(ReadWrite, SchemaIds.PwdLastSet, SchemaIds.User, Descendants),
            ],
            DelegationTask.ReadUsers => [Entry(DirectoryAccessMask.ReadProperty, null, SchemaIds.User, Descendants)],
            DelegationTask.ManageGroups =>
            [
                Entry(CreateDelete, SchemaIds.Group, null, Subtree),
                Entry(DirectoryAccessMask.FullControl, null, SchemaIds.Group, Descendants),
            ],
            DelegationTask.ModifyMembership => [Entry(ReadWrite, SchemaIds.Member, SchemaIds.Group, Descendants)],
            DelegationTask.JoinComputers => [Entry(DirectoryAccessMask.CreateChild, SchemaIds.Computer, null, Subtree)],
            DelegationTask.LinkPolicies =>
            [
                Entry(ReadWrite, SchemaIds.GpLink, null, Subtree),
                Entry(ReadWrite, SchemaIds.GpOptions, null, Subtree),
            ],
            _ => throw new ArgumentOutOfRangeException(nameof(task), task, "Unknown task."),
        };

        AceSpec Entry(int mask, Guid? objectType, Guid? inheritedObjectType, byte flags) => new()
        {
            Qualifier = AceQualifier.Allow,
            Flags = flags,
            Mask = mask,
            TrusteeSid = trusteeSid,
            ObjectType = objectType,
            InheritedObjectType = inheritedObjectType,
            TrusteeName = trusteeName,
        };
    }

    /// <summary>
    /// The entries of the chosen tasks for every principal: principals in the order given, tasks in the order of the list,
    /// each entry once.
    /// </summary>
    public static IReadOnlyList<AceSpec> Entries(IEnumerable<DelegationTask> tasks, IEnumerable<(string Sid, string? Name)> principals)
    {
        ArgumentNullException.ThrowIfNull(tasks);
        ArgumentNullException.ThrowIfNull(principals);
        var chosen = tasks.Distinct().Order().ToList();
        var entries = new List<AceSpec>();
        foreach (var (sid, name) in principals)
        {
            foreach (var entry in chosen.SelectMany(t => Entries(t, sid, name)))
            {
                if (!entries.Any(e => e.SameAce(entry)))
                {
                    entries.Add(entry);
                }
            }
        }

        return entries;
    }
}
