using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Tests.MailAddresses;
using AdMng.Testing;

namespace AdMng.Core.Tests.Batch;

/// <summary>
/// The sample company of the mail tests with a second domain: the root domain's partitions hold both crossRefs, and the
/// global catalog of the root sees the child's objects.
/// </summary>
internal sealed class WizardForest
{
    public WizardForest()
    {
        Bed = new MailTestBed();
        Child = Bed.AddChildDomain();
        Catalog = new FakeGlobalCatalogReader(Bed.Session, Child.Session);
    }

    public MailTestBed Bed { get; }

    public FakeDirectoryBuilder Child { get; }

    public FakeGlobalCatalogReader Catalog { get; }

    public PlanningOptions WithCatalog => new() { ForestReader = Catalog };

    /// <summary>A user of the child domain with the UPN (and, when given, a primary SMTP address).</summary>
    public string AddForeignUser(string upn, string? address = null)
    {
        var dn = Child.AddUser("Obcy", upn.Split('@')[0], attributes: new Dictionary<string, object?> { [Attr.UserPrincipalName] = upn });
        if (address is not null)
        {
            Child.Session.SetValues(dn, Attr.ProxyAddresses, "SMTP:" + address);
        }

        return dn;
    }
}
