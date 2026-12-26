using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Model;
using AdMng.Core.Security;
using AdMng.Presentation.Permissions;
using AdMng.Presentation.PropertySheets;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Permissions;

/// <summary>
/// The presentation harness with the class default DACLs of the sample company and Jan Kowalski as the manager of GG_IT, and
/// the permission boxes as a property sheet will build them.
/// </summary>
internal sealed class PermissionHarness
{
    private PermissionHarness(B2Harness b2, PermissionOptionSample sample)
    {
        B2 = b2;
        Sample = sample;
    }

    public B2Harness B2 { get; }

    public PermissionOptionSample Sample { get; }

    public FakeDirectorySession Session => B2.Session;

    public SampleCompany Company => B2.Company;

    public static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static async Task<PermissionHarness> CreateAsync(string culture = "en-US")
    {
        var b2 = await B2Harness.CreateAsync(CultureInfo.GetCultureInfo(culture));
        var sample = b2.Builder.AddPermissionOptionSample(b2.Company);
        b2.Session.ClearOperations();
        return new PermissionHarness(b2, sample);
    }

    public FieldContext Context() => new(B2.Services, B2.Sessions.Current!);

    /// <summary>A box loaded like the sheet loads it: the sheet's values first, then the box's own read.</summary>
    public async Task<PermissionOptionFieldViewModel> LoadBoxAsync(string dn, PermissionOption option, FieldContext? context = null)
    {
        var field = new PermissionOptionFieldViewModel(context ?? Context(), option);
        await LoadAsync(field, dn);
        return field;
    }

    /// <summary>The manager box of the Managed By page and the check box that follows it.</summary>
    public async Task<(DnFieldViewModel Manager, PermissionOptionFieldViewModel Box, FieldsPageViewModel Page)> LoadManagerPageAsync(string dn)
    {
        var context = Context();
        var manager = new DnFieldViewModel(context, Attr.ManagedBy, [ObjectKind.User, ObjectKind.Contact], showDetails: true);
        var box = new PermissionOptionFieldViewModel(context, PermissionOption.ManagerCanUpdateMembership, manager);
        var page = new FieldsPageViewModel(context, "Pages.ManagedBy", "Managed By", [new FieldSectionViewModel(null, [manager, box])]);
        var obj = await ReadAsync(dn);
        page.Load(obj);
        await page.LoadDetailsAsync(obj, Ct);
        return (manager, box, page);
    }

    public async Task<DirectoryObject> ReadAsync(string dn) =>
        (await Session.GetAsync(dn, [Attr.DistinguishedName, Attr.Name, Attr.ObjectClass, Attr.ManagedBy, Attr.PwdLastSet], Ct))!;

    /// <summary>The state of one option as the reader sees it now.</summary>
    public async Task<PermissionOptionValue> StateAsync(string dn, PermissionOption option) =>
        (await new PermissionOptionReader(Session).ReadAsync(dn, Ct))[option];

    /// <summary>Plans and runs operations without the views (to set up the state a test starts from).</summary>
    public async Task ApplyAsync(string dn, params BatchOperation[] operations)
    {
        var plan = await B2.Planner.PlanAsync(B2.Sessions.Current!, new BatchRequest([dn], operations), null, null, Ct);
        var result = await B2.Executor.ExecuteAsync(B2.Sessions.Current!, plan, null, null, Ct);
        Assert.Equal(0, result.FailedCount);
        Session.ClearOperations();
    }

    /// <summary>The DACL of the object holds these rights for the trustee.</summary>
    public bool HasEntry(string dn, string sid, int mask, Guid? objectType = null)
    {
        var descriptor = (byte[])Session.Snapshot(dn)!.Attributes[Attr.NtSecurityDescriptor][0];
        Assert.True(SecurityDescriptorSummary.TryParse(descriptor, out var summary));
        return summary!.Aces.Any(a => a.Sid == sid && a.ObjectType == objectType && (a.Mask & mask) == mask);
    }

    public string Sid(string dn) => Session.Snapshot(dn)!.ObjectSid!;

    private async Task LoadAsync(PropertyFieldViewModel field, string dn)
    {
        field.Load(await ReadAsync(dn));
        await field.LoadDetailsAsync(Ct);
    }
}
