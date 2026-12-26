using System.Globalization;
using System.Resources;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Batch.Copying;
using AdMng.Core.Batch.Creation;
using AdMng.Core.Directory;
using AdMng.Core.Security;
using AdMng.Presentation.Changes;
using AdMng.Presentation.CopyUser;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Services;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Tests.TestDoubles;
using AdMng.Testing;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Tests.CopyUser;

/// <summary>
/// "Copy user" (docs/dev/p3-copy-user.md 7–9) over the real engines and the fake directory: what the window takes from the
/// template, the names, the password, the change plan and the close question.
/// </summary>
public sealed class CopyUserViewModelTests
{
    private const string Typed = "Nowe!Haslo2026";

    private static readonly CultureInfo Polish = CultureInfo.GetCultureInfo("pl-PL");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static IReadOnlyList<string> Names(IEnumerable<CopyAttributeViewModel> attributes) => [.. attributes.Select(a => a.Attribute)];

    private static void Type(CopyUserViewModel window, string password, string? confirmation = null)
    {
        window.PasswordInput = new FakePasswordInput(password);
        window.ConfirmPasswordInput = new FakePasswordInput(confirmation ?? password);
    }

    private static string PlannedUpn(ChangePlanPreviewViewModel preview) => preview.Plan.Objects.Single().Changes
        .Single(c => c.Action == ChangeAction.Create).Attributes.Single(a => a.Attribute == Attr.UserPrincipalName).NewValues.Single();

    private static Task UseProfileAsync(CopyUserTestBed bed, string upnRule, string? upnSuffix = null)
    {
        var profile = new BulkCreateProfile
        {
            Id = "sufiks",
            Name = "Sufiksy",
            Kind = Core.Model.ObjectKind.User,
            Rules = [new(Attr.Cn, "{givenName} {sn}", false), new(Attr.SamAccountName, "{givenName|sam|lower}.{sn|sam|lower}", false), new(Attr.UserPrincipalName, upnRule, false)],
            UpnSuffix = upnSuffix,
        };
        return bed.Harness.Settings.UpdateAsync(s =>
        {
            s.BulkCreate.Profiles.Add(profile);
            s.BulkCreate.LastProfileIds["User"] = profile.Id;
        }, Ct);
    }

    private static async Task<ChangePlanPreviewViewModel> NextAsync(CopyUserViewModel window)
    {
        await window.NextCommand.ExecuteAsync(null);
        Assert.True(window.IsPreviewStep, window.Status.Current.Message);
        return Assert.IsType<ChangePlanPreviewViewModel>(window.Preview);
    }

    [Fact]
    public async Task Opening_ShowsTheTemplate_AndWhatIsCopied()
    {
        var bed = await CopyUserTestBed.CreateAsync();
        using var window = bed.Create();
        Assert.Equal("Copy user", window.WindowTitle);
        Assert.False(window.CanEdit);
        Assert.False(window.NextCommand.CanExecute(null));

        await window.InitializeAsync();

        Assert.True(window.CanEdit);
        Assert.Equal("Copy user: Anna Nowak", window.WindowTitle);
        Assert.Equal("anna.nowak", window.TemplateLogonName);
        Assert.Equal(bed.Harness.Company.ItOu, window.ContainerDn);
        Assert.Equal(window.TemplatePath, window.ContainerPath);
        Assert.Equal("firma.pl", window.UpnSuffix);
        Assert.Contains("contoso.test", window.UpnSuffixes);
        Assert.False(window.AccountDisabled);
        Assert.True(window.MustChangePassword);
        Assert.True(window.HasExpiry);
        Assert.Equal(new DateTime(2027, 6, 30), window.ExpiryDate);
        Assert.Empty(window.GivenName);
        Assert.Empty(window.SamAccountName);
        Assert.False(window.HasGeneratedPassword);

        var names = Names(window.Attributes);
        Assert.Contains(Attr.Department, names);
        Assert.Contains(Attr.Manager, names);
        Assert.Contains(Attr.HomeDirectory, names);
        Assert.All(window.Attributes, a => Assert.True(a.IsSelected));
        Assert.All(window.Attributes, a => Assert.NotEmpty(a.Label));
        Assert.Equal("Jan Kowalski", window.Attributes.Single(a => a.Attribute == Attr.Manager).TemplateValue);

        var skipped = window.Skipped.Select(s => s.Attribute).ToList();
        Assert.DoesNotContain(Attr.Mail, names);
        Assert.DoesNotContain(Attr.EmployeeId, names);
        Assert.All(window.Skipped, s => Assert.NotEmpty(s.Reason));
        Assert.DoesNotContain(Attr.Department, skipped);

        // The protected group is unchecked, with a note; the others are checked.
        Assert.False(window.Groups.Single(g => g.Name == "GG_Admini_Serwerów").IsSelected);
        Assert.NotNull(window.Groups.Single(g => g.Name == "GG_Admini_Serwerów").Note);
        Assert.True(window.Groups.Single(g => g.Name == "GG_Projekt_Żółw").IsSelected);
        Assert.True(window.Groups.Single(g => g.IsPrimary).Group.IsDomainUsers);
        Assert.False(window.Groups.Single(g => g.IsPrimary).CanSelect);

        // At rest: what is copied, and no findings before a name is typed.
        Assert.Equal(
            $"Copying “Anna Nowak”: attributes: {window.Attributes.Count}, groups: {window.Groups.Count(g => g.CanSelect && g.IsSelected)}.",
            window.Status.Current.Message);
        Assert.False(window.HasErrors);
    }

    [Fact]
    public async Task TheNames_FollowTheRules_AndTheCopiedValuesShowTheNewLogonName()
    {
        var bed = await CopyUserTestBed.CreateAsync();
        using var window = await bed.OpenAsync();

        await CopyUserTestBed.EnterNameAsync(window);

        Assert.Equal("Zofia Żak", window.FullName);
        Assert.Equal("Zofia Żak", window.DisplayName);
        Assert.Equal("zofia.zak", window.SamAccountName);
        Assert.Equal("zofia.zak", window.UpnPrefix);
        Assert.Equal("firma.pl", window.UpnSuffix);
        Assert.False(window.HasErrors, string.Join(" | ", window.Messages.Select(m => m.Text)));
        var home = window.Attributes.Single(a => a.Attribute == Attr.HomeDirectory);
        Assert.Equal(@"\\fs01\home$\anna.nowak", home.TemplateValue);
        Assert.Equal(@"\\fs01\home$\zofia.zak", home.NewValue);
        Assert.Null(home.Note);

        // A profile folder without the logon name is the same for both: said, not blocked.
        var profile = window.Attributes.Single(a => a.Attribute == Attr.ProfilePath);
        Assert.Equal(profile.TemplateValue, profile.NewValue);
        Assert.NotNull(profile.Note);
        Assert.Contains(window.Messages, m => m.Severity == IssueSeverity.Warning && m.Text == profile.Note);
        Assert.False(window.HasErrors);

        // Emptying the name empties the computed fields again.
        window.Surname = string.Empty;
        window.GivenName = string.Empty;
        await window.PendingComputation;
        Assert.Empty(window.SamAccountName);
        Assert.Empty(window.FullName);
        Assert.Empty(home.NewValue);
    }

    [Fact]
    public async Task TypedNames_Win_AndAnEmptiedFieldFollowsTheRulesAgain()
    {
        var bed = await CopyUserTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        await CopyUserTestBed.EnterNameAsync(window);

        window.SamAccountName = "zzak";
        await window.PendingComputation;

        // The UPN rule refers to the logon name, so it follows the typed one.
        Assert.Equal("zzak", window.SamAccountName);
        Assert.Equal("zzak", window.UpnPrefix);

        window.Surname = "Żółtowska";
        await window.PendingComputation;
        Assert.Equal("zzak", window.SamAccountName);
        Assert.Equal("Zofia Żółtowska", window.FullName);

        window.FullName = "Zosia Ż.";
        window.UpnSuffix = "contoso.com";
        await window.PendingComputation;
        Assert.Equal("Zosia Ż.", window.FullName);
        Assert.Equal("contoso.com", window.UpnSuffix);

        window.SamAccountName = string.Empty;
        await window.PendingComputation;
        Assert.Equal("zofia.zoltowska", window.SamAccountName);
        Assert.Equal("contoso.com", window.UpnSuffix);
    }

    [Fact]
    public async Task ASuffixOutsideTheForest_WrittenByARule_StaysAWarning_UpToThePlan()
    {
        var bed = await CopyUserTestBed.CreateAsync();
        await UseProfileAsync(bed, upnRule: "{sAMAccountName}@literowka.example");
        using var window = await bed.OpenAsync();
        var warning = "The UPN suffix is neither a domain of the forest nor one of its UPN suffixes.";

        await CopyUserTestBed.EnterNameAsync(window);
        Assert.Equal("literowka.example", window.UpnSuffix);
        Assert.Contains("literowka.example", window.UpnSuffixes);
        Assert.Contains(window.Messages, m => m.Text == warning);

        // The next check keeps it: the suffix shown in the list is not one the forest has.
        window.Initials = "Z";
        await window.PendingComputation;
        Assert.Contains(window.Messages, m => m.Text == warning);

        Type(window, Typed);
        var preview = await NextAsync(window);
        Assert.Contains(preview.Plan.Objects.Single().Issues, i => i.Code == BulkCreateIssueCodes.UpnSuffixNotInForest);
        Assert.Equal("zofia.zak@literowka.example", PlannedUpn(preview));
    }

    [Fact]
    public async Task AProfileSuffixOutsideTheForest_GivesWayToTheDomain_UntilOneIsPicked()
    {
        var bed = await CopyUserTestBed.CreateAsync();
        bed.Session.SetValues(bed.Template, Attr.UserPrincipalName, "anna.nowak@obce.example");
        await UseProfileAsync(bed, upnRule: "{sAMAccountName}", upnSuffix: "literowka.example");
        using var window = await bed.OpenAsync();
        Assert.Equal("contoso.test", window.UpnSuffix);
        Assert.DoesNotContain("literowka.example", window.UpnSuffixes);

        await CopyUserTestBed.EnterNameAsync(window);

        var warning = "The naming profile's UPN suffix “literowka.example” is not in this forest, so “contoso.test” is used.";
        Assert.Contains(window.Messages, m => m.Severity == IssueSeverity.Warning && m.Text == warning);
        Assert.Equal("contoso.test", window.UpnSuffix);
        Type(window, Typed);
        var preview = await NextAsync(window);
        Assert.Equal("zofia.zak@contoso.test", PlannedUpn(preview));
        Assert.Contains(preview.Plan.Objects.Single().Issues, i => i.Code == UserCopyIssueCodes.ProfileUpnSuffixMissing);
        window.BackCommand.Execute(null);

        window.UpnSuffix = "firma.pl";
        await window.PendingComputation;
        Assert.DoesNotContain(window.Messages, m => m.Text == warning);
    }

    [Fact]
    public async Task ATypedAddress_IsShownAlone_AndAPickedSuffixTakesThePlaceOfItsOwn()
    {
        var bed = await CopyUserTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        await CopyUserTestBed.EnterNameAsync(window);

        window.UpnPrefix = "zosia@firma.pl";
        await window.PendingComputation;
        Assert.Equal("zosia@firma.pl", window.UpnPrefix);
        Assert.Empty(window.UpnSuffix);
        Type(window, Typed);
        Assert.Equal("zosia@firma.pl", PlannedUpn(await NextAsync(window)));
        window.BackCommand.Execute(null);
        await window.PendingComputation;

        // Picking a suffix cuts the typed one off.
        window.UpnSuffix = "contoso.com";
        await window.PendingComputation;
        Assert.Equal("zosia", window.UpnPrefix);
        Assert.Equal("contoso.com", window.UpnSuffix);
        Type(window, Typed);
        Assert.Equal("zosia@contoso.com", PlannedUpn(await NextAsync(window)));
        window.BackCommand.Execute(null);
        await window.PendingComputation;

        // Typing an address again, after a pick: it is shown alone and used as it is; without it the pick is back.
        window.UpnPrefix = "zosia@obce.example";
        await window.PendingComputation;
        Assert.Empty(window.UpnSuffix);
        Assert.DoesNotContain("obce.example", window.UpnSuffixes);
        window.UpnPrefix = "zosia";
        await window.PendingComputation;
        Assert.Equal("contoso.com", window.UpnSuffix);
        Type(window, Typed);
        Assert.Equal("zosia@contoso.com", PlannedUpn(await NextAsync(window)));
    }

    [Fact]
    public async Task AManagerThatIsNotFound_HasNoNewValue()
    {
        var bed = await CopyUserTestBed.CreateAsync();
        bed.Session.SetValues(bed.Template, Attr.Manager, "CN=Szef," + bed.Harness.Company.ItOu);
        using var window = await bed.OpenAsync();
        var manager = window.Attributes.Single(a => a.Attribute == Attr.Manager);

        await CopyUserTestBed.EnterNameAsync(window);

        Assert.Equal("Szef", manager.TemplateValue);
        Assert.Empty(manager.NewValue);
        Type(window, Typed);
        var preview = await NextAsync(window);
        Assert.DoesNotContain(preview.Plan.Objects.Single().Changes, c => c.Attributes.Any(a => a.Attribute == Attr.Manager));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task ClosingDuringTheExecution_SaysThatTheAccountExists(bool viaPreview, bool generated)
    {
        var bed = await CopyUserTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        await CopyUserTestBed.EnterNameAsync(window);
        if (generated)
        {
            window.GeneratePasswordCommand.Execute(null);
        }
        else
        {
            Type(window, Typed);
        }

        var preview = await NextAsync(window);
        var closed = new List<bool?>();
        window.CloseRequested += (_, result) => closed.Add(result);
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bed.Session.BeforeOperationAsync = async operation =>
        {
            if (operation.Kind == FakeOperationKind.Add)
            {
                held.TrySetResult();
                await release.Task;
            }
        };
        bed.Harness.Dialogs.CloseAnswers.Enqueue(CloseAnswer.StopAndClose);
        if (generated)
        {
            bed.Harness.Dialogs.ConfirmAnswers.Enqueue(true);
        }

        var execution = preview.ExecuteCommand.ExecuteAsync(null);
        Task closing;
        try
        {
            await held.Task.WaitAsync(TimeSpan.FromSeconds(20), Ct);
            closing = viaPreview ? preview.CloseCommand.ExecuteAsync(null) : window.CancelCommand.ExecuteAsync(null);
            Assert.Single(bed.Harness.Dialogs.CloseQuestions);
            Assert.Empty(closed);
        }
        finally
        {
            release.TrySetResult();
        }

        await closing.WaitAsync(TimeSpan.FromSeconds(20), Ct);
        await execution.WaitAsync(TimeSpan.FromSeconds(30), Ct);

        Assert.NotNull(window.CreatedDn);
        Assert.Equal([true], closed);
    }

    [Fact]
    public async Task ATakenName_IsAnError_AndNothingIsPlanned()
    {
        var bed = await CopyUserTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        await CopyUserTestBed.EnterNameAsync(window);
        window.SamAccountName = "anna.nowak";
        await window.PendingComputation;

        Assert.True(window.HasErrors);
        Assert.Contains(window.Messages, m => m.Severity == IssueSeverity.Error);
        Type(window, Typed);
        await window.NextCommand.ExecuteAsync(null);

        Assert.True(window.IsDetailsStep);
        Assert.Null(window.Preview);
        Assert.Equal(PageStatusKind.Attention, window.Status.Current.Kind);
        Assert.StartsWith("Nothing was created: ", window.Status.Current.Message, StringComparison.Ordinal);
        Assert.Empty(bed.Session.Writes);
    }

    [Fact]
    public async Task UncheckedAttributesAndGroups_AreLeftOut()
    {
        var bed = await CopyUserTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        await CopyUserTestBed.EnterNameAsync(window);
        window.Attributes.Single(a => a.Attribute == Attr.Department).IsSelected = false;
        window.Attributes.Single(a => a.Attribute == Attr.Manager).IsSelected = false;
        window.Groups.Single(g => g.Name == "GG_Projekt_Żółw").IsSelected = false;
        await window.PendingComputation;
        Type(window, Typed);

        var preview = await NextAsync(window);

        var changes = preview.Plan.Objects.Single().Changes;
        var create = changes.Single(c => c.Action == ChangeAction.Create);
        Assert.DoesNotContain(create.Attributes, a => a.Attribute == Attr.Department);
        Assert.Contains(create.Attributes, a => a.Attribute == Attr.Company);
        Assert.DoesNotContain(changes, c => c.Attributes.Any(a => a.Attribute == Attr.Manager));
        var groups = changes.Where(c => c.Action == ChangeAction.AddMember).Select(c => c.TargetDn).ToList();
        Assert.Contains(bed.Harness.Company.GroupIt, groups);
        Assert.DoesNotContain(bed.ProjectGroup, groups);
        Assert.DoesNotContain(bed.ProtectedGroup, groups);
    }

    [Fact]
    public async Task TheTypedPassword_IsReadOnce_AndChecked()
    {
        var bed = await CopyUserTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        await CopyUserTestBed.EnterNameAsync(window);

        Type(window, string.Empty);
        await window.NextCommand.ExecuteAsync(null);
        Assert.Equal("Nothing was created: Enter a password, generate one, or create the account disabled.", window.Status.Current.Message);

        Type(window, Typed, "Inne!Haslo2026");
        await window.NextCommand.ExecuteAsync(null);
        Assert.Equal("Nothing was created: The passwords do not match.", window.Status.Current.Message);
        Assert.Null(window.Preview);

        var password = new FakePasswordInput(Typed);
        var confirmation = new FakePasswordInput(Typed);
        window.PasswordInput = password;
        window.ConfirmPasswordInput = confirmation;
        Assert.Equal(0, password.Reads);
        var preview = await NextAsync(window);

        Assert.Equal(1, password.Reads);
        Assert.Equal(1, confirmation.Reads);
        Assert.Equal(Typed, preview.Plan.Objects.Single().Changes.Single(c => c.Action == ChangeAction.ResetPassword).Password);
        Assert.False(password.Cleared, "the boxes keep the password until the account exists");

        // Neither the plan's text nor PowerShell or the view models ever show it.
        Assert.DoesNotContain(Typed, preview.PowerShellScript, StringComparison.Ordinal);
        Assert.DoesNotContain(Typed, window.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Typed, window.Status.Current.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AGeneratedPassword_IsHeldInABuffer_AndZeroed()
    {
        var bed = await CopyUserTestBed.CreateAsync();
        var window = await bed.OpenAsync();
        await CopyUserTestBed.EnterNameAsync(window);
        Assert.False(window.CopyPasswordCommand.CanExecute(null));
        Assert.Empty(window.DisplayedPassword);
        var box = new FakePasswordInput("wpisane");
        window.PasswordInput = box;

        window.GeneratePasswordCommand.Execute(null);

        Assert.True(window.HasGeneratedPassword);
        Assert.True(box.Cleared);
        Assert.Equal("••••••••", window.DisplayedPassword);
        var first = window.GeneratedBuffer!;
        Assert.Equal(PasswordGenerator.DefaultLength, first.Length);

        // A new one zeroes the old one.
        window.GeneratePasswordCommand.Execute(null);
        Assert.True(first.IsDisposed);
        var second = window.GeneratedBuffer!;

        window.IsPasswordRevealed = true;
        Assert.Equal(PasswordGenerator.DefaultLength, window.DisplayedPassword.Length);
        window.CopyPasswordCommand.Execute(null);
        Assert.Equal(window.DisplayedPassword, bed.Harness.Clipboard.Text);
        Assert.True(bed.Harness.Clipboard.IsSecret);
        Assert.Contains(bed.Harness.Notifications.Items, n => n.Message == "The password was copied to the clipboard.");

        // Typing takes its place: zeroed and gone.
        window.NotifyPasswordTyped();
        Assert.True(second.IsDisposed);
        Assert.False(window.HasGeneratedPassword);
        Assert.Empty(window.DisplayedPassword);

        window.GeneratePasswordCommand.Execute(null);
        var last = window.GeneratedBuffer!;
        window.Dispose();
        Assert.True(last.IsDisposed);
    }

    [Fact]
    public async Task TheGeneratedPassword_FollowsTheDomainMinimum()
    {
        var bed = await CopyUserTestBed.CreateAsync();
        bed.Session.SetValues(bed.Harness.Builder.DomainDn, "minPwdLength", "24");
        using var window = await bed.OpenAsync();

        window.GeneratePasswordCommand.Execute(null);
        window.IsPasswordRevealed = true;

        Assert.Equal(24, window.DisplayedPassword.Length);
    }

    [Fact]
    public async Task Next_ThenExecute_CreatesTheAccountLikeTheTemplate()
    {
        var bed = await CopyUserTestBed.CreateAsync();
        bed.UsePrimaryGroup();
        using var window = await bed.OpenAsync();
        await CopyUserTestBed.EnterNameAsync(window);
        var primary = window.Groups.Single(g => g.IsPrimary);
        Assert.Equal("GG_Pracownicy_IT", primary.Name);
        Assert.True(primary.IsSelected);
        Assert.Contains("Domain Users", primary.Note, StringComparison.Ordinal);
        window.PasswordNeverExpires = true;
        window.CannotChangePassword = true;
        await window.PendingComputation;
        Assert.False(window.MustChangePassword);
        Assert.False(window.CanMustChangePassword);
        Type(window, Typed);

        var preview = await NextAsync(window);
        Assert.Empty(bed.Session.Writes);
        Assert.False(window.CanEdit);
        Assert.True(window.BackCommand.CanExecute(null));
        Assert.Same(preview.Status, window.Status.Front);
        await preview.ExecuteCommand.ExecuteAsync(null);

        var dn = Assert.IsType<string>(window.CreatedDn);
        Assert.Equal("CN=Zofia Żak," + bed.Harness.Company.ItOu, dn);
        Assert.Equal(["Dział IT"], bed.Session.GetValues(dn, Attr.Department));
        Assert.Equal([bed.Harness.Company.JanKowalski], bed.Session.GetValues(dn, Attr.Manager));
        Assert.Equal([@"\\fs01\home$\zofia.zak"], bed.Session.GetValues(dn, Attr.HomeDirectory));
        Assert.Empty(bed.Session.GetValues(dn, Attr.Mail));
        Assert.Empty(bed.Session.GetValues(dn, Attr.EmployeeId));
        var uac = (UserAccountControl)int.Parse(bed.Session.GetValues(dn, Attr.UserAccountControl)[0], CultureInfo.InvariantCulture);
        Assert.False(uac.HasFlag(UserAccountControl.AccountDisable));
        Assert.True(uac.HasFlag(UserAccountControl.DontExpirePassword));
        Assert.True(PasswordChangeRights.IsForbidden(bed.Session.Snapshot(dn)!.GetBytes(Attr.NtSecurityDescriptor)));
        Assert.Equal(AdConvert.ToFileTime(CopyUserTestBed.Expiry).ToString(CultureInfo.InvariantCulture), bed.Session.GetValues(dn, Attr.AccountExpires)[0]);
        var rid = AdConvert.GetRid(bed.Session.GetValues(bed.PrimaryGroup, Attr.ObjectSid)[0])!.Value;
        Assert.Equal([rid.ToString(CultureInfo.InvariantCulture)], bed.Session.GetValues(dn, Attr.PrimaryGroupId));
        Assert.Contains(dn, bed.Session.GetValues(bed.ProjectGroup, Attr.Member));
        Assert.DoesNotContain(dn, bed.Session.GetValues(bed.ProtectedGroup, Attr.Member));

        // Created: no way back to the fields, and the typed password is gone.
        Assert.False(window.BackCommand.CanExecute(null));
        Assert.Empty(window.PasswordInput!.GetPassword());
        Assert.True(await window.CanCloseAsync());
        Assert.Empty(bed.Harness.Dialogs.Shown);

        var closed = new List<bool?>();
        window.CloseRequested += (_, result) => closed.Add(result);
        await window.CancelCommand.ExecuteAsync(null);
        Assert.Equal([true], closed);
    }

    [Fact]
    public async Task Back_ReturnsToTheFields_AndAllowsAnotherPlan()
    {
        var bed = await CopyUserTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        await CopyUserTestBed.EnterNameAsync(window);
        Type(window, Typed);
        var preview = await NextAsync(window);

        window.BackCommand.Execute(null);
        await window.PendingComputation;

        Assert.True(window.IsDetailsStep);
        Assert.Null(window.Preview);
        Assert.True(preview.IsDisposed);
        Assert.Null(window.Status.Front);
        Assert.Equal("zofia.zak", window.SamAccountName);
        Assert.True(window.CanEdit);
        Assert.Empty(bed.Session.Writes);
    }

    [Fact]
    public async Task Closing_AsksWhenAGeneratedPasswordWasNeverShownOrCopied()
    {
        var bed = await CopyUserTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        await CopyUserTestBed.EnterNameAsync(window);
        window.GeneratePasswordCommand.Execute(null);
        var preview = await NextAsync(window);
        Assert.Contains(preview.Notes, n => n.Contains("generated password", StringComparison.Ordinal));

        // Nothing exists yet: closing loses nothing.
        Assert.True(await window.CanCloseAsync());
        await preview.ExecuteCommand.ExecuteAsync(null);
        Assert.NotNull(window.CreatedDn);

        // The password cannot be typed over, and cannot be replaced, once the account has it.
        var buffer = window.GeneratedBuffer!;
        window.NotifyPasswordTyped();
        Assert.False(buffer.IsDisposed);
        Assert.False(window.GeneratePasswordCommand.CanExecute(null));

        bed.Harness.Dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(await window.CanCloseAsync());
        Assert.StartsWith("confirm:The account “Zofia Żak” was created with a generated password", bed.Harness.Dialogs.Shown.Single(), StringComparison.Ordinal);
        Assert.True(bed.Harness.Dialogs.ConfirmDestructive.Single());

        window.CopyPasswordCommand.Execute(null);
        Assert.True(await window.CanCloseAsync());
        Assert.Single(bed.Harness.Dialogs.Shown);
    }

    [Fact]
    public async Task ThePreviewsClose_AsksTheSameQuestion()
    {
        var bed = await CopyUserTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        await CopyUserTestBed.EnterNameAsync(window);
        window.GeneratePasswordCommand.Execute(null);
        var preview = await NextAsync(window);
        await preview.ExecuteCommand.ExecuteAsync(null);
        var closed = new List<bool?>();
        window.CloseRequested += (_, result) => closed.Add(result);

        bed.Harness.Dialogs.ConfirmAnswers.Enqueue(false);
        await preview.CloseCommand.ExecuteAsync(null);
        Assert.Empty(closed);

        bed.Harness.Dialogs.ConfirmAnswers.Enqueue(true);
        await preview.CloseCommand.ExecuteAsync(null);
        Assert.Equal([true], closed);
    }

    [Fact]
    public async Task Undo_DeletesTheAccount_AndTheFieldsAreBack()
    {
        var bed = await CopyUserTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        await CopyUserTestBed.EnterNameAsync(window);
        window.GeneratePasswordCommand.Execute(null);
        var preview = await NextAsync(window);
        await preview.ExecuteCommand.ExecuteAsync(null);
        var dn = window.CreatedDn!;

        preview.UndoCommand.Execute(null);
        Assert.True(preview.IsRollbackPreview);
        Assert.False(window.BackCommand.CanExecute(null));
        await preview.ExecuteCommand.ExecuteAsync(null);

        Assert.False(bed.Session.Exists(dn));
        Assert.Null(window.CreatedDn);
        Assert.True(window.BackCommand.CanExecute(null));
        Assert.True(await window.CanCloseAsync());
        Assert.Empty(bed.Harness.Dialogs.Shown);
    }

    [Fact]
    public async Task TheExpiry_IsTheTemplatesTime_OrTheEndOfTheChosenDay()
    {
        var bed = await CopyUserTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        await CopyUserTestBed.EnterNameAsync(window);
        Type(window, Typed);
        var unchanged = await NextAsync(window);
        Assert.Equal(
            AdConvert.ToFileTime(CopyUserTestBed.Expiry).ToString(CultureInfo.InvariantCulture),
            unchanged.Plan.Objects.Single().Changes.Single(c => c.Action == ChangeAction.Create)
                .Attributes.Single(a => a.Attribute == Attr.AccountExpires).NewValues.Single());
        window.BackCommand.Execute(null);

        window.ExpiryDate = new DateTime(2027, 1, 31);
        window.MustChangePassword = false;
        await window.PendingComputation;
        Type(window, Typed);
        var changed = await NextAsync(window);

        var steps = changed.Plan.Objects.Single().Changes;
        var create = steps.Single(c => c.Action == ChangeAction.Create);
        Assert.Equal(
            AdConvert.ToFileTime(new DateTimeOffset(2027, 2, 1, 0, 0, 0, TimeSpan.Zero)).ToString(CultureInfo.InvariantCulture),
            create.Attributes.Single(a => a.Attribute == Attr.AccountExpires).NewValues.Single());
        Assert.DoesNotContain(steps, c => c.Attributes.Any(a => a.Attribute == Attr.PwdLastSet));
        window.BackCommand.Execute(null);

        window.ExpiryDate = new DateTime(2025, 1, 1);
        await window.NextCommand.ExecuteAsync(null);
        Assert.True(window.IsDetailsStep);
        Assert.StartsWith("Nothing was created: ", window.Status.Current.Message, StringComparison.Ordinal);

        window.HasExpiry = false;
        await window.PendingComputation;
        Type(window, Typed);
        var never = await NextAsync(window);
        Assert.DoesNotContain(never.Plan.Objects.Single().Changes.Single(c => c.Action == ChangeAction.Create).Attributes, a => a.Attribute == Attr.AccountExpires);
    }

    [Fact]
    public async Task TheNumberedProfile_GivesTheNextNumber_AndTheMailOfItsRule()
    {
        var bed = await CopyUserTestBed.CreateAsync();
        await bed.Harness.Settings.UpdateAsync(s => s.BulkCreate.LastProfileIds["User"] = Presentation.BulkCreate.BulkCreateProfileStore.NumberedId, Ct);
        using var window = await bed.OpenAsync();

        await CopyUserTestBed.EnterNameAsync(window);

        Assert.StartsWith("kd", window.SamAccountName, StringComparison.Ordinal);
        Assert.Equal(window.SamAccountName, window.UpnPrefix);
        Assert.Equal(window.SamAccountName + "@firma.pl", window.Mail);
        var first = window.SamAccountName;
        window.Initials = "Z";
        await window.PendingComputation;
        Assert.Equal(first, window.SamAccountName);
    }

    [Fact]
    public async Task ACheckThatFails_SaysSo_AndTheNextOneTakesItBack()
    {
        var bed = await CopyUserTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        var fail = true;
        bed.Session.BeforeOperation = operation =>
        {
            if (fail && operation.Kind == FakeOperationKind.Search)
            {
                throw new DirectoryException(DirectoryErrorKind.ServerUnavailable, "81: Server Down") { LdapResultCode = 81 };
            }
        };

        await CopyUserTestBed.EnterNameAsync(window);

        Assert.Equal(PageStatusKind.Attention, window.Status.Current.Kind);
        Assert.StartsWith("The new account could not be checked: ", window.Status.Current.Message, StringComparison.Ordinal);
        Assert.Empty(window.SamAccountName);

        fail = false;
        var retry = Assert.IsType<PageStatusAction>(window.Status.Current.Action);
        retry.Command.Execute(null);
        await window.PendingComputation;

        Assert.Equal("zofia.zak", window.SamAccountName);
        Assert.StartsWith("Copying “Anna Nowak”", window.Status.Current.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADisabledAccount_CanBeCreatedWithoutAPassword()
    {
        var bed = await CopyUserTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        await CopyUserTestBed.EnterNameAsync(window);
        window.AccountDisabled = true;
        await window.PendingComputation;
        Type(window, string.Empty);

        var preview = await NextAsync(window);
        Assert.DoesNotContain(preview.Plan.Objects.Single().Changes, c => c.Action == ChangeAction.ResetPassword);
        await preview.ExecuteCommand.ExecuteAsync(null);

        var uac = (UserAccountControl)int.Parse(bed.Session.GetValues(window.CreatedDn!, Attr.UserAccountControl)[0], CultureInfo.InvariantCulture);
        Assert.True(uac.HasFlag(UserAccountControl.AccountDisable));
    }

    [Fact]
    public async Task TheContainer_CanBeChanged()
    {
        var bed = await CopyUserTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        await CopyUserTestBed.EnterNameAsync(window);
        bed.Harness.Dialogs.PickedContainers.Enqueue(bed.Sample.NewEmployeesOu);

        await window.PickContainerCommand.ExecuteAsync(null);
        await window.PendingComputation;

        Assert.Equal(bed.Sample.NewEmployeesOu, window.ContainerDn);
        Assert.NotEqual(window.TemplatePath, window.ContainerPath);
        Type(window, Typed);
        var preview = await NextAsync(window);
        Assert.Equal("CN=Zofia Żak," + bed.Sample.NewEmployeesOu, preview.Plan.Objects.Single().DistinguishedName);
    }

    [Fact]
    public async Task AProfileThatNeedsSheetColumns_GivesWayToTheStandardOne()
    {
        var bed = await CopyUserTestBed.CreateAsync();
        var profile = new BulkCreateProfile
        {
            Id = "konta-z-arkusza",
            Name = "Konta z arkusza",
            Kind = Core.Model.ObjectKind.User,
            Rules = [new(Attr.SamAccountName, "{$column:Login}", false)],
        };
        await bed.Harness.Settings.UpdateAsync(s =>
        {
            s.BulkCreate.Profiles.Add(profile);
            s.BulkCreate.LastProfileIds["User"] = profile.Id;
        }, Ct);

        using var window = await bed.OpenAsync();

        Assert.Equal("Standard", window.ProfileName);
        Assert.Equal("The naming profile “Konta z arkusza” needs the columns of a sheet, so “Standard” is used.", window.NamingNote);
        await CopyUserTestBed.EnterNameAsync(window);
        Assert.Equal("zofia.zak", window.SamAccountName);
    }

    [Fact]
    public async Task TheSavedProfileOfTheContainer_NamesTheAccount()
    {
        var bed = await CopyUserTestBed.CreateAsync();
        var profile = new BulkCreateProfile
        {
            Id = "krotkie",
            Name = "Krótkie loginy",
            Kind = Core.Model.ObjectKind.User,
            Rules = [new(Attr.Cn, "{sn} {givenName}", false), new(Attr.SamAccountName, "{sn|sam|lower}", false), new(Attr.UserPrincipalName, "{sAMAccountName}", false)],
        };
        await bed.Harness.Settings.UpdateAsync(s =>
        {
            s.BulkCreate.Profiles.Add(profile);
            s.BulkCreate.LastProfileIds["User"] = profile.Id;
        }, Ct);

        using var window = await bed.OpenAsync();
        await CopyUserTestBed.EnterNameAsync(window);

        Assert.Equal("Krótkie loginy", window.ProfileName);
        Assert.Null(window.NamingNote);
        Assert.Equal("Żak Zofia", window.FullName);
        Assert.Equal("zak", window.SamAccountName);
    }

    [Fact]
    public async Task ATemplateThatCannotBeCopied_SaysWhy()
    {
        var bed = await CopyUserTestBed.CreateAsync();
        using var window = bed.Create(bed.Harness.Company.GroupIt);

        await window.InitializeAsync();

        Assert.False(window.CanEdit);
        Assert.False(window.NextCommand.CanExecute(null));
        Assert.False(window.PickContainerCommand.CanExecute(null));
        Assert.False(window.GeneratePasswordCommand.CanExecute(null));
        Assert.Equal(PageStatusKind.Error, window.Status.Current.Kind);
        Assert.False(window.Status.Current.CanClose);
        Assert.Equal("“GG_IT” cannot be copied: Only a user or inetOrgPerson account can be copied.", window.Status.Current.Message);
        Assert.True(window.HasErrors);
        Assert.Empty(window.Attributes);

        // In another language it says the same.
        bed.Harness.Localizer.SetCulture(Polish);
        Assert.StartsWith("Konta „GG_IT” nie można skopiować: ", window.Status.Current.Message, StringComparison.Ordinal);
        Assert.Equal("Skopiować można tylko konto użytkownika lub inetOrgPerson.", window.Messages.Single().Text);
    }

    [Fact]
    public async Task AReadThatFails_CanBeRetried()
    {
        var bed = await CopyUserTestBed.CreateAsync();
        var fail = true;
        bed.Session.BeforeOperation = operation =>
        {
            if (fail && operation.Kind == FakeOperationKind.Get)
            {
                throw new DirectoryException(DirectoryErrorKind.ServerUnavailable, "81: Server Down") { LdapResultCode = 81 };
            }
        };
        using var window = bed.Create();

        await window.InitializeAsync();

        Assert.Equal(PageStatusKind.Error, window.Status.Current.Kind);
        Assert.StartsWith("The account could not be read: ", window.Status.Current.Message, StringComparison.Ordinal);
        Assert.False(window.CanEdit);
        fail = false;
        var retry = Assert.IsType<PageStatusAction>(window.Status.Current.Action);
        await Assert.IsAssignableFrom<IAsyncRelayCommand>(retry.Command).ExecuteAsync(null);

        Assert.True(window.CanEdit);
        Assert.Equal("Copy user: Anna Nowak", window.WindowTitle);
    }

    [Fact]
    public async Task WhenTheSessionEnds_NothingCanBeCreated()
    {
        var bed = await CopyUserTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        await CopyUserTestBed.EnterNameAsync(window);
        Type(window, Typed);

        await bed.Harness.Sessions.DisconnectAsync();

        Assert.True(window.IsSessionEnded);
        Assert.False(window.CanEdit);
        Assert.False(window.NextCommand.CanExecute(null));
        Assert.False(window.PickContainerCommand.CanExecute(null));
        Assert.False(window.GeneratePasswordCommand.CanExecute(null));
        Assert.Equal(PageStatusKind.Error, window.Status.Current.Kind);
        Assert.Equal(window.SessionEndedMessage, window.Status.Current.Message);
        Assert.Empty(bed.Session.Writes);
    }

    [Fact]
    public async Task WhenTheSessionEndsOnThePlan_ThePreviewSaysSo()
    {
        var bed = await CopyUserTestBed.CreateAsync();
        using var window = await bed.OpenAsync();
        await CopyUserTestBed.EnterNameAsync(window);
        Type(window, Typed);
        var preview = await NextAsync(window);

        await bed.Harness.Sessions.DisconnectAsync();

        Assert.False(preview.ExecuteCommand.CanExecute(null));
        Assert.False(window.BackCommand.CanExecute(null));
        Assert.Equal(preview.Status.Current, window.Status.Current);
        Assert.Equal(PageStatusKind.Error, window.Status.Current.Kind);
    }

    [Fact]
    public async Task NothingGoesToTheSettings_AndNoTextOfAnObjectShowsAValue()
    {
        var bed = await CopyUserTestBed.CreateAsync();
        var saves = bed.Harness.Settings.SaveCount;
        using var window = await bed.OpenAsync();
        await CopyUserTestBed.EnterNameAsync(window);
        Type(window, Typed);
        var preview = await NextAsync(window);
        await preview.ExecuteCommand.ExecuteAsync(null);

        Assert.Equal(saves, bed.Harness.Settings.SaveCount);
        foreach (var text in new[] { window.ToString() }
                     .Concat(window.Attributes.Select(a => a.ToString()))
                     .Concat(window.Groups.Select(g => g.ToString()))
                     .Concat(window.Skipped.Select(s => s.ToString()))
                     .Concat(window.Messages.Select(m => m.ToString())))
        {
            Assert.DoesNotContain("Nowak", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Żak", text, StringComparison.Ordinal);
            Assert.DoesNotContain("fs01", text, StringComparison.Ordinal);
            Assert.DoesNotContain("GG_", text, StringComparison.Ordinal);
            Assert.DoesNotContain(Typed, text, StringComparison.Ordinal);
        }

        Assert.DoesNotContain("Nowak", window.Status.Current.Log.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Polish_Window_AndANewLanguageTranslatesWhatIsShown()
    {
        var bed = await CopyUserTestBed.CreateAsync(Polish);
        bed.UsePrimaryGroup();
        using var window = await bed.OpenAsync();
        await CopyUserTestBed.EnterNameAsync(window);

        Assert.Equal("Kopiuj użytkownika: Anna Nowak", window.WindowTitle);
        Assert.Contains("Domain Users", window.Groups.Single(g => g.IsPrimary).Note, StringComparison.Ordinal);
        Assert.StartsWith("Grupa podstawowa.", window.Groups.Single(g => g.IsPrimary).Note, StringComparison.Ordinal);
        Assert.StartsWith("Grupa uprzywilejowana", window.Groups.Single(g => g.Name == "GG_Admini_Serwerów").Note, StringComparison.Ordinal);
        Assert.StartsWith("Kopiowanie konta „Anna Nowak”", window.Status.Current.Message, StringComparison.Ordinal);

        bed.Harness.Localizer.SetCulture(CultureInfo.GetCultureInfo("en-US"));

        Assert.Equal("Copy user: Anna Nowak", window.WindowTitle);
        Assert.StartsWith("Privileged group", window.Groups.Single(g => g.Name == "GG_Admini_Serwerów").Note, StringComparison.Ordinal);
        Assert.StartsWith("Copying “Anna Nowak”", window.Status.Current.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryCopyCodeAndSkipReason_HasATextInBothLanguages()
    {
        var resources = new ResourceManager(ResxLocalizer.ResourceBaseName, typeof(ResxLocalizer).Assembly);
        var codes = typeof(UserCopyIssueCodes).GetFields().Where(f => f.IsLiteral).Select(f => "Issue." + (string)f.GetRawConstantValue()!).ToList();
        var keys = codes.Concat(Enum.GetValues<UserCopySkipReason>().Select(L.CopyUser.SkipReason)).ToList();
        foreach (var culture in new[] { CultureInfo.InvariantCulture, CultureInfo.GetCultureInfo("pl") })
        {
            var set = resources.GetResourceSet(culture, createIfNotExists: true, tryParents: false)!;
            Assert.DoesNotContain(keys, k => string.IsNullOrEmpty(set.GetString(k)));
        }
    }
}
