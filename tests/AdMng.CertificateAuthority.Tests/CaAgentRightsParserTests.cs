using AdMng.CertificateAuthority.Tests.FakeCertSrv;
using AdMng.Core.Pki.Ca;

namespace AdMng.CertificateAuthority.Tests;

/// <summary>
/// The enrollment-agent restrictions entry (docs/dev/p-certificate-services.md 3.3): callback ACEs per agent and template with
/// the target SIDs; anything the reader does not understand is <c>NotReadable</c>, never a guess (lab item 4 confirms the layout).
/// </summary>
public sealed class CaAgentRightsParserTests
{
    private const string Agents = "S-1-5-21-1004336348-1177238915-682003330-1201";
    private const string Staff = "S-1-5-21-1004336348-1177238915-682003330-1301";
    private const string Students = "S-1-5-21-1004336348-1177238915-682003330-1302";

    [Fact]
    public void Entries_CarryTheAgent_AllowOrDeny_TheTemplate_AndTheTargets()
    {
        var descriptor = AgentRightsBytes.Descriptor(
            AgentRightsBytes.CallbackAce(true, Agents, [Staff, Students], "PodpisDokumentow"),
            AgentRightsBytes.CallbackAce(false, Agents, [Students], "1.3.6.1.4.1.311.21.8.1.2"),
            AgentRightsBytes.CallbackAce(true, Staff, [], null));

        var restrictions = CaAgentRightsParser.Parse(descriptor);

        Assert.Equal(CaAgentRestrictionState.Entries, restrictions.State);
        Assert.Equal(3, restrictions.Entries.Count);
        Assert.Equal(new CaAgentRestriction(Agents, true, "PodpisDokumentow", [Staff, Students]).AgentSid, restrictions.Entries[0].AgentSid);
        Assert.True(restrictions.Entries[0].Allow);
        Assert.Equal("PodpisDokumentow", restrictions.Entries[0].Template);
        Assert.Equal([Staff, Students], restrictions.Entries[0].TargetSids);
        Assert.False(restrictions.Entries[1].Allow);
        Assert.Equal("1.3.6.1.4.1.311.21.8.1.2", restrictions.Entries[1].Template);
        Assert.Equal([Students], restrictions.Entries[1].TargetSids);
        Assert.Equal(Staff, restrictions.Entries[2].AgentSid);
        Assert.Null(restrictions.Entries[2].Template);
        Assert.Empty(restrictions.Entries[2].TargetSids);
        Assert.Equal("CaAgentRestrictions(Entries, 3 entries)", restrictions.ToString());
        Assert.DoesNotContain("S-1-5", restrictions.Entries[0].ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void PlainAces_AreEveryTemplateForEveryone()
    {
        var restrictions = CaAgentRightsParser.Parse(AgentRightsBytes.Descriptor(AgentRightsBytes.PlainAce(true, Agents), AgentRightsBytes.PlainAce(false, Staff)));

        Assert.Equal(2, restrictions.Entries.Count);
        Assert.True(restrictions.Entries[0].Allow);
        Assert.Null(restrictions.Entries[0].Template);
        Assert.Empty(restrictions.Entries[0].TargetSids);
        Assert.False(restrictions.Entries[1].Allow);
    }

    [Fact]
    public void NoEntry_AnEmptyValue_OrNoDacl_IsNone()
    {
        Assert.Same(CaAgentRestrictions.None, CaAgentRightsParser.Parse((object?)null));
        Assert.Same(CaAgentRestrictions.None, CaAgentRightsParser.Parse(DBNull.Value));
        Assert.Same(CaAgentRestrictions.None, CaAgentRightsParser.Parse(Array.Empty<byte>()));
        var withoutDacl = AgentRightsBytes.Descriptor();
        withoutDacl.AsSpan(16, 4).Clear();
        Assert.Same(CaAgentRestrictions.None, CaAgentRightsParser.Parse(withoutDacl));
    }

    [Fact]
    public void APresentButEmptyDacl_RestrictsTheAgentsToNobody()
    {
        // An empty DACL allows nothing: the CA refuses every request on behalf of another person (0x80094009).
        var restrictions = CaAgentRightsParser.Parse(AgentRightsBytes.Descriptor());

        Assert.Equal(CaAgentRestrictionState.Entries, restrictions.State);
        Assert.Empty(restrictions.Entries);
    }

    [Fact]
    public void AnythingElse_IsNotReadable()
    {
        var good = AgentRightsBytes.Descriptor(AgentRightsBytes.CallbackAce(true, Agents, [Staff], "PodpisDokumentow"));

        Assert.Equal(CaAgentRestrictionState.NotReadable, CaAgentRightsParser.Parse("a string").State);
        Assert.Equal(CaAgentRestrictionState.NotReadable, CaAgentRightsParser.Parse(new byte[] { 1, 2, 3 }).State);
        Assert.Equal(CaAgentRestrictionState.NotReadable, CaAgentRightsParser.Parse(good[..^6]).State);

        var badRevision = (byte[])good.Clone();
        badRevision[0] = 2;
        Assert.Equal(CaAgentRestrictionState.NotReadable, CaAgentRightsParser.Parse(badRevision).State);

        var objectAce = (byte[])good.Clone();
        objectAce[28] = 0x05;
        Assert.Equal(CaAgentRestrictionState.NotReadable, CaAgentRightsParser.Parse(objectAce).State);

        var tooManyTargets = (byte[])good.Clone();
        // The target count follows the ACE header (4), the mask (4) and the agent's SID (8 + 5 × 4 = 28).
        BitConverter.GetBytes(5u).CopyTo(tooManyTargets, 28 + 4 + 4 + 28);
        Assert.Equal(CaAgentRestrictionState.NotReadable, CaAgentRightsParser.Parse(tooManyTargets).State);
    }
}
