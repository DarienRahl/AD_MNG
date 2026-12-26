using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Security;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Permissions;
using AdMng.Presentation.Services;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Permissions;

/// <summary>The permission options of many objects (docs/dev/p5-acl.md section 5).</summary>
public sealed class PermissionOptionsViewModelTests
{
    private static async Task<(PermissionOptionsViewModel Window, PermissionHarness Harness)> OpenAsync(
        Func<PermissionHarness, IReadOnlyList<string>> targets, string culture = "en-US")
    {
        var harness = await PermissionHarness.CreateAsync(culture);
        var window = new PermissionOptionsViewModel(harness.B2.Services, targets(harness));
        await window.InitializeAsync();
        return (window, harness);
    }

    private static PermissionOptionChoiceViewModel Choice(PermissionOptionsViewModel window, PermissionOption option) =>
        window.Options.Single(o => o.Option == option);

    [Fact]
    public async Task Load_CountsTheObjectsPerOptionAndState()
    {
        var (window, harness) = await OpenAsync(h =>
            [h.Company.JanKowalski, h.Company.Computer1, h.Sample.ManagedGroup, h.Company.GroupSales, h.B2.Builder.DomainDn]);

        var protect = Choice(window, PermissionOption.ProtectFromDeletion);
        var password = Choice(window, PermissionOption.CannotChangePassword);
        var manager = Choice(window, PermissionOption.ManagerCanUpdateMembership);
        Assert.Equal((4, 1), (protect.OffCount, protect.NotApplicableCount));
        Assert.Equal("Off: 4 · Not applicable: 1", protect.CountsText);
        Assert.Equal((1, 4), (password.OffCount, password.NotApplicableCount));
        Assert.Equal((1, 4), (manager.OffCount, manager.NotApplicableCount));
        Assert.Contains("The group has no manager. (1)", manager.ReasonsText, StringComparison.Ordinal);
        Assert.Contains("Applies to groups only. (3)", manager.ReasonsText, StringComparison.Ordinal);
        Assert.All(window.Options, o => Assert.True(o.CanChoose));
        Assert.Equal(PermissionChoice.Leave, protect.Choice);
        Assert.Equal((5, 5), (window.ReadCount, window.ObjectCount));
        Assert.Equal("Permissions read: 5 objects", window.Status.Current.Message);
        Assert.Equal("Permission options – 5 objects", window.WindowTitle);
        Assert.False(window.IsLoading);
        Assert.Empty(harness.Session.Writes);
    }

    [Fact]
    public async Task AnOptionNoObjectCanTake_CannotBeChosen()
    {
        var (window, _) = await OpenAsync(h => [h.Company.Computer1, h.Company.Computer2]);

        Assert.True(Choice(window, PermissionOption.ProtectFromDeletion).CanChoose);
        Assert.False(Choice(window, PermissionOption.CannotChangePassword).CanChoose);
        Assert.False(Choice(window, PermissionOption.ManagerCanUpdateMembership).CanChoose);
    }

    [Fact]
    public async Task Apply_OffForAGroupWhoseManagerCannotBeRead_WarnsThatTheEntryMayRemain()
    {
        var (window, harness) = await OpenAsync(h =>
        {
            h.Session.SetValues(h.Sample.ManagedGroup, AdMng.Core.ActiveDirectory.Attr.ManagedBy, "CN=Gone,OU=IT,DC=contoso,DC=test");
            return [h.Sample.ManagedGroup];
        });
        Choice(window, PermissionOption.ManagerCanUpdateMembership).Choice = PermissionChoice.Off;

        await window.ApplyCommand.ExecuteAsync(null);

        Assert.Contains(harness.B2.Notifications.Items,
            n => n.Severity == NotificationSeverity.Warning && n.Message.Contains("may remain", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Apply_IsOffWithoutAChoice()
    {
        var (window, _) = await OpenAsync(h => [h.Company.JanKowalski]);

        Assert.False(window.ApplyCommand.CanExecute(null));

        Choice(window, PermissionOption.ProtectFromDeletion).Choice = PermissionChoice.On;

        Assert.True(window.ApplyCommand.CanExecute(null));
    }

    [Fact]
    public async Task Apply_OfOneObject_WritesAtOnce_AndReadsAgain()
    {
        var (window, harness) = await OpenAsync(h => [h.Company.JanKowalski]);
        var closed = false;
        window.CloseRequested += (_, _) => closed = true;
        var protect = Choice(window, PermissionOption.ProtectFromDeletion);

        protect.Choice = PermissionChoice.On;
        Choice(window, PermissionOption.CannotChangePassword).Choice = PermissionChoice.On;
        await window.ApplyCommand.ExecuteAsync(null);

        Assert.Empty(harness.B2.Dialogs.BatchEditorRequests);
        Assert.False(closed);
        Assert.Equal(PermissionOptionValue.On, await harness.StateAsync(harness.Company.JanKowalski, PermissionOption.ProtectFromDeletion));
        Assert.Equal(PermissionOptionValue.On, await harness.StateAsync(harness.Company.JanKowalski, PermissionOption.CannotChangePassword));
        Assert.Equal((1, 0), (protect.OnCount, protect.OffCount));
        Assert.Equal(PermissionChoice.Leave, protect.Choice);
        Assert.False(window.ApplyCommand.CanExecute(null));
        Assert.False(window.IsApplying);
    }

    [Fact]
    public async Task Apply_OfSeveralObjects_OpensThePreview_AndTheWindowCloses()
    {
        var (window, harness) = await OpenAsync(h => [h.Company.JanKowalski, h.Company.Computer1]);
        bool? result = null;
        window.CloseRequested += (_, r) => result = r;

        Choice(window, PermissionOption.ProtectFromDeletion).Choice = PermissionChoice.On;
        Choice(window, PermissionOption.CannotChangePassword).Choice = PermissionChoice.Off;
        await window.ApplyCommand.ExecuteAsync(null);

        var request = Assert.Single(harness.B2.Dialogs.BatchEditorRequests);
        Assert.True(request.OpenPreview);
        Assert.Equal([harness.Company.JanKowalski, harness.Company.Computer1], request.TargetDns);
        Assert.Equal(
            [
                new SetPermissionOptionOperation(PermissionOption.ProtectFromDeletion, true),
                new SetPermissionOptionOperation(PermissionOption.CannotChangePassword, false),
            ],
            request.Operations);
        Assert.Equal("Permission options – 2 objects", request.Title);
        Assert.True(result);
        Assert.Empty(harness.Session.Writes);
    }

    [Fact]
    public async Task Stop_KeepsWhatWasRead_AndSaysSo()
    {
        var harness = await PermissionHarness.CreateAsync();
        var held = new TaskCompletionSource();
        var stuck = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Session.BeforeOperationAsync = operation =>
        {
            // The first object is read, the second never answers.
            if (operation.DistinguishedName == harness.Company.LukaszWisniewski)
            {
                stuck.TrySetResult();
                return held.Task;
            }

            return Task.CompletedTask;
        };
        var window = new PermissionOptionsViewModel(harness.B2.Services, [harness.Company.JanKowalski, harness.Company.LukaszWisniewski]);
        var loading = window.InitializeAsync();
        await stuck.Task.WaitAsync(TimeSpan.FromSeconds(30), PermissionHarness.Ct);
        Assert.True(window.IsLoading);
        Assert.False(window.ApplyCommand.CanExecute(null));
        Assert.Equal(PageStatusKind.Working, window.Status.Current.Kind);

        window.Status.CancelCommand.Execute(null);
        held.SetCanceled(PermissionHarness.Ct);
        await loading.WaitAsync(TimeSpan.FromSeconds(30), PermissionHarness.Ct);

        Assert.False(window.IsLoading);
        Assert.Equal(PageStatusKind.Attention, window.Status.Current.Kind);
        Assert.Equal(L.PermissionOptions.Stopped, window.Status.Current.Log.Key);
        Assert.Contains("of 2", window.Status.Current.Message, StringComparison.Ordinal);
        // What was not read is not known, so no option is turned off for good.
        Assert.All(window.Options, o => Assert.True(o.CanChoose));
    }

    [Fact]
    public async Task AFailedRead_SaysWhy_WithRetry()
    {
        var harness = await PermissionHarness.CreateAsync();
        harness.Session.FailNext(FakeOperationKind.Search, harness.Company.JanKowalski, DirectoryErrorKind.ServerUnavailable);
        var window = new PermissionOptionsViewModel(harness.B2.Services, [harness.Company.JanKowalski]);

        await window.InitializeAsync();

        Assert.Equal(PageStatusKind.Error, window.Status.Current.Kind);
        Assert.NotNull(window.Status.Current.Action);
        Assert.False(window.IsLoading);
    }

    [Fact]
    public async Task SessionEnded_TurnsApplyOff()
    {
        var (window, harness) = await OpenAsync(h => [h.Company.JanKowalski]);
        Choice(window, PermissionOption.ProtectFromDeletion).Choice = PermissionChoice.On;

        await harness.B2.ReconnectAsync(new FakeDomainControllerSession(harness.Session, "dc02.contoso.test"));

        Assert.True(window.IsSessionEnded);
        Assert.False(window.ApplyCommand.CanExecute(null));
        Assert.False(window.RefreshCommand.CanExecute(null));
        await window.ApplyCommand.ExecuteAsync(null);
        Assert.Empty(harness.Session.Writes);
        Assert.Equal(PageStatusKind.Error, window.Status.Current.Kind);
    }

    [Fact]
    public async Task Polish_TextsAndChoices()
    {
        var (window, _) = await OpenAsync(h => [h.Company.JanKowalski, h.Company.Computer1], "pl-PL");

        Assert.Equal("Opcje uprawnień – 2 obiekty", window.WindowTitle);
        Assert.Equal(
            ["Chroń obiekt przed przypadkowym usunięciem", "Użytkownik nie może zmienić hasła", "Menedżer może aktualizować listę członków"],
            window.Options.Select(o => o.Name));
        Assert.Equal(["Bez zmian", "Włącz", "Wyłącz"], window.Options[0].Choices.Select(c => c.Text));
        Assert.Equal("Wyłączone: 1 · Nie dotyczy: 1", Choice(window, PermissionOption.CannotChangePassword).CountsText);
        Assert.Equal("Odczytano uprawnienia: 2 obiekty", window.Status.Current.Message);
    }
}
