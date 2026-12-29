using System.Security;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch.Pending;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Presentation.Services;
using AdMng.Testing;
using static AdMng.Presentation.Tests.PowerShell.PowerShellWindowTestSupport;

namespace AdMng.Presentation.Tests.PowerShell;

/// <summary>
/// New objects and password resets in the pending plan (R2b, docs/dev/r2b-powershell-create.md 5): the panel, the passwords the
/// preview hands out and the typed ones it never does, what leaves the plan after an execution, and the end of the window.
/// </summary>
public sealed partial class PendingPlanTests
{
    private const string TypedText = "Zażółć-Gęślą-7!";

    private static PendingPassword TypedPassword()
    {
        using var secure = new SecureString();
        foreach (var c in TypedText)
        {
            secure.AppendChar(c);
        }

        return PendingPassword.Typed(secure);
    }

    /// <summary>What a <c>New-Adm…</c> command does: the entry with its one operation.</summary>
    private static PendingTarget AddNew(Fixture f, ObjectKind kind, string name, string containerDn, NewAccountSettings? account = null)
    {
        var dn = DistinguishedName.Parse(containerDn).Child(kind == ObjectKind.OrganizationalUnit ? "OU" : "CN", name).ToString();
        var target = new PendingTarget(Guid.NewGuid(), dn, name, kind);
        IReadOnlyList<NewObjectValue> values = account is null ? [] : [new NewObjectValue(Attr.SamAccountName, [name])];
        var outcome = f.Plan.Changes.TryUpdate([new PendingUpdate(target, [], [new NewObjectOperation(kind, values, account)])]);
        Assert.Equal(PendingUpdateOutcome.Applied, outcome);
        return target;
    }

    private static PendingTarget AddNewUser(Fixture f, string name, PendingPassword? password, bool enabled = false) =>
        AddNew(f, ObjectKind.User, name, f.Company.ItOu, new NewAccountSettings(password, enabled, password is not null));

    /// <summary>A new enabled user with a generated password, a reset with a generated one and one with a typed one.</summary>
    private static async Task<PendingTarget> AddThreePasswordsAsync(Fixture f)
    {
        var user = AddNewUser(f, "jnowak", PendingPassword.Generated(), enabled: true);
        await f.AddAsync(f.Company.ZanetaSzymanska, new PendingPasswordResetOperation(PendingPassword.Generated(20)));
        await f.AddAsync(f.Company.JanKowalski, new PendingPasswordResetOperation(TypedPassword()));
        f.Harness.Directory.Dialogs.TypedConfirmAnswers.Enqueue(true);
        return user;
    }

    private static string PasswordSetOn(Fixture f, string dn) =>
        f.Directory.PasswordResets.Single(r => DistinguishedName.AreEqual(r.DistinguishedName, dn)).Password;

    private static string TempCsv() => Path.Combine(Path.GetTempPath(), $"admng-test-{Guid.NewGuid():N}.csv");

    [Fact]
    public async Task NewObjectsAndResetsAreDescribed_WithoutAPassword_AndThePasswordsAreCounted()
    {
        var f = await Fixture.CreateAsync();
        AddNewUser(f, "jnowak", PendingPassword.Generated(), enabled: true);
        AddNew(f, ObjectKind.OrganizationalUnit, "Projekty", f.Company.CompanyOu);
        AddNew(f, ObjectKind.Group, "GG_Nowa", f.Company.GroupsOu);
        AddNew(f, ObjectKind.Contact, "Anna", f.Company.SalesOu);
        await f.AddAsync(f.Company.JanKowalski, new PendingPasswordResetOperation(TypedPassword()));
        await f.AddAsync(f.Company.ZanetaSzymanska, new PendingPasswordResetOperation(PendingPassword.Generated()));

        Assert.Equal(
            [
                "Create user, Generated password, Enable account", "Create organizational unit", "Create group", "Create contact",
                "Reset password (typed)", "Reset password (generated)",
            ],
            f.Plan.Items.Select(i => i.Changes));
        Assert.Equal([true, true, true, true, false, false], f.Plan.Items.Select(i => i.IsNew));
        Assert.Equal("Pending plan: 6 changes, 6 objects.", f.Plan.Summary);
        Assert.Equal(["The plan sets 3 passwords. The preview window shows the generated ones after the execution."], f.Plan.Warnings);
        Assert.DoesNotContain(f.Plan.Items, i => i.AccessibleName.Contains("Zażółć", StringComparison.Ordinal));

        f.Harness.Directory.Localizer.SetCulture(Polish);
        f.Plan.Refresh();

        Assert.Equal("Utworzenie użytkownika, Hasło wygenerowane, Włączenie konta", f.Plan.Items[0].Changes);
        Assert.Equal("Resetowanie hasła (wpisane)", f.Plan.Items[4].Changes);
        Assert.Equal(["Plan ustawia 3 hasła. Wygenerowane hasła pokaże okno podglądu po wykonaniu."], f.Plan.Warnings);
    }

    [Fact]
    public async Task OnlyTypedPasswords_AreCountedWithoutAWordAboutShowingThem()
    {
        var f = await Fixture.CreateAsync();
        AddNewUser(f, "jnowak", TypedPassword());

        Assert.Equal("Create user, Typed password", Assert.Single(f.Plan.Items).Changes);
        Assert.Equal(["The plan sets 1 password."], f.Plan.Warnings);
        Assert.Empty(f.Directory.Writes);
    }

    [Fact]
    public async Task AfterTheExecution_ThePreviewHandsOutTheGeneratedPasswordsOnly_AndClosingAsksUntilTheyAreTaken()
    {
        var f = await Fixture.CreateAsync();
        var user = await AddThreePasswordsAsync(f);
        var clipboard = f.Harness.Directory.Clipboard;
        f.Dialogs.Operator = async preview =>
        {
            Assert.False(preview.HasGeneratedPasswords);
            Assert.False(preview.ExportPasswordsCommand.CanExecute(null));
            Assert.False(preview.HasUnsavedGeneratedPasswords);

            await Fixture.ExecuteAsync(preview);

            var rows = preview.GeneratedPasswords;
            Assert.Equal([user.DistinguishedName, f.Company.ZanetaSzymanska], rows.Select(r => r.Dn), StringComparer.OrdinalIgnoreCase);
            Assert.All(rows, r => Assert.True(r.Succeeded));
            Assert.All(rows, r => Assert.Equal(string.Empty, r.Message));
            Assert.All(rows, r => Assert.Equal("••••••••", r.DisplayedPassword));
            Assert.True(preview.ExportPasswordsCommand.CanExecute(null));
            Assert.True(preview.HasUnsavedGeneratedPasswords);
            var generated = PasswordSetOn(f, user.DistinguishedName);
            Assert.DoesNotContain(generated, preview.Status.Current.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(generated, rows[0].ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain(generated, preview.PowerShellScript, StringComparison.Ordinal);

            f.Harness.Directory.Dialogs.ConfirmAnswers.Enqueue(false);
            Assert.False(await preview.CanCloseAsync());
            Assert.Contains("generated passwords", f.Harness.Directory.Dialogs.Shown[^1], StringComparison.Ordinal);
            Assert.True(f.Harness.Directory.Dialogs.ConfirmDestructive[^1]);

            preview.CopyPasswordCommand.Execute(rows[0]);
            Assert.True(clipboard.IsSecret);
            Assert.Equal(generated, clipboard.Text);
            Assert.True(preview.HasUnsavedGeneratedPasswords);
            rows[1].IsRevealed = true;
            Assert.Equal(PasswordSetOn(f, f.Company.ZanetaSzymanska), rows[1].DisplayedPassword);
            Assert.Equal(20, rows[1].DisplayedPassword.Length);
            Assert.False(preview.HasUnsavedGeneratedPasswords);
            Assert.True(await preview.CanCloseAsync());
        };

        await f.PreviewAsync();

        Assert.Equal(0, f.Plan.Changes.Count);
        var shown = Assert.Single(f.Dialogs.Shown);
        Assert.False(shown.HasGeneratedPasswords);
    }

    [Fact]
    public async Task ClosingDuringTheExecution_CannotContinueInTheBackground_AndAsksForThePasswordsAfterwards()
    {
        var f = await Fixture.CreateAsync();
        AddNewUser(f, "jnowak", PendingPassword.Generated());
        AddNewUser(f, "anowak", PendingPassword.Generated());
        f.Harness.Directory.Dialogs.TypedConfirmAnswers.Enqueue(true);
        var writing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Dialogs.Operator = async preview =>
        {
            f.Directory.BeforeOperationAsync = operation =>
            {
                if (!operation.IsWrite)
                {
                    return Task.CompletedTask;
                }

                writing.TrySetResult();
                return release.Task;
            };
            var execution = preview.ExecuteCommand.ExecuteAsync(null);
            await writing.Task.WaitAsync(Limit, Ct);
            f.Harness.Directory.Dialogs.CloseAnswers.Enqueue(CloseAnswer.StopAndClose);
            f.Harness.Directory.Dialogs.ConfirmAnswers.Enqueue(false);

            var close = preview.CanCloseAsync();
            var question = Assert.Single(f.Harness.Directory.Dialogs.CloseQuestions);
            Assert.False(question.CanContinue);
            Assert.Contains("generated passwords", question.Message, StringComparison.Ordinal);
            release.SetResult();
            await execution.WaitAsync(Limit, Ct);

            // The list is there when the second question is asked: the window stays while its passwords are not taken.
            Assert.False(await close.WaitAsync(Limit, Ct));
            Assert.NotEmpty(preview.GeneratedPasswords);
            Assert.Contains("generated passwords", f.Harness.Directory.Dialogs.Shown[^1], StringComparison.Ordinal);
        };

        await f.PreviewAsync();
    }

    [Fact]
    public async Task ABusyClipboard_DoesNotCountAsHandedOut_AndTheLanguageChangeKeepsWhatWasShown()
    {
        var f = await Fixture.CreateAsync();
        await AddThreePasswordsAsync(f);
        f.Dialogs.Operator = async preview =>
        {
            await Fixture.ExecuteAsync(preview);
            f.Harness.Directory.Clipboard.IsBusy = true;
            preview.CopyPasswordCommand.Execute(preview.GeneratedPasswords[0]);
            Assert.True(preview.HasUnsavedGeneratedPasswords);
            preview.GeneratedPasswords[0].IsRevealed = true;
            var shown = preview.GeneratedPasswords[0].DisplayedPassword;

            f.Harness.Directory.Localizer.SetCulture(Polish);

            Assert.True(preview.GeneratedPasswords[0].IsRevealed);
            Assert.Equal(shown, preview.GeneratedPasswords[0].DisplayedPassword);
            Assert.False(preview.GeneratedPasswords[1].IsRevealed);
            Assert.True(preview.HasUnsavedGeneratedPasswords);
        };

        await f.PreviewAsync();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheExportHasTheGeneratedPasswordsAfterTheWarning_AndNeverATypedOne(bool include)
    {
        var f = await Fixture.CreateAsync();
        var user = await AddThreePasswordsAsync(f);
        var path = TempCsv();
        f.Harness.Directory.Files.NextSavePath = path;
        try
        {
            f.Dialogs.Operator = async preview =>
            {
                await Fixture.ExecuteAsync(preview);
                f.Harness.Directory.Dialogs.ConfirmAnswers.Enqueue(include);

                await preview.ExportPasswordsCommand.ExecuteAsync(null);

                var text = await File.ReadAllTextAsync(path, Ct);
                Assert.Contains("jnowak", text, StringComparison.Ordinal);
                foreach (var dn in new[] { user.DistinguishedName, f.Company.ZanetaSzymanska })
                {
                    var written = PasswordSetOn(f, dn).Replace("\"", "\"\"", StringComparison.Ordinal);
                    Assert.Equal(include, text.Contains(written, StringComparison.Ordinal));
                }

                Assert.DoesNotContain(TypedText, text, StringComparison.Ordinal);
                Assert.Equal(!include, preview.HasUnsavedGeneratedPasswords);
                Assert.Contains(f.Harness.Directory.Dialogs.Shown, s => s.Contains("Include them in the file", StringComparison.Ordinal));
            };

            await f.PreviewAsync();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task ACreatedObjectLeavesThePlanAlsoWhenALaterStepFailed_AndThePasswordsThatWereSetAreListed()
    {
        var f = await Fixture.CreateAsync();
        var refused = AddNewUser(f, "bez-hasla", PendingPassword.Generated(), enabled: true);
        var disabled = AddNewUser(f, "nie-wlaczone", PendingPassword.Generated(), enabled: true);
        var absent = AddNewUser(f, "nieutworzone", PendingPassword.Generated(), enabled: true);
        f.Directory.FailNext(FakeOperationKind.ResetPassword, refused.DistinguishedName, DirectoryErrorKind.AccessDenied);
        f.Directory.FailNext(FakeOperationKind.Modify, disabled.DistinguishedName, DirectoryErrorKind.AccessDenied);
        f.Directory.FailNext(FakeOperationKind.Add, absent.DistinguishedName, DirectoryErrorKind.AccessDenied);
        f.Harness.Directory.Dialogs.TypedConfirmAnswers.Enqueue(true);
        f.Dialogs.Operator = async preview =>
        {
            await Fixture.ExecuteAsync(preview);

            Assert.True(preview.CreatedObjects.SetEquals([refused.ObjectGuid, disabled.ObjectGuid]));
            Assert.Empty(preview.AppliedObjects);
            var row = Assert.Single(preview.GeneratedPasswords);
            Assert.Equal(disabled.DistinguishedName, row.Dn, StringComparer.OrdinalIgnoreCase);
            Assert.False(row.Succeeded);
            Assert.NotEqual(string.Empty, row.Message);
        };

        await f.PreviewAsync();

        Assert.NotNull(f.Directory.Snapshot(refused.DistinguishedName));
        Assert.Null(f.Directory.Snapshot(absent.DistinguishedName));
        Assert.Equal(absent.ObjectGuid, Assert.Single(f.Plan.Changes.Snapshot()).Target.ObjectGuid);
    }

    [Fact]
    public async Task TheUndoOfCreatedObjectsIsConfirmedByTyping_AndKeepsTheListOfPasswords()
    {
        var f = await Fixture.CreateAsync();
        var user = AddNewUser(f, "jnowak", PendingPassword.Generated(), enabled: true);
        var typed = f.Harness.Directory.Dialogs.TypedConfirmAnswers;
        typed.Enqueue(true);
        f.Dialogs.Operator = async preview =>
        {
            await Fixture.ExecuteAsync(preview);
            var rows = preview.GeneratedPasswords;
            preview.UndoCommand.Execute(null);

            typed.Enqueue(false);
            await Fixture.ExecuteAsync(preview);
            Assert.NotNull(f.Directory.Snapshot(user.DistinguishedName));

            typed.Enqueue(true);
            await Fixture.ExecuteAsync(preview);

            Assert.Null(f.Directory.Snapshot(user.DistinguishedName));
            Assert.Same(rows, preview.GeneratedPasswords);
            var asked = f.Harness.Directory.Dialogs.TypedConfirmations;
            Assert.Equal(3, asked.Count);
            Assert.Equal("1", asked[2].Expected);
            Assert.Contains("contoso.test", asked[2].Message, StringComparison.Ordinal);
            Assert.Contains("Rollback: PowerShell change plan", asked[2].Message, StringComparison.Ordinal);
        };

        await f.PreviewAsync();

        Assert.Equal(0, f.Plan.Changes.Count);
    }

    [Fact]
    public async Task APlanWithOnlyTypedPasswords_ListsNothingAndClosesWithoutAQuestion()
    {
        var f = await Fixture.CreateAsync();
        await f.AddAsync(f.Company.JanKowalski, new PendingPasswordResetOperation(TypedPassword()));
        f.Harness.Directory.Dialogs.TypedConfirmAnswers.Enqueue(true);
        f.Dialogs.Operator = async preview =>
        {
            await Fixture.ExecuteAsync(preview);

            Assert.False(preview.HasGeneratedPasswords);
            Assert.False(preview.ExportPasswordsCommand.CanExecute(null));
            Assert.True(await preview.CanCloseAsync());
        };

        await f.PreviewAsync();

        Assert.Equal(TypedText, PasswordSetOn(f, f.Company.JanKowalski));
        Assert.DoesNotContain(f.Harness.Directory.Dialogs.Shown, s => s.StartsWith("confirm:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheEndOfTheSession_DiscardsTheTypedPasswords_AlsoOneAddedAfterwards_AndKeepsTheEntries()
    {
        var f = await Fixture.CreateAsync();
        var password = TypedPassword();
        await f.AddAsync(f.Company.JanKowalski, new PendingPasswordResetOperation(password));

        await f.Harness.Directory.Sessions.DisconnectAsync();

        Assert.Null(password.Reveal());
        Assert.Equal(1, f.Plan.Changes.Count);

        // A command that was still on its way.
        var late = TypedPassword();
        AddNewUser(f, "jnowak", late);
        Assert.Null(late.Reveal());
        Assert.Equal(2, f.Plan.ObjectCount);
    }

    [Fact]
    public async Task ClosingTheWindow_DiscardsTheTypedPasswords()
    {
        var f = await Fixture.CreateAsync();
        var password = TypedPassword();
        AddNewUser(f, "jnowak", password);

        f.Window.Dispose();

        Assert.Null(password.Reveal());
    }
}
