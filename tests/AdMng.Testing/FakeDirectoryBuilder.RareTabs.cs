using AdMng.Core.ActiveDirectory;

namespace AdMng.Testing;

/// <summary>
/// Sample data of the rarer ADUC tabs (design note docs/dev/p6-aduc-tabs.md): a dial-in user with a callback, a static
/// address and routes, UNIX groups and accounts, and a read-only domain controller with its replication lists. The builder
/// needs <see cref="FakeSchema.CreateWithRareTabs"/>.
/// </summary>
public sealed partial class FakeDirectoryBuilder
{
    /// <summary>A builder whose schema has the rare tab attributes.</summary>
    public static FakeDirectoryBuilder WithRareTabs(TimeProvider? timeProvider = null)
    {
        var info = FakeDirectorySession.CreateInfo(DefaultDomain);
        return new FakeDirectoryBuilder(timeProvider: timeProvider, info: info, schema: FakeSchema.CreateWithRareTabs(info.SchemaNamingContext));
    }

    /// <summary>Adds the objects of <see cref="RareTabsSample"/> below <c>OU=Rzadkie</c>.</summary>
    public RareTabsSample AddRareTabsSample()
    {
        var ou = AddOu("Rzadkie");
        var administrators = AddBuiltinGroup("Administrators", "S-1-5-32-544");
        var accountOperators = AddBuiltinGroup("Account Operators", "S-1-5-32-548");
        var serverOperators = AddBuiltinGroup("Server Operators", "S-1-5-32-549");
        var backupOperators = AddBuiltinGroup("Backup Operators", "S-1-5-32-551");
        var allowed = AddGroup("Allowed RODC Password Replication Group", UsersDn, GroupScope.DomainLocal,
            attributes: new Dictionary<string, object?> { [Attr.ObjectSid] = $"{DomainSid}-571" });
        var denied = AddGroup("Denied RODC Password Replication Group", UsersDn, GroupScope.DomainLocal,
            attributes: new Dictionary<string, object?> { [Attr.ObjectSid] = $"{DomainSid}-572" });

        var unixUsers = AddGroup("linux-użytkownicy", ou, attributes: new Dictionary<string, object?> { [Attr.GidNumber] = 10000 });
        var unixAdmins = AddGroup("linux-administratorzy", ou, attributes: new Dictionary<string, object?> { [Attr.GidNumber] = 10001 });
        var plain = AddGroup("GG_Bez_GID", ou);

        var unixUser = AddUser("Józef", "Żółkiewski", ou, new Dictionary<string, object?>
        {
            [Attr.UidNumber] = 20001,
            [Attr.GidNumber] = 10000,
            [Attr.UnixHomeDirectory] = "/home/jozef.zolkiewski",
            [Attr.LoginShell] = "/bin/bash",
        });
        AddMembers(unixUsers, unixUser);
        AddMembers(unixAdmins, unixUser);
        AddMembers(plain, unixUser);
        var otherUser = AddUser("Zofia", "Łęcka", ou, new Dictionary<string, object?> { [Attr.UidNumber] = 20002, [Attr.GidNumber] = 10000 });

        var dialInUser = AddUser("Błażej", "Śliwiński", ou, new Dictionary<string, object?>
        {
            [Attr.AllowDialin] = true,
            [Attr.RadiusServiceType] = 4,
            [Attr.RadiusCallbackNumber] = "+48 22 000 00 00",
            [Attr.RadiusFramedIpAddress] = -1062731519,
            [Attr.RadiusFramedRoute] = new[] { "10.20.0.0/16 0.0.0.0 1", "nietypowy wpis" },
        });

        var cachedUser = AddUser("Grażyna", "Kąkol", ou);
        var cachedComputer = AddComputer("FIL-PC01", ou);
        var rodc = AddComputer("FIL-RODC01", DomainControllersDn, new Dictionary<string, object?>
        {
            [Attr.UserAccountControl] = (int)(UserAccountControl.WorkstationTrustAccount
                | UserAccountControl.TrustedToAuthForDelegation | UserAccountControl.PartialSecretsAccount),
            [Attr.PrimaryGroupId] = WellKnownRids.ReadOnlyDomainControllers,
        });
        Session.SetValues(rodc, Attr.RevealOnDemandGroup, allowed);
        Session.SetValues(rodc, Attr.NeverRevealGroup, administrators, accountOperators, serverOperators, backupOperators, denied);
        Session.SetValues(rodc, Attr.RevealedList, cachedUser, cachedComputer);

        return new RareTabsSample(
            ou, dialInUser, unixUser, otherUser, unixUsers, unixAdmins, plain, rodc, cachedUser, cachedComputer,
            allowed, denied, administrators, accountOperators, serverOperators, backupOperators);
    }

    /// <summary>A group of CN=Builtin with its well-known SID.</summary>
    public string AddBuiltinGroup(string name, string sid) =>
        AddGroup(name, BuiltinDn, GroupScope.BuiltinLocal,
            attributes: new Dictionary<string, object?> { [Attr.ObjectSid] = sid, [Attr.IsCriticalSystemObject] = true });
}

/// <summary>DNs of the objects of <see cref="FakeDirectoryBuilder.AddRareTabsSample"/>.</summary>
public sealed record RareTabsSample(
    string Ou,
    string DialInUser,
    string UnixUser,
    string OtherUnixUser,
    string UnixUsersGroup,
    string UnixAdminsGroup,
    string GroupWithoutGid,
    string Rodc,
    string CachedUser,
    string CachedComputer,
    string AllowedGroup,
    string DeniedGroup,
    string Administrators,
    string AccountOperators,
    string ServerOperators,
    string BackupOperators);
