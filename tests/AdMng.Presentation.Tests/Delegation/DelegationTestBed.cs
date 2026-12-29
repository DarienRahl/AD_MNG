using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Security;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Delegation;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Presentation.Tests.TestDoubles;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Delegation;

/// <summary>
/// The presentation harness with the delegation sample of the sample company (<c>FakeDirectoryBuilder.Delegation.cs</c>) and
/// the view models as the program creates them.
/// </summary>
internal sealed class DelegationTestBed
{
    private DelegationTestBed(B2Harness b2, DelegationSample sample)
    {
        B2 = b2;
        Sample = sample;
    }

    public B2Harness B2 { get; }

    public DelegationSample Sample { get; }

    public FakeDirectorySession Session => B2.Session;

    public SampleCompany Company => B2.Company;

    public string DomainDn => B2.Session.Info.DefaultNamingContext;

    public ScriptedDialogService Dialogs => B2.Dialogs;

    public static async Task<DelegationTestBed> CreateAsync(string culture = "en-US")
    {
        var b2 = await B2Harness.CreateAsync(CultureInfo.GetCultureInfo(culture));
        var sample = b2.Builder.AddDelegationSample(b2.Company);
        b2.Session.ComputesTokenGroups = true;
        return new DelegationTestBed(b2, sample);
    }

    public DelegationReviewViewModel Review(string? containerDn = null) => B2.Factory.CreateDelegationReview(containerDn);

    /// <summary>A review that was read.</summary>
    public async Task<DelegationReviewViewModel> ReadReviewAsync(string? containerDn = null, bool allObjects = false, bool includeDefaults = false)
    {
        var review = Review(containerDn);
        await review.InitializeAsync();
        review.AllObjects = allObjects;
        review.IncludeDefaults = includeDefaults;
        await review.ReviewCommand.ExecuteAsync(null);
        return review;
    }

    public async Task<DelegateControlViewModel> ControlAsync(string containerDn)
    {
        var wizard = B2.Factory.CreateDelegateControl(containerDn);
        await wizard.InitializeAsync();
        return wizard;
    }

    public async Task AddPrincipalsAsync(DelegateControlViewModel wizard, params string[] dns)
    {
        Dialogs.PickedObjects.Enqueue(dns);
        await wizard.AddPrincipalsCommand.ExecuteAsync(null);
    }

    public static void Check(DelegateControlViewModel wizard, params Core.Delegation.DelegationTask[] tasks)
    {
        foreach (var task in wizard.Tasks)
        {
            task.IsSelected = tasks.Contains(task.Task);
        }
    }

    /// <summary>The explicit entries of the object's DACL, as summary values.</summary>
    public IReadOnlyList<SecurityDescriptorAce> Explicit(string dn)
    {
        var descriptor = (byte[])Session.Snapshot(dn)!.Attributes[Attr.NtSecurityDescriptor][0];
        Assert.True(SecurityDescriptorSummary.TryParse(descriptor, out var summary));
        return [.. summary!.Aces.Where(a => !a.IsInherited)];
    }

    /// <summary>Runs the plan of a preview (and, with <paramref name="undo"/>, its undo).</summary>
    public static async Task ExecuteAsync(ChangePlanPreviewViewModel preview, bool undo = false)
    {
        await preview.ExecuteCommand.ExecuteAsync(null);
        if (undo)
        {
            preview.UndoCommand.Execute(null);
            await preview.ExecuteCommand.ExecuteAsync(null);
        }
    }
}
