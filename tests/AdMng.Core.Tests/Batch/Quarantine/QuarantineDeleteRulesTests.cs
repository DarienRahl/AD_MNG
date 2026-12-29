using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch.Quarantine;
using AdMng.Core.Model;

namespace AdMng.Core.Tests.Batch.Quarantine;

public class QuarantineDeleteRulesTests
{
    private static readonly DateTimeOffset Now = QuarantineBed.Now;
    private static readonly DateOnly Today = new(2026, 12, 28);
    private static readonly DateOnly NoteDate = new(2026, 9, 1);

    private static readonly Guid Id = Guid.Parse("6f1b7c52-1111-4222-8333-944455556666");

    private static DateTimeOffset At(int month, int day, int hour = 8, int minute = 0) => new(2026, month, day, hour, minute, 0, TimeSpan.Zero);

    private static QuarantineDeleteCandidate Candidate(
        DateTimeOffset? logon = null,
        DateTimeOffset? passwordSet = null,
        DateTimeOffset? created = null,
        bool privileged = false,
        QuarantineProtection protection = QuarantineProtection.NotProtected,
        TimeZoneInfo? zone = null,
        params QuarantineDeleteChild[] children) => new()
        {
            Account = new QuarantineAccount
            {
                DistinguishedName = "CN=Jan Sąsiad,OU=Kwarantanna,DC=contoso,DC=test",
                Name = "Jan Sąsiad",
                Kind = ObjectKind.User,
                Control = UserAccountControl.NormalAccount | UserAccountControl.AccountDisable,
                Status = new AccountStatus
                {
                    Now = Now,
                    Today = Today,
                    LastLogon = logon,
                    PasswordLastSet = passwordSet,
                    Created = created ?? Now.AddDays(-800),
                },
                Descriptions = [$"x [Sternik AD quarantine 2026-09-01]"],
                IsPrivileged = privileged,
                Protection = protection,
            },
            ObjectGuid = Id,
            NoteDate = NoteDate,
            TimeZone = zone ?? TimeZoneInfo.Utc,
            Children = children,
        };

    private static QuarantineDeleteChild Child(
        ObjectKind kind, QuarantineProtection protection = QuarantineProtection.NotProtected, string name = "dziecko") =>
        new($"CN={name},CN=Jan Sąsiad,OU=Kwarantanna,DC=contoso,DC=test", kind, protection);

    [Theory]
    [InlineData(90, 90, false)]
    [InlineData(91, 90, true)]
    [InlineData(30, 1, false)]
    [InlineData(31, 1, true)]
    [InlineData(3650, 99999, false)]
    [InlineData(3651, 99999, true)]
    [InlineData(0, 30, false)]
    [InlineData(-5, 30, false)]
    public void IsOldEnough_IsStrictlyOlderThanTheDays(int age, int days, bool expected) =>
        Assert.Equal(expected, QuarantineDeleteRules.IsOldEnough(Today.AddDays(-age), Today, days));

    [Fact]
    public void TheLimits()
    {
        Assert.Equal(30, QuarantineDeleteRules.MinDays);
        Assert.Equal(90, QuarantineDeleteRules.DefaultDays);
        Assert.Equal(3650, QuarantineDeleteRules.MaxDays);
    }

    [Fact]
    public void AnAccountWithoutAReason_HasNoBlock()
    {
        var candidate = Candidate(
            logon: At(8, 31),
            passwordSet: At(8, 31),
            created: At(9, 1),
            children: [Child(ObjectKind.BitLockerRecovery), Child(ObjectKind.Container), Child(ObjectKind.Contact), Child(ObjectKind.Unknown)]);

        Assert.Equal(QuarantineDeleteBlocks.None, QuarantineDeleteRules.BlocksOf(candidate));
    }

    [Theory]
    [InlineData(QuarantineProtection.Protected, QuarantineDeleteBlocks.Protected)]
    [InlineData(QuarantineProtection.Unreadable, QuarantineDeleteBlocks.ProtectionUnreadable)]
    public void Protection_BlocksTheAccount_AndItsChildren(QuarantineProtection protection, QuarantineDeleteBlocks expected)
    {
        Assert.Equal(expected, QuarantineDeleteRules.BlocksOf(Candidate(protection: protection)));
        var childBlock = protection == QuarantineProtection.Protected
            ? QuarantineDeleteBlocks.ChildProtected
            : QuarantineDeleteBlocks.ChildProtectionUnreadable;
        Assert.Equal(childBlock, QuarantineDeleteRules.BlocksOf(Candidate(children: [Child(ObjectKind.BitLockerRecovery, protection)])));
    }

    [Theory]
    [InlineData(ObjectKind.User)]
    [InlineData(ObjectKind.InetOrgPerson)]
    [InlineData(ObjectKind.Computer)]
    [InlineData(ObjectKind.Group)]
    [InlineData(ObjectKind.ManagedServiceAccount)]
    [InlineData(ObjectKind.GroupManagedServiceAccount)]
    public void AnAccountAsAChild_Blocks(ObjectKind kind) =>
        Assert.Equal(QuarantineDeleteBlocks.ChildAccount, QuarantineDeleteRules.BlocksOf(Candidate(children: [Child(kind)])));

    [Fact]
    public void Privileged_Blocks() =>
        Assert.Equal(QuarantineDeleteBlocks.Privileged, QuarantineDeleteRules.BlocksOf(Candidate(privileged: true)));

    [Fact]
    public void LogonAndPasswordOnOrAfterTheNoteDay_Block_CreationOnlyAfterIt()
    {
        Assert.Equal(QuarantineDeleteBlocks.LogonSinceNote, QuarantineDeleteRules.BlocksOf(Candidate(logon: At(9, 1))));
        Assert.Equal(QuarantineDeleteBlocks.PasswordSetSinceNote, QuarantineDeleteRules.BlocksOf(Candidate(passwordSet: At(9, 1))));
        Assert.Equal(QuarantineDeleteBlocks.None, QuarantineDeleteRules.BlocksOf(Candidate(created: At(9, 1))));
        Assert.Equal(QuarantineDeleteBlocks.CreatedAfterNote, QuarantineDeleteRules.BlocksOf(Candidate(created: At(9, 2))));
    }

    [Fact]
    public void TheExactLogonCounts_OnceItWasRead()
    {
        var candidate = Candidate(logon: At(8, 1));

        Assert.Equal(QuarantineDeleteBlocks.None, QuarantineDeleteRules.BlocksOf(candidate.WithExactLastLogon(null)));
        Assert.Equal(QuarantineDeleteBlocks.LogonSinceNote, QuarantineDeleteRules.BlocksOf(candidate.WithExactLastLogon(At(12, 1))));
    }

    [Fact]
    public void TheDaysAreThoseOfTheOperatorsTimeZone()
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("plus2", TimeSpan.FromHours(2), "plus2", "plus2");
        var lateEvening = At(8, 31, 23, 30); // already 1 September in the operator's zone

        Assert.Equal(QuarantineDeleteBlocks.None, QuarantineDeleteRules.BlocksOf(Candidate(logon: lateEvening)));
        Assert.Equal(QuarantineDeleteBlocks.LogonSinceNote, QuarantineDeleteRules.BlocksOf(Candidate(logon: lateEvening, zone: zone)));
    }

    [Fact]
    public void SameReadAgain_IsNoChange_AndAnExactLogonIsKept()
    {
        var listed = Candidate(logon: At(8, 1), children: [Child(ObjectKind.BitLockerRecovery)]);

        Assert.False(QuarantineDeleteRules.HasChanged(listed, Candidate(logon: At(8, 1), children: [Child(ObjectKind.BitLockerRecovery)])));
        Assert.False(QuarantineDeleteRules.HasChanged(listed.WithExactLastLogon(At(8, 2)), listed));
    }

    [Fact]
    public void WhatCountsAsAChange()
    {
        var listed = Candidate(logon: At(8, 1), children: [Child(ObjectKind.BitLockerRecovery)]);
        var same = listed;

        Assert.True(QuarantineDeleteRules.HasChanged(listed, null));
        Assert.True(QuarantineDeleteRules.HasChanged(listed, same with { ObjectGuid = Guid.NewGuid() }));
        Assert.True(QuarantineDeleteRules.HasChanged(listed, same with
        {
            Account = same.Account with { DistinguishedName = "CN=Jan Sąsiad,OU=IT,DC=contoso,DC=test" },
        }));
        Assert.True(QuarantineDeleteRules.HasChanged(listed, same with
        {
            Account = same.Account with { Control = UserAccountControl.NormalAccount },
        }));
        Assert.True(QuarantineDeleteRules.HasChanged(listed, same with
        {
            Account = same.Account with { Descriptions = ["x [Sternik AD quarantine 2026-09-01]."] },
        }));
        Assert.True(QuarantineDeleteRules.HasChanged(listed, same.WithExactLastLogon(At(12, 1))));
        Assert.True(QuarantineDeleteRules.HasChanged(listed, same with { Account = same.Account with { IsPrivileged = true } }));
        Assert.True(QuarantineDeleteRules.HasChanged(listed, same with
        {
            Account = same.Account with { ServicePrincipalNames = ["HTTP/app.contoso.test"] },
        }));
        Assert.True(QuarantineDeleteRules.HasChanged(listed, same with { Children = [] }));
        Assert.True(QuarantineDeleteRules.HasChanged(listed, same with
        {
            Children = [Child(ObjectKind.BitLockerRecovery), Child(ObjectKind.BitLockerRecovery, name: "nowe")],
        }));
    }

    [Fact]
    public void AReasonThatWentAway_IsNoChange()
    {
        var listed = Candidate(privileged: true, protection: QuarantineProtection.Protected);

        Assert.False(QuarantineDeleteRules.HasChanged(listed, Candidate()));
    }
}
