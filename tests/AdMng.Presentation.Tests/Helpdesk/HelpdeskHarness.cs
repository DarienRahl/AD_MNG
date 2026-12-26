using System.Globalization;
using AdMng.Core.Helpdesk;
using AdMng.Presentation.PropertySheets;
using AdMng.Presentation.Tests.Dialogs;
using AdMng.Testing;

namespace AdMng.Presentation.Tests.Helpdesk;

/// <summary>
/// The presentation harness with the helpdesk schema (LAPS, BitLocker, linked value metadata), a LAPS password on the first
/// computer and two recovery keys below it. The pages are built as the property sheet will build them.
/// </summary>
internal sealed class HelpdeskHarness
{
    public const string LapsPassword = "Zażółć-gęślą#42";
    public const string LegacyPassword = "Stare!Hasło-7";
    public const string RecoveryPassword = "111111-222222-333333-444444-555555-666666-777777-888888";
    public const string SecondRecoveryPassword = "999999-888888-777777-666666-555555-444444-333333-222222";

    public static readonly Guid KeyId = new("4a1b2c3d-1111-2222-3333-444455556666");
    public static readonly Guid SecondKeyId = new("9f8e7d6c-1111-2222-3333-444455556666");

    /// <summary>Every attribute that holds a secret: none may be requested before the operator asks for it.</summary>
    public static readonly string[] SecretAttributeNames =
        ["msLAPS-Password", "msLAPS-EncryptedPassword", "ms-Mcs-AdmPwd", "msFVE-RecoveryPassword", "msFVE-KeyPackage"];

    private HelpdeskHarness(B2Harness b2)
    {
        B2 = b2;
    }

    public B2Harness B2 { get; }

    public FakeDirectorySession Session => B2.Session;

    public string Computer => B2.Company.Computer1;

    /// <param name="culture">UI language.</param>
    /// <param name="onDomainController">
    /// Connected to one domain controller's session, so that the session can be replaced without closing the directory.
    /// </param>
    public static async Task<HelpdeskHarness> CreateAsync(string culture = "en-US", bool onDomainController = false)
    {
        var info = CultureInfo.GetCultureInfo(culture);
        var b2 = onDomainController
            ? await B2Harness.CreateOnDomainControllerAsync(culture: info, helpdeskSchema: true)
            : await B2Harness.CreateAsync(info, helpdeskSchema: true);
        var harness = new HelpdeskHarness(b2);
        var time = b2.Time.GetUtcNow();
        harness.Session.SetValues(harness.Computer, LapsAttributes.WindowsPassword,
            FakeDirectoryBuilder.LapsJson("Administrator", LapsPassword, time.AddDays(-3)));
        harness.Session.SetValues(harness.Computer, LapsAttributes.WindowsExpiration, FileTime(time.AddDays(27)));
        harness.Session.SetValues(harness.Computer, LapsAttributes.LegacyPassword, LegacyPassword);
        harness.Session.SetValues(harness.Computer, LapsAttributes.LegacyExpiration, FileTime(time.AddDays(-2)));
        b2.Builder.AddBitLockerKey(harness.Computer, KeyId, RecoveryPassword, time.AddDays(-10));
        b2.Builder.AddBitLockerKey(harness.Computer, SecondKeyId, SecondRecoveryPassword, time.AddDays(-1));
        harness.Session.ClearOperations();
        return harness;
    }

    public static string FileTime(DateTimeOffset time) => Core.ActiveDirectory.AdConvert.ToFileTime(time).ToString(CultureInfo.InvariantCulture);

    /// <summary>The context of a sheet opened in the current session.</summary>
    public FieldContext Context() => new(B2.Services, B2.Sessions.Current!);

    /// <summary>Another session of the same directory becomes the current one (like a reconnect).</summary>
    public Task ReplaceSessionAsync() => B2.ReconnectAsync(new FakeDomainControllerSession(Session, "dc02.contoso.test"));

    public async Task<TPage> LoadAsync<TPage>(TPage page, string dn)
        where TPage : PropertyPageViewModel
    {
        var obj = await Session.GetAsync(dn, ["distinguishedName", "name", "objectClass"], TestContext.Current.CancellationToken);
        page.Load(obj!);
        return page;
    }

    /// <summary>The attributes every read and search asked for.</summary>
    public IEnumerable<string> RequestedAttributes() =>
        Session.Operations.SelectMany(o => o.Attributes.Concat(o.Search?.Attributes ?? []));

    public void AssertNoSecretAttributeWasRequested() =>
        Assert.DoesNotContain(RequestedAttributes(), a => SecretAttributeNames.Contains(a, StringComparer.OrdinalIgnoreCase));

    /// <summary>No secret is in the toasts, the dialogs, the change log or <paramref name="more"/> (statuses, ToString).</summary>
    public void AssertNoSecretShown(params object?[] more)
    {
        string[] secrets = [LapsPassword, LegacyPassword, RecoveryPassword, SecondRecoveryPassword];
        var texts = new List<string>();
        texts.AddRange(B2.Notifications.Items.Select(i => i.Message));
        texts.AddRange(B2.Dialogs.Shown);
        texts.AddRange(B2.Dialogs.Errors.Select(e => e.Title + e.Message));
        texts.AddRange(B2.AuditLog.Entries.Select(e => $"{e.OldValue}|{e.NewValue}|{e.Error}|{e}"));
        texts.AddRange(more.Select(m => m?.ToString() ?? string.Empty));
        foreach (var secret in secrets)
        {
            Assert.DoesNotContain(texts, t => t.Contains(secret, StringComparison.Ordinal));
        }
    }
}
