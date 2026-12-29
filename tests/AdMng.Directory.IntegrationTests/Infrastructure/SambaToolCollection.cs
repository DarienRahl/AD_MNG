namespace AdMng.Directory.IntegrationTests.Infrastructure;

/// <summary>
/// Tests that change security descriptors or GPOs with <c>samba-tool</c> run alone (after the parallel collections).
/// Members: the ACL delegations test (U4b) and the Group Policy lab tests (access, model, management, administrative
/// templates). The collection was introduced because Adds of other test classes of this process on the shared
/// administrator session failed with ServerUnavailable (LDAP 81) while samba-tool ran - never from another process. The
/// likely cause was in the client: the exit of the samba-tool child sent SIGCHLD into this process, which interrupted
/// libldap's <c>poll()</c> and made it report "server down"; libldap now restarts the wait
/// (<c>OpenLdapTls.EnableRestartOnSignals</c>).
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SambaToolCollection
{
    public const string Name = "SambaTool";
}
