using AdMng.Core.ActiveDirectory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;

namespace AdMng.Core.Batch.Quarantine;

/// <summary>Why a quarantined account is listed without a box: it is not deleted here (docs/dev/p3-inactive-delete.md 4).</summary>
[Flags]
public enum QuarantineDeleteBlocks
{
    None = 0,

    /// <summary><c>adminCount = 1</c> or a member of a protected group.</summary>
    Privileged = 1,

    /// <summary>Protected from accidental deletion.</summary>
    Protected = 2,

    /// <summary>The protection from deletion could not be read.</summary>
    ProtectionUnreadable = 4,

    /// <summary>A child object is protected from accidental deletion.</summary>
    ChildProtected = 8,

    /// <summary>The protection of a child object could not be read.</summary>
    ChildProtectionUnreadable = 16,

    /// <summary>A child object is a user, computer, group or managed service account.</summary>
    ChildAccount = 32,

    /// <summary>A logon on or after the day of the note.</summary>
    LogonSinceNote = 64,

    /// <summary>A password set on or after the day of the note.</summary>
    PasswordSetSinceNote = 128,

    /// <summary>Created after the day of the note, so the note cannot be its own.</summary>
    CreatedAfterNote = 256,
}

/// <summary>
/// The rules of the delete after quarantine (docs/dev/p3-inactive-delete.md 4, 5). Accounts that are never listed are
/// <see cref="QuarantineRules.ExclusionOf"/>; a box that needs a tick by hand is <see cref="QuarantineRules.IsServiceAccount"/>
/// or an account with child objects. Pure.
/// </summary>
public static class QuarantineDeleteRules
{
    /// <summary>The shortest quarantine, in days.</summary>
    public const int MinDays = 30;

    public const int DefaultDays = 90;

    public const int MaxDays = 3650;

    /// <summary>
    /// The newest note is more than <paramref name="days"/> days before <paramref name="today"/> (local dates).
    /// <paramref name="days"/> is brought into <see cref="MinDays"/>–<see cref="MaxDays"/>.
    /// </summary>
    public static bool IsOldEnough(DateOnly noteDate, DateOnly today, int days) =>
        today.DayNumber - noteDate.DayNumber > Math.Clamp(days, MinDays, MaxDays);

    /// <summary>
    /// Every reason that keeps the account from being deleted; <see cref="QuarantineDeleteBlocks.None"/> = it has a box.
    /// The logon is the newest known one: <c>lastLogonTimestamp</c>, or the exact one once it was read.
    /// </summary>
    public static QuarantineDeleteBlocks BlocksOf(QuarantineDeleteCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        var account = candidate.Account;
        var blocks = account.IsPrivileged ? QuarantineDeleteBlocks.Privileged : QuarantineDeleteBlocks.None;
        blocks |= account.Protection switch
        {
            QuarantineProtection.Protected => QuarantineDeleteBlocks.Protected,
            QuarantineProtection.Unreadable => QuarantineDeleteBlocks.ProtectionUnreadable,
            _ => QuarantineDeleteBlocks.None,
        };

        foreach (var child in candidate.Children)
        {
            blocks |= child.Protection switch
            {
                QuarantineProtection.Protected => QuarantineDeleteBlocks.ChildProtected,
                QuarantineProtection.Unreadable => QuarantineDeleteBlocks.ChildProtectionUnreadable,
                _ => QuarantineDeleteBlocks.None,
            };

            if (child.Kind is ObjectKind.User or ObjectKind.InetOrgPerson or ObjectKind.Computer or ObjectKind.Group
                or ObjectKind.ManagedServiceAccount or ObjectKind.GroupManagedServiceAccount)
            {
                blocks |= QuarantineDeleteBlocks.ChildAccount;
            }
        }

        if (account.LastLogon is { } logon && LocalDate(logon, candidate.TimeZone) >= candidate.NoteDate)
        {
            blocks |= QuarantineDeleteBlocks.LogonSinceNote;
        }

        if (account.Status.PasswordLastSet is { } passwordSet && LocalDate(passwordSet, candidate.TimeZone) >= candidate.NoteDate)
        {
            blocks |= QuarantineDeleteBlocks.PasswordSetSinceNote;
        }

        if (account.Status.Created is { } created && LocalDate(created, candidate.TimeZone) > candidate.NoteDate)
        {
            blocks |= QuarantineDeleteBlocks.CreatedAfterNote;
        }

        return blocks;
    }

    /// <summary>
    /// What a second read found differs in a way that matters: <paramref name="fresh"/> is gone (null), another object,
    /// elsewhere, enabled, its description changed, it has a new block or became a service account, or it has other child
    /// objects. The exact logon of <paramref name="listed"/> counts for <paramref name="fresh"/> when that was not read.
    /// </summary>
    public static bool HasChanged(QuarantineDeleteCandidate listed, QuarantineDeleteCandidate? fresh)
    {
        ArgumentNullException.ThrowIfNull(listed);
        if (fresh is null
            || fresh.ObjectGuid != listed.ObjectGuid
            || !DistinguishedName.AreEqual(fresh.DistinguishedName, listed.DistinguishedName)
            || !fresh.Account.Control.HasFlag(UserAccountControl.AccountDisable)
            || !fresh.Account.Descriptions.SequenceEqual(listed.Account.Descriptions, StringComparer.Ordinal))
        {
            return true;
        }

        if (listed.Account.HasExactLastLogon && !fresh.Account.HasExactLastLogon)
        {
            fresh = fresh.WithExactLastLogon(listed.Account.ExactLastLogon);
        }

        return (BlocksOf(fresh) & ~BlocksOf(listed)) != QuarantineDeleteBlocks.None
            || (QuarantineRules.IsServiceAccount(fresh.Account) && !QuarantineRules.IsServiceAccount(listed.Account))
            || !ChildKeys(fresh).SetEquals(ChildKeys(listed));
    }

    private static HashSet<string> ChildKeys(QuarantineDeleteCandidate candidate) =>
        candidate.Children.Select(c => DistinguishedName.KeyOf(c.DistinguishedName)).ToHashSet(StringComparer.Ordinal);

    private static DateOnly LocalDate(DateTimeOffset instant, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, zone).DateTime);
}
