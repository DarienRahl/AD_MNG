using AdMng.Core.ActiveDirectory;
using AdMng.Core.Security;
using AdMng.Testing;

namespace AdMng.Core.Tests.Security;

/// <summary><em>User cannot change password</em> as two deny entries (docs/dev/p3-copy-user.md 3, 6).</summary>
public sealed class PasswordChangeRightsTests
{
    private const string Owner = "S-1-5-21-1-2-3-512";

    private static byte[] Descriptor(params FakeAce[] aces) => FakeSecurityDescriptor.Build(Owner, Owner, aces);

    private static FakeAce Deny(string sid, Guid? right = null, byte flags = 0, int mask = 0x100) =>
        new(FakeAce.AccessDeniedObject, flags, mask, sid, right ?? ExtendedRights.ChangePassword);

    [Fact]
    public void TheTwoDenyEntries_AreWrittenAndRecognised()
    {
        var before = Descriptor(new FakeAce(FakeAce.AccessAllowedObject, 0, 0x100, PasswordChangeRights.SelfSid, ExtendedRights.ChangePassword));
        Assert.False(PasswordChangeRights.IsForbidden(before));

        var edited = DaclEditor.Apply(before, PasswordChangeRights.Forbid());

        Assert.True(edited.Changed);
        Assert.Equal(2, edited.Applied.Added.Count);
        Assert.True(PasswordChangeRights.IsForbidden(edited.Descriptor));
        Assert.All(PasswordChangeRights.DenyEntries, e => Assert.Equal(AceQualifier.Deny, e.Qualifier));
        Assert.Equal(["S-1-5-10", "S-1-1-0"], PasswordChangeRights.DenyEntries.Select(e => e.TrusteeSid));
        Assert.Equal(new Guid("ab721a53-1e2f-11d0-9819-00aa0040529b"), PasswordChangeRights.DenyEntries[0].ObjectType);
    }

    [Theory]
    [InlineData("S-1-5-10", true)]
    [InlineData("S-1-1-0", true)]
    [InlineData("S-1-5-11", false)]
    public void ADenyForSelfOrEveryone_IsEnough(string trustee, bool forbidden)
    {
        Assert.Equal(forbidden, PasswordChangeRights.IsForbidden(Descriptor(Deny(trustee))));
    }

    [Fact]
    public void OtherEntries_DoNotCount()
    {
        Assert.False(PasswordChangeRights.IsForbidden(Descriptor(Deny(PasswordChangeRights.SelfSid, ExtendedRights.ResetPassword))));
        Assert.False(PasswordChangeRights.IsForbidden(Descriptor(Deny(PasswordChangeRights.SelfSid, mask: 0x20))));
        Assert.False(PasswordChangeRights.IsForbidden(Descriptor(Deny(PasswordChangeRights.SelfSid, flags: 0x0A))));
        Assert.False(PasswordChangeRights.IsForbidden(Descriptor(FakeAce.ExtendedRight(PasswordChangeRights.SelfSid, ExtendedRights.ChangePassword))));
    }

    [Fact]
    public void AnUnreadableDescriptor_IsUnknown()
    {
        Assert.Null(PasswordChangeRights.IsForbidden((byte[]?)null));
        Assert.Null(PasswordChangeRights.IsForbidden(new byte[] { 1, 0, 0 }));
    }
}
