using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Model;
using AdMng.Core.Security;
using AdMng.Presentation.PropertySheets;
using AdMng.Presentation.SecurityView;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.SecurityView;

/// <summary>
/// The presentation harness with the descriptors of the sample company (the class defaults, the permission options' sample)
/// and the extended rights of the configuration. The page is built as the property sheet will build it.
/// </summary>
internal sealed class SecurityViewHarness
{
    private SecurityViewHarness(B2Harness b2)
    {
        B2 = b2;
    }

    public B2Harness B2 { get; }

    public FakeDirectorySession Session => B2.Session;

    public SampleCompany Company => B2.Company;

    public string Admins => $"{B2.Builder.DomainSid}-{WellKnownRids.DomainAdmins}";

    // factoryWithConnector: the dialog factory gets the connector, as in the program (the mail schema is the harness's
    // switch for that).
    public static async Task<SecurityViewHarness> CreateAsync(
        string culture = "en-US", bool onDomainController = false, bool factoryWithConnector = false)
    {
        var info = CultureInfo.GetCultureInfo(culture);
        var b2 = onDomainController
            ? await B2Harness.CreateOnDomainControllerAsync(culture: info)
            : await B2Harness.CreateAsync(info, mailSchema: factoryWithConnector);
        b2.Builder.AddPermissionOptionSample(b2.Company);
        b2.Builder.AddAclDefinitions();
        return new SecurityViewHarness(b2);
    }

    public string Sid(string dn) => Session.GetValues(dn, Attr.ObjectSid).Single();

    public Guid AttributeGuid(string ldapName) => Session.Schema.FindAttribute(ldapName)!.SchemaIdGuid;

    /// <summary>Replaces the DACL of an object: <paramref name="extra"/>, then the class default of its kind.</summary>
    public void AddAces(string dn, params FakeAce[] extra)
    {
        var kind = ObjectKinds.FromObjectClasses(Session.GetValues(dn, Attr.ObjectClass).OfType<string>());
        B2.Builder.SetSecurityDescriptor(dn, Admins, [.. extra, .. B2.Builder.DefaultDacl(kind)]);
    }

    public FieldContext Context() => new(B2.Services, B2.Sessions.Current!);

    /// <summary>The page of an object, loaded but not yet read.</summary>
    public async Task<SecurityPageViewModel> PageAsync(string dn, IDirectoryConnector? connector = null)
    {
        var page = new SecurityPageViewModel(Context(), B2.Engines.Csv, connector ?? B2.Connector);
        var obj = await Session.GetAsync(dn, ["distinguishedName", "name", "objectClass"], TestContext.Current.CancellationToken);
        page.Load(obj!);
        return page;
    }

    public async Task<SecurityPageViewModel> OpenAsync(string dn)
    {
        var page = await PageAsync(dn);
        await page.ActivateAsync();
        return page;
    }

    public static FakeAce Allow(int mask, string sid, byte flags = 0, Guid? objectType = null, Guid? inheritedTo = null) =>
        new(objectType is null && inheritedTo is null ? FakeAce.AccessAllowed : FakeAce.AccessAllowedObject, flags, mask, sid, objectType, inheritedTo);

    public static FakeAce Deny(int mask, string sid, byte flags = 0, Guid? objectType = null) =>
        new(objectType is null ? FakeAce.AccessDenied : FakeAce.AccessDeniedObject, flags, mask, sid, objectType);

    /// <summary>The copy an entry of an ancestor has on a descendant.</summary>
    public static FakeAce Inherited(FakeAce entry) => entry with { Flags = (byte)(entry.Flags | SecurityDescriptorAce.InheritedFlag) };
}
