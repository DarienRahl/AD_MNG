using AdMng.Core.Pki;
using AdMng.Core.Pki.Ca;
using AdMng.Core.PrivilegedAccess;

namespace AdMng.Core.Tests.Pki;

/// <summary>
/// The CA's enrollment-agent restrictions decided per person (docs/dev/p-certificate-services.md 3.3): allowed, excluded (a row
/// error before any submit), no restrictions (the P1 ESC3 note) and not checked (the operator may not read them, or the SIDs
/// are not known). Restrictions name agents, templates and groups – deny entries win.
/// </summary>
public sealed class EnrollmentAgentRestrictionCheckTests
{
    private const string Domain = "S-1-5-21-3623811015-3361044348-30300820";
    private const string Agent = Domain + "-1500";
    private const string AgentsGroup = Domain + "-1501";
    private const string OtherAgent = Domain + "-1502";
    private const string Person = Domain + "-2101";
    private const string StaffGroup = Domain + "-1600";
    private const string BoardGroup = Domain + "-1601";
    private const string Template = "Podpis-Dokumentów";
    private const string TemplateOid = "1.3.6.1.4.1.311.21.8.4823519.1237865.8352142.2814157.6720531.42.1.61";

    private static readonly HashSet<string> AgentSids = new(StringComparer.OrdinalIgnoreCase) { Agent, AgentsGroup };
    private static readonly HashSet<string> StaffMember = new(StringComparer.OrdinalIgnoreCase) { Person, StaffGroup, BoardGroup };
    private static readonly HashSet<string> Outsider = new(StringComparer.OrdinalIgnoreCase) { Domain + "-2200", Domain + "-513" };

    [Fact]
    public void NoRestrictions_AndNotReadable_AreTheirOwnVerdicts()
    {
        Assert.Equal(AgentRestrictionVerdict.NoRestrictions, Decide(CaAgentRestrictions.None, StaffMember));
        Assert.Equal(AgentRestrictionVerdict.NotChecked, Decide(CaAgentRestrictions.NotReadable, StaffMember));
    }

    [Fact]
    public void AnAllowEntryForTheAgentsGroup_AllowsTheStaffGroup_AndExcludesEveryoneElse()
    {
        var restrictions = Entries(new CaAgentRestriction(AgentsGroup, true, Template, [StaffGroup]));

        Assert.Equal(AgentRestrictionVerdict.Allowed, Decide(restrictions, StaffMember));
        Assert.Equal(AgentRestrictionVerdict.Excluded, Decide(restrictions, Outsider));
    }

    [Fact]
    public void TheTemplate_IsNamedByCn_ByOid_OrByNone()
    {
        Assert.Equal(AgentRestrictionVerdict.Allowed, Decide(Entries(new CaAgentRestriction(Agent, true, "podpis-dokumentów", [StaffGroup])), StaffMember));
        Assert.Equal(AgentRestrictionVerdict.Allowed, Decide(Entries(new CaAgentRestriction(Agent, true, TemplateOid, [StaffGroup])), StaffMember));
        Assert.Equal(AgentRestrictionVerdict.Allowed, Decide(Entries(new CaAgentRestriction(Agent, true, null, [StaffGroup])), StaffMember));
        Assert.Equal(AgentRestrictionVerdict.Excluded, Decide(Entries(new CaAgentRestriction(Agent, true, "Inny-Szablon", [StaffGroup])), StaffMember));
    }

    [Fact]
    public void AnEntryForAnotherAgent_DoesNotApply()
    {
        var restrictions = Entries(new CaAgentRestriction(OtherAgent, true, Template, [StaffGroup]));

        Assert.Equal(AgentRestrictionVerdict.Excluded, Decide(restrictions, StaffMember));
    }

    [Fact]
    public void EveryoneAndAuthenticatedUsers_AndEmptyTargets_NameEveryPerson()
    {
        Assert.Equal(AgentRestrictionVerdict.Allowed, Decide(Entries(new CaAgentRestriction(Agent, true, Template, [])), Outsider));
        Assert.Equal(AgentRestrictionVerdict.Allowed,
            Decide(Entries(new CaAgentRestriction(Agent, true, Template, [PrivilegedGroupCatalog.EveryoneSid])), Outsider));
        Assert.Equal(AgentRestrictionVerdict.Allowed,
            Decide(Entries(new CaAgentRestriction(PrivilegedGroupCatalog.AuthenticatedUsersSid, true, Template, [PrivilegedGroupCatalog.AuthenticatedUsersSid])), Outsider));
    }

    [Fact]
    public void ADenyEntry_WinsOverAnAllowEntry()
    {
        var restrictions = Entries(
            new CaAgentRestriction(AgentsGroup, true, null, [PrivilegedGroupCatalog.EveryoneSid]),
            new CaAgentRestriction(Agent, false, Template, [BoardGroup]));

        Assert.Equal(AgentRestrictionVerdict.Excluded, Decide(restrictions, StaffMember));
        Assert.Equal(AgentRestrictionVerdict.Allowed, Decide(restrictions, Outsider));
    }

    [Fact]
    public void WithoutTheAgentsOrThePersonsSids_TheEntriesAreNotChecked()
    {
        var restrictions = Entries(new CaAgentRestriction(AgentsGroup, true, Template, [StaffGroup]));

        Assert.Equal(AgentRestrictionVerdict.NotChecked,
            EnrollmentAgentRestrictionCheck.Decide(restrictions, new HashSet<string>(), Template, TemplateOid, StaffMember));
        Assert.Equal(AgentRestrictionVerdict.NotChecked,
            EnrollmentAgentRestrictionCheck.Decide(restrictions, AgentSids, Template, TemplateOid, new HashSet<string>()));
        Assert.Equal(AgentRestrictionVerdict.NoRestrictions,
            EnrollmentAgentRestrictionCheck.Decide(CaAgentRestrictions.None, new HashSet<string>(), Template, null, new HashSet<string>()));
    }

    [Fact]
    public void Sids_AreComparedWithoutCase()
    {
        var restrictions = Entries(new CaAgentRestriction(AgentsGroup.ToLowerInvariant(), true, Template, [StaffGroup.ToLowerInvariant()]));
        var person = new HashSet<string>(StringComparer.Ordinal) { Person, StaffGroup };

        Assert.Equal(AgentRestrictionVerdict.Allowed, EnrollmentAgentRestrictionCheck.Decide(restrictions, AgentSids, Template, TemplateOid, person));
    }

    private static AgentRestrictionVerdict Decide(CaAgentRestrictions restrictions, IReadOnlySet<string> person) =>
        EnrollmentAgentRestrictionCheck.Decide(restrictions, AgentSids, Template, TemplateOid, person);

    private static CaAgentRestrictions Entries(params CaAgentRestriction[] entries) =>
        new(CaAgentRestrictionState.Entries) { Entries = entries };
}
