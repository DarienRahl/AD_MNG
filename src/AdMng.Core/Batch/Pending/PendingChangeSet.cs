namespace AdMng.Core.Batch.Pending;

/// <summary>What <see cref="PendingChangeSet.TryUpdate"/> did.</summary>
public enum PendingUpdateOutcome
{
    /// <summary>All updates were made.</summary>
    Applied,

    /// <summary>An object of the updates changed since it was read (cleared, executed): nothing was changed.</summary>
    Changed,

    /// <summary>The set would hold more than <see cref="PendingChangeSet.MaxObjects"/> objects: nothing was changed.</summary>
    TooMany,
}

/// <summary>
/// The pending change plan of one window (docs/dev/r2-powershell-writes.md 5.1): the objects that commands chose and the
/// operations they gave them, one entry per object in the order of its first command; a new object is an entry too
/// (<see cref="NewObjectOperation"/>). Memory only: nothing of it is written to disk or a log (CLAUDE.md rule 1), and it
/// holds no plain-text password (rule 2, <see cref="PendingOperations.IsAllowed"/>): a password is a
/// <see cref="PendingPassword"/>, which the set disposes when its operation leaves the set.
/// Thread-safe: the pipeline thread of the window's PowerShell and the UI use it. <see cref="Changed"/> is raised on the thread
/// that made the change, outside the lock.
/// </summary>
public sealed class PendingChangeSet
{
    /// <summary>The most objects a plan holds.</summary>
    public const int MaxObjects = 5_000;

    private readonly Lock _gate = new();
    private readonly OrderedDictionary<Guid, PendingChange> _entries = [];

    /// <summary>Raised after the content of the set changed.</summary>
    public event EventHandler? Changed;

    /// <summary>The number of objects in the plan.</summary>
    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _entries.Count;
            }
        }
    }

    /// <summary>The objects and their operations as they are now, in the order of each object's first command.</summary>
    public IReadOnlyList<PendingChange> Snapshot()
    {
        lock (_gate)
        {
            return [.. _entries.Values];
        }
    }

    /// <summary>
    /// Makes all the updates at once, or none. An update is refused when the object no longer holds the operations named in
    /// <see cref="PendingUpdate.Previous"/> (the same instances in the same order).
    /// </summary>
    /// <exception cref="ArgumentException">
    /// An object appears twice, or an operation must not be in a pending plan (<see cref="PendingOperations.IsAllowed"/>).
    /// </exception>
    public PendingUpdateOutcome TryUpdate(IReadOnlyList<PendingUpdate> updates)
    {
        ArgumentNullException.ThrowIfNull(updates);
        var seen = new HashSet<Guid>();
        foreach (var update in updates)
        {
            ArgumentNullException.ThrowIfNull(update, nameof(updates));
            if (!seen.Add(update.Target.ObjectGuid))
            {
                throw new ArgumentException("An object appears twice in the updates.", nameof(updates));
            }

            if (update.Next.Any(o => !PendingOperations.IsAllowed(o)))
            {
                throw new ArgumentException("A pending plan holds no password reset and no secret value.", nameof(updates));
            }

            if (update.Next.Count > 1 && update.Next.Any(o => o is NewObjectOperation))
            {
                throw new ArgumentException("A new object is the only operation of its entry.", nameof(updates));
            }
        }

        var changed = false;
        var left = new List<BatchOperation>();
        lock (_gate)
        {
            var count = _entries.Count;
            foreach (var update in updates)
            {
                var existed = _entries.TryGetValue(update.Target.ObjectGuid, out var entry);
                if (!SameOperations(existed ? entry!.Operations : [], update.Previous))
                {
                    return PendingUpdateOutcome.Changed;
                }

                count += (existed, update.Next.Count > 0) switch
                {
                    (false, true) => 1,
                    (true, false) => -1,
                    _ => 0,
                };
            }

            if (count > MaxObjects)
            {
                return PendingUpdateOutcome.TooMany;
            }

            foreach (var update in updates)
            {
                left.AddRange(update.Previous.Where(o => !update.Next.Contains(o, ReferenceEqualityComparer.Instance)));
                if (update.Next.Count == 0)
                {
                    changed |= _entries.Remove(update.Target.ObjectGuid);
                }
                else
                {
                    // An existing entry keeps its place; its target is the newest reading of the object.
                    _entries[update.Target.ObjectGuid] = new PendingChange(update.Target, [.. update.Next]);
                    changed = true;
                }
            }

            DisposePasswords(left);
        }

        if (changed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }

        return PendingUpdateOutcome.Applied;
    }

    /// <summary>
    /// Removes the operations that an executed plan was made of, and the objects that hold nothing else then. Operations added
    /// after that plan was made stay.
    /// </summary>
    /// <param name="applied">The entries of the snapshot that was planned, of the objects that succeeded.</param>
    public void RemoveApplied(IReadOnlyList<PendingChange> applied)
    {
        ArgumentNullException.ThrowIfNull(applied);
        var changed = false;
        var left = new List<BatchOperation>();
        lock (_gate)
        {
            foreach (var done in applied)
            {
                if (!_entries.TryGetValue(done.Target.ObjectGuid, out var entry))
                {
                    continue;
                }

                var rest = entry.Operations.Where(o => !done.Operations.Contains(o, ReferenceEqualityComparer.Instance)).ToArray();
                if (rest.Length == entry.Operations.Count)
                {
                    continue;
                }

                changed = true;
                left.AddRange(entry.Operations.Except(rest, ReferenceEqualityComparer.Instance).Cast<BatchOperation>());
                if (rest.Length == 0)
                {
                    _entries.Remove(done.Target.ObjectGuid);
                }
                else
                {
                    _entries[done.Target.ObjectGuid] = entry with { Operations = rest };
                }
            }

            DisposePasswords(left);
        }

        if (changed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Empties the plan.</summary>
    public void Clear()
    {
        bool changed;
        lock (_gate)
        {
            changed = _entries.Count > 0;
            foreach (var password in Passwords())
            {
                password.Dispose();
            }

            _entries.Clear();
        }

        if (changed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Disposes every typed password of the set and keeps the entries, for a window whose session ended. A plan made later
    /// says that such a password was discarded (<see cref="IssueCodes.PendingPasswordDiscarded"/>).
    /// </summary>
    public void DiscardSecrets()
    {
        var changed = false;
        lock (_gate)
        {
            foreach (var password in Passwords())
            {
                changed |= password.Discard();
            }
        }

        if (changed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The count only.</summary>
    public override string ToString() => $"{nameof(PendingChangeSet)} {{ Objects = {Count} }}";

    /// <summary>The passwords of the entries (under the lock).</summary>
    private IEnumerable<PendingPassword> Passwords() =>
        _entries.Values.SelectMany(e => e.Operations).Select(PendingOperations.PasswordOf).OfType<PendingPassword>();

    /// <summary>Disposes the passwords of operations that left the set and that no entry holds (under the lock).</summary>
    private void DisposePasswords(List<BatchOperation> left)
    {
        var gone = left.Select(PendingOperations.PasswordOf).OfType<PendingPassword>().ToList();
        if (gone.Count == 0)
        {
            return;
        }

        var held = Passwords().ToHashSet(ReferenceEqualityComparer.Instance);
        foreach (var password in gone.Where(p => !held.Contains(p)))
        {
            password.Dispose();
        }
    }

    private static bool SameOperations(IReadOnlyList<BatchOperation> current, IReadOnlyList<BatchOperation> previous) =>
        current.SequenceEqual(previous, ReferenceEqualityComparer.Instance);
}
