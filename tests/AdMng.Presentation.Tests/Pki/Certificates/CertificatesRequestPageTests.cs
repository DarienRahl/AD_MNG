using System.Globalization;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.KeyFiles;
using AdMng.Core.Pki.Requests;
using AdMng.Presentation.Changes;
using AdMng.Presentation.Errors;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Feedback;
using AdMng.Presentation.Pki.Certificates;
using AdMng.Presentation.Tests.TestDoubles;
using AdMng.Testing;
using AdMng.Testing.Pki;

namespace AdMng.Presentation.Tests.Pki.Certificates;

/// <summary>
/// <i>Wystaw certyfikat…</i> (docs/dev/p2b-certificate-issuance.md) over the fake directory, CA and file store with the real
/// reader, planner, executor and server issuer: the request file and its refusals, the templates, the server names, subject,
/// password and file, the preview, every answer of the CA, the file that could not be written and the close question, the saved
/// certificate with its chain, and that no password reaches the audit, the preview, the script or a text of the page.
/// </summary>
public sealed class CertificatesRequestPageTests
{
    private const string Password = "Zażółć-nie-przechodzi";
    private const string GoodPassword = "Kontoso!Serwer#2026";

    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string RequestFile => Path.Combine(KeyFileSamples.Root, "www.req");

    private static string PfxFile => Path.Combine(KeyFileSamples.Root, "www.pfx");

    private static async Task<(CertificatesHarness Harness, CertificatesRequestPageViewModel Page, List<PkiPageRequest> Navigated)> CreateAsync(
        CultureInfo? culture = null)
    {
        var h = await CertificatesHarness.CreateAsync(culture, sigFiles: false);
        h.Pki.Builder.AddCertificateRequestSample(h.Pki.Company, h.Pki.Sample);
        h.Files.AddFolder(KeyFileSamples.Root);
        var navigated = new List<PkiPageRequest>();
        var page = new CertificatesRequestPageViewModel(h.WindowServices(), navigated.Add);
        await page.ActivateAsync(null);
        return (h, page, navigated);
    }

    private static async Task OpenRequestAsync(CertificatesHarness h, CertificatesRequestPageViewModel page, byte[] request)
    {
        h.Files.AddFile(RequestFile, request);
        h.B2.Files.NextOpenPath = RequestFile;
        await page.BrowseRequestCommand.ExecuteAsync(null);
    }

    private static void Choose(CertificatesRequestPageViewModel page, string cn) =>
        page.SelectedTemplate = page.Templates.Single(t => t.Cn == cn);

    /// <summary>The preview runs its plan; what it showed is kept.</summary>
    private static PreviewSeen Run(CertificatesHarness h, Func<ChangePlanPreviewViewModel, Task>? then = null)
    {
        var seen = new PreviewSeen();
        h.CertificateDialogs.Preview = async preview =>
        {
            seen.ExecuteByEnter = preview.IsExecuteDefault;
            seen.Rows = [.. preview.Rows.Select(r => $"{r.Name}|{r.Attribute}|{r.Before}|{r.After}|{r.IssueText}")];
            seen.Script = preview.PowerShellScript;
            await preview.ExecuteCommand.ExecuteAsync(null);
            if (then is not null)
            {
                await then(preview);
            }
        };
        return seen;
    }

    private static void FillServer(CertificatesRequestPageViewModel page, string names, string password = GoodPassword)
    {
        page.IsServerKey = true;
        page.NameInput = names;
        page.AddNameCommand.Execute(null);
        page.PasswordInput = new FakePasswordInput(password);
        page.RepeatPasswordInput = new FakePasswordInput(password);
        Choose(page, CertificateRequestTemplates.Server);
        page.PfxPath = PfxFile;
    }

    private static void FailTheMoveTo(CertificatesHarness h, string path) => h.Files.FailChange = operation =>
        operation.StartsWith("Move ", StringComparison.Ordinal) && operation.EndsWith(" -> " + path, StringComparison.Ordinal)
            ? KeyFileErrorKind.Locked
            : null;

    [Fact]
    public async Task ARequestFile_IsShown_AndItsTemplates_SayWhyTheyDoNotTakeIt()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;

        Assert.True(page.HasLoaded);
        Assert.True(page.IsFromFile);
        Assert.Empty(page.Templates);
        Assert.Equal("Otwórz plik żądania, żeby zobaczyć, które szablony go przyjmą.", page.TemplateNotice);
        Assert.False(page.PreviewCommand.CanExecute(null));
        Assert.Equal("Najpierw otwórz plik żądania.", page.PreviewDisabledReason);

        await OpenRequestAsync(h, page, RequestSamples.Web("www.contoso.test", "intranet.contoso.test"));

        Assert.True(page.HasRequest);
        Assert.Empty(page.RefusalLines);
        Assert.Empty(page.RequestError);
        Assert.Contains(page.RequestLines, l => l.Label == "Alternatywne nazwy" && l.Value.Contains("DNS: intranet.contoso.test", StringComparison.Ordinal));
        Assert.Contains(page.RequestLines, l => l.Label == "Klucz" && l.Value == "RSA (2048 bitów)");
        Assert.Contains(page.RequestLines, l => l.Label == "Podpis żądania" && l.Value == "poprawny");

        var server = page.Templates.Single(t => t.Cn == CertificateRequestTemplates.Server);
        Assert.True(server.IsSelectable);
        Assert.Empty(server.BlockerText);
        Assert.Contains("co najmniej 2048 bitów", server.DetailText, StringComparison.Ordinal);
        Assert.False(page.Templates.Single(t => t.Cn == CertificateRequestTemplates.ClientAndServer).IsSelectable);
        Assert.Contains("pozwala się logować", page.Templates.Single(t => t.Cn == CertificateRequestTemplates.ClientAndServer).BlockerText, StringComparison.Ordinal);
        Assert.Contains("inny algorytm klucza", page.Templates.Single(t => t.Cn == CertificateRequestTemplates.ServerEcc).BlockerText, StringComparison.Ordinal);
        Assert.Contains(page.Templates, t => !t.IsSelectable && t.BlockerText.Contains("nazwy buduje urząd", StringComparison.Ordinal));
        // The templates that take the request come first.
        Assert.True(page.Templates.Select(t => t.IsSelectable).SequenceEqual(page.Templates.Select(t => t.IsSelectable).OrderByDescending(s => s)));

        Choose(page, CertificateRequestTemplates.Server);
        Assert.Contains("Nazwy certyfikatu pochodzą z żądania.", page.Requirements);
        Assert.Contains("Szablon pozwala eksportować klucz.", page.Requirements);
        Assert.Contains("Zatwierdzenie nie jest potrzebne.", page.Requirements);
        Assert.Null(page.PreviewDisabledReason);
        Assert.True(page.PreviewCommand.CanExecute(null));

        Choose(page, CertificateRequestTemplates.ServerWithApproval);
        Assert.Contains("Żądanie będzie czekać na menedżera certyfikatów.", page.TemplateWarnings);

        // A disabled template cannot be sent.
        Choose(page, CertificateRequestTemplates.ClientAndServer);
        Assert.False(page.PreviewCommand.CanExecute(null));

        // Another path in the box: the request that was read is not it any more.
        page.RequestFilePath = Path.Combine(KeyFileSamples.Root, "inny.req");
        Assert.False(page.HasRequest);
        Assert.Empty(page.Templates);
    }

    [Theory]
    [InlineData("upn", "tożsamość użytkownika")]
    [InlineData("dc", "kontrolera domeny")]
    [InlineData("text", "nie można go odczytać")]
    [InlineData("large", "większy niż 64 KiB")]
    public async Task ARefusedRequest_SaysWhy_AndIsNotSent(string kind, string expected)
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        var request = kind switch
        {
            "upn" => RequestSamples.Pkcs10("CN=Zofia Łęcka", r => r.CertificateExtensions.Add(
                RequestSamples.SanOtherName(RequestSamples.UpnOtherNameOid, "zofia.lecka@contoso.test"))),
            "dc" => RequestSamples.Web("dc01.contoso.test"),
            "text" => "to nie jest żądanie"u8.ToArray(),
            _ => new byte[CertificateRequestReader.MaximumSize + 1],
        };

        await OpenRequestAsync(h, page, request);

        var refusal = Assert.Single(page.RefusalLines);
        Assert.Contains(expected, refusal, StringComparison.Ordinal);
        Assert.Equal(kind is "upn" or "dc", page.HasRequest);
        Assert.False(page.PreviewCommand.CanExecute(null));

        // Whatever the template is: every one is listed, none takes it, and the notice and the summary say so.
        Assert.Null(page.SelectedTemplate);
        Assert.Empty(page.Requirements);
        Assert.All(page.Templates, t => Assert.False(t.IsSelectable));
        if (page.HasRequest)
        {
            Assert.NotEmpty(page.Templates);
            Assert.Equal("Żądanie jest odrzucane, więc nie przyjmie go żaden szablon (zobacz powody).", page.TemplateNotice);
            Assert.StartsWith("Szablony, które przyjmą żądanie: 0 z ", page.Status.Current.Message, StringComparison.Ordinal);

            // A request that is not refused, opened next, can be sent again.
            await OpenRequestAsync(h, page, RequestSamples.Web("www.contoso.test"));
            Assert.Contains(page.Templates, t => t.IsSelectable);
            Assert.Empty(page.TemplateNotice);
        }
    }

    [Fact]
    public async Task AFileThatCannotBeRead_SaysWhy()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        page.RequestFilePath = Path.Combine(KeyFileSamples.Root, "brak.req");

        Assert.True(page.ReadRequestCommand.CanExecute(null));
        await page.ReadRequestCommand.ExecuteAsync(null);

        Assert.StartsWith("Nie można odczytać pliku:", page.RequestError, StringComparison.Ordinal);
        Assert.False(page.HasRequest);
        Assert.Empty(page.RefusalLines);
    }

    [Fact]
    public async Task APathChangedWhileAFileIsRead_DropsWhatWasBeingRead()
    {
        var h = await CertificatesHarness.CreateAsync(sigFiles: false);
        using var _ = h;
        h.Pki.Builder.AddCertificateRequestSample(h.Pki.Company, h.Pki.Sample);
        h.Files.AddFile(RequestFile, RequestSamples.Web("www.contoso.test"));
        var files = new GatedReads(h.Files);
        using var page = new CertificatesRequestPageViewModel(h.WindowServices(files));
        await page.ActivateAsync(null);

        page.RequestFilePath = RequestFile;
        var reading = page.ReadRequestCommand.ExecuteAsync(null);
        page.RequestFilePath = Path.Combine(KeyFileSamples.Root, "inny.req");
        files.Open();
        await reading;

        Assert.False(page.HasRequest);
        Assert.Empty(page.RequestLines);
        Assert.Empty(page.Templates);
    }

    [Fact]
    public async Task ARequestFromAFile_GoesThroughThePreview_AndItsCertificateIsSavedWithTheChain()
    {
        var (h, page, navigated) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        using var folder = new TempFolder();
        await OpenRequestAsync(h, page, RequestSamples.Web("www.contoso.test", "intranet.contoso.test"));
        Choose(page, CertificateRequestTemplates.Server);
        var seen = Run(h);

        await page.PreviewCommand.ExecuteAsync(null);

        Assert.False(seen.ExecuteByEnter);
        var row = Assert.Single(seen.Rows);
        Assert.Contains(CertificateRequestTemplates.Server, row, StringComparison.Ordinal);
        Assert.Contains("intranet.contoso.test", row, StringComparison.Ordinal);
        Assert.Contains("klucz z żądania: RSA (2048 bitów)", row, StringComparison.Ordinal);
        Assert.Contains("certreq -submit", seen.Script, StringComparison.Ordinal);
        Assert.Contains("Wystąp o certyfikat z pliku żądania", h.CertificateDialogs.Previews);
        var result = Assert.IsType<RequestResultViewModel>(page.Result);
        Assert.Equal("Wystawiono certyfikat", result.StatusText);
        Assert.False(result.IsFailure);
        Assert.Empty(result.Message);
        Assert.Equal("Identyfikator żądania: 1", result.RequestIdText);
        Assert.StartsWith("Numer seryjny: ", result.SerialText, StringComparison.Ordinal);
        Assert.True(result.CanSaveCertificate);
        Assert.False(result.CanSavePfxAgain);
        Assert.False(result.CanShowFolder);
        Assert.True(page.SaveCertificateCommand.CanExecute(null));
        Assert.DoesNotContain(h.Files.Files, f => f.EndsWith(".pfx", StringComparison.OrdinalIgnoreCase));

        var audit = Assert.Single(h.B2.AuditLog.Entries);
        Assert.Equal("SubmitCertificateRequest", audit.Action);
        Assert.DoesNotContain("contoso.test", audit.NewValue, StringComparison.Ordinal);

        var pem = Path.Combine(folder.Path, "www.pem");
        h.B2.Files.NextSavePath = pem;
        await page.SaveCertificateCommand.ExecuteAsync(null);
        Assert.Equal("www.contoso.test.pem", h.B2.Files.LastDefaultFileName);
        var text = await File.ReadAllTextAsync(pem, Ct);
        var blocks = text.Split("-----BEGIN CERTIFICATE-----", StringSplitOptions.None).Length - 1;
        Assert.True(blocks >= 2, "the certificate and its chain");
        Assert.Equal(PageStatusKind.Done, page.Status.Current.Kind);
        Assert.Contains("www.pem", page.Status.Current.Message, StringComparison.Ordinal);

        var p7b = Path.Combine(folder.Path, "www.p7b");
        h.B2.Files.NextSavePath = p7b;
        await page.SaveCertificateCommand.ExecuteAsync(null);
        var cms = new SignedCms();
        cms.Decode(await File.ReadAllBytesAsync(p7b, Ct));
        Assert.Equal(blocks, cms.Certificates.Count);

        var cer = Path.Combine(folder.Path, "www.cer");
        h.B2.Files.NextSavePath = cer;
        await page.SaveCertificateCommand.ExecuteAsync(null);
        using var certificate = X509CertificateLoader.LoadCertificate(await File.ReadAllBytesAsync(cer, Ct));
        Assert.Equal(h.IssuingCa.Records.Single().CertificateDer, certificate.RawData);

        page.OpenInCaCommand.Execute(null);
        var opened = Assert.Single(navigated);
        Assert.Equal((PkiPageKind.CaDatabase, 1), (opened.Kind, opened.RequestId!.Value));
        Assert.EndsWith(",CN=Enrollment Services," + PkiSamples.PublicKeyServicesDn, opened.CaDn, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APendingRequest_PointsToTheCaDatabase()
    {
        var (h, page, navigated) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        h.IssuingCa.TemplateDispositions[CertificateRequestTemplates.ServerWithApproval] = CaSubmitDisposition.UnderSubmission;
        await OpenRequestAsync(h, page, RequestSamples.Web("www.contoso.test"));
        Choose(page, CertificateRequestTemplates.ServerWithApproval);
        Run(h);

        await page.PreviewCommand.ExecuteAsync(null);

        var result = page.Result!;
        Assert.Equal("Żądanie czeka na zatwierdzenie", result.StatusText);
        Assert.Contains("W bazie urzędu", result.Message, StringComparison.Ordinal);
        Assert.False(result.IsFailure);
        Assert.False(result.CanSaveCertificate);
        Assert.False(page.SaveCertificateCommand.CanExecute(null));
        Assert.True(result.CanOpenInCa);
        page.OpenInCaCommand.Execute(null);
        Assert.Equal(1, Assert.Single(navigated).RequestId);
    }

    [Fact]
    public async Task ADeniedRequest_SaysWhy()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        h.IssuingCa.DefaultDisposition = CaSubmitDisposition.Denied;
        await OpenRequestAsync(h, page, RequestSamples.Web("www.contoso.test"));
        Choose(page, CertificateRequestTemplates.Server);
        Run(h);

        await page.PreviewCommand.ExecuteAsync(null);

        var result = page.Result!;
        Assert.Equal("Urząd odrzucił żądanie", result.StatusText);
        Assert.NotEmpty(result.Message);
        Assert.True(result.IsFailure);
        Assert.False(result.CanSaveCertificate);
    }

    [Fact]
    public async Task UndoInThePreview_RevokesTheCertificate_AndTheResultSaysSo()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await OpenRequestAsync(h, page, RequestSamples.Web("www.contoso.test"));
        Choose(page, CertificateRequestTemplates.Server);
        Run(h, async preview =>
        {
            preview.UndoCommand.Execute(null);
            await preview.ExecuteCommand.ExecuteAsync(null);
        });

        await page.PreviewCommand.ExecuteAsync(null);

        var result = page.Result!;
        Assert.Equal("Certyfikat odwołano", result.StatusText);
        Assert.True(result.IsFailure);
        Assert.False(result.CanSaveCertificate);
        Assert.Equal(CaRowDisposition.Revoked, h.IssuingCa.Records.Single().Disposition);
    }

    [Fact]
    public async Task ThePreviewClosedWithoutRunning_SendsNothing_AndKeepsWhatWasTyped()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        FillServer(page, "www.contoso.test");

        await page.PreviewCommand.ExecuteAsync(null);

        Assert.Single(h.CertificateDialogs.Previews);
        Assert.Null(page.Result);
        Assert.DoesNotContain(h.Ca.Calls, c => c.Operation == "Submit");
        Assert.Equal(GoodPassword, ((FakePasswordInput)page.PasswordInput!).Password);
        Assert.Equal("www.contoso.test", Assert.Single(page.Names).Text);
    }

    [Fact]
    public async Task TheServerForm_ChecksNamesSubjectAndPassword()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        page.IsServerKey = true;
        Assert.Equal("Dodaj co najmniej jedną nazwę DNS lub adres IP i popraw odrzucone.", page.PreviewDisabledReason);

        page.NameInput = "www.contoso.test, zażółć.contoso.test;10.0.0.5  www..contoso";
        page.AddNameCommand.Execute(null);

        Assert.Equal(["Nazwa DNS", "Nazwa DNS", "Adres IP", "Nazwa DNS"], page.Names.Select(n => n.KindText));
        Assert.StartsWith("Wysyłana jako: xn--", page.Names[1].SentAsText, StringComparison.Ordinal);
        Assert.True(page.Names[3].HasProblem);
        Assert.Contains("Etykieta", page.Names[3].ProblemText, StringComparison.Ordinal);
        Assert.Empty(page.NameInput);
        page.RemoveNameCommand.Execute(page.Names[3]);
        page.NameInput = "WWW.contoso.test";
        page.AddNameCommand.Execute(null);
        Assert.Equal("Ta nazwa jest już na liście.", page.Names[3].ProblemText);
        Assert.False(page.PreviewCommand.CanExecute(null));
        page.RemoveNameCommand.Execute(page.Names[3]);

        Assert.Equal("Domyślnie: www.contoso.test", page.CommonNameDefault);
        page.Country = "Polska";
        Assert.Contains("Kraj (C)", page.SubjectProblem, StringComparison.Ordinal);
        Assert.Equal("Popraw pola podmiotu.", page.PreviewDisabledReason);
        page.Country = "pl";
        page.Organization = "Contoso Sp. z o.o.";
        Assert.Empty(page.SubjectProblem);

        // The templates of a server certificate: what does not export or waits for a manager stays listed, disabled.
        Assert.Contains("nie pozwala eksportować klucza",
            page.Templates.Single(t => t.Cn == CertificateRequestTemplates.ServerNotExportable).BlockerText, StringComparison.Ordinal);
        Assert.Contains("wymaga zatwierdzenia",
            page.Templates.Single(t => t.Cn == CertificateRequestTemplates.ServerWithApproval).BlockerText, StringComparison.Ordinal);
        Choose(page, CertificateRequestTemplates.Server);
        Assert.Equal("Wskaż plik .pfx.", page.PreviewDisabledReason);
        h.B2.Files.NextSavePath = PfxFile;
        await page.BrowsePfxCommand.ExecuteAsync(null);
        Assert.Equal("www.contoso.test.pfx", h.B2.Files.LastDefaultFileName);
        Assert.Equal(PfxFile, page.PfxPath);
        Assert.Null(page.PreviewDisabledReason);

        // Passwords: two boxes, the same, long enough and printable ASCII.
        page.PasswordInput = new FakePasswordInput(GoodPassword);
        page.RepeatPasswordInput = new FakePasswordInput(GoodPassword + "x");
        await page.PreviewCommand.ExecuteAsync(null);
        Assert.Equal("Hasła różnią się od siebie.", page.PasswordProblem);
        page.PasswordInput = new FakePasswordInput("krótkie");
        page.RepeatPasswordInput = new FakePasswordInput("krótkie");
        await page.PreviewCommand.ExecuteAsync(null);
        Assert.Equal("Hasło jest krótsze niż 12 znaków.", page.PasswordProblem);
        page.PasswordInput = new FakePasswordInput(Password);
        page.RepeatPasswordInput = new FakePasswordInput(Password);
        await page.PreviewCommand.ExecuteAsync(null);
        Assert.NotEmpty(page.PasswordProblem);
        Assert.Empty(h.CertificateDialogs.Previews);
    }

    [Fact]
    public async Task AServerCertificate_IsMadeAndWritten_AndThePasswordIsNowhere()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        FillServer(page, "www.contoso.test 10.0.0.5");
        page.Organization = "Contoso";
        var password = (FakePasswordInput)page.PasswordInput!;
        var seen = Run(h);

        await page.PreviewCommand.ExecuteAsync(null);

        Assert.False(seen.ExecuteByEnter);
        var row = Assert.Single(seen.Rows);
        Assert.Contains("www.contoso.test, 10.0.0.5", row, StringComparison.Ordinal);
        Assert.Contains("nowy klucz RSA 2048 bitów, utworzony w pamięci", row, StringComparison.Ordinal);
        Assert.Contains("plik www.pfx", row, StringComparison.Ordinal);
        Assert.Contains("certreq -new", seen.Script, StringComparison.Ordinal);

        var result = page.Result!;
        Assert.Equal("Wystawiono certyfikat i zapisano go z kluczem", result.StatusText);
        Assert.Equal("Plik: www.pfx", result.FileText);
        Assert.False(result.IsFailure);
        Assert.True(result.CanSaveCertificate);
        Assert.True(result.CanShowFolder);
        page.ShowFolderCommand.Execute(null);
        Assert.Equal([PfxFile], h.CertificateDialogs.ShownInFolder);

        var content = h.Files.Content(PfxFile)!;
        var pkcs12 = Pkcs12Info.Decode(content, out var consumed);
        Assert.Equal(content.Length, consumed);
        Assert.True(pkcs12.VerifyMac(GoodPassword));

        Assert.True(password.Cleared);
        Assert.Null(result.Change.Change.Password);
        Assert.Empty(page.PasswordProblem);
        Assert.DoesNotContain(GoodPassword, seen.Script, StringComparison.Ordinal);
        Assert.DoesNotContain(seen.Rows, r => r.Contains(GoodPassword, StringComparison.Ordinal));
        Assert.All(h.B2.AuditLog.Entries, e => Assert.DoesNotContain(GoodPassword, e.ToString(), StringComparison.Ordinal));
        Assert.DoesNotContain(GoodPassword, page.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(GoodPassword, result.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(page.GetType().GetProperties()
            .Where(p => p.PropertyType == typeof(string)).Select(p => p.GetValue(page) as string), v => v?.Contains(GoodPassword, StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task AWildcardName_HasToBeTyped()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        FillServer(page, "*.contoso.test");
        Assert.Contains(page.TemplateWarnings, w => w.Contains("gwiazdką", StringComparison.Ordinal));
        Run(h);

        h.B2.Dialogs.TypedConfirmAnswers.Enqueue(false);
        await page.PreviewCommand.ExecuteAsync(null);
        Assert.Null(page.Result);
        Assert.DoesNotContain(h.Ca.Calls, c => c.Operation == "Submit");

        h.B2.Dialogs.TypedConfirmAnswers.Enqueue(true);
        await page.PreviewCommand.ExecuteAsync(null);

        Assert.Equal("*.contoso.test", h.B2.Dialogs.TypedConfirmations[0].Expected);
        Assert.Equal("Wystawiono certyfikat i zapisano go z kluczem", page.Result!.StatusText);
    }

    [Fact]
    public async Task APendingServerCertificate_IsAFailure_WithTheRequestToDeny()
    {
        var (h, page, navigated) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        h.IssuingCa.DefaultDisposition = CaSubmitDisposition.UnderSubmission;
        FillServer(page, "www.contoso.test");
        Run(h);

        await page.PreviewCommand.ExecuteAsync(null);

        var result = page.Result!;
        Assert.Equal("Żądanie czeka na zatwierdzenie", result.StatusText);
        Assert.Contains("klucz odrzucono", result.Message, StringComparison.Ordinal);
        Assert.True(result.IsFailure);
        Assert.False(result.CanSaveCertificate);
        Assert.False(page.HasUnwrittenPfx);
        Assert.Null(h.Files.Content(PfxFile));
        page.OpenInCaCommand.Execute(null);
        Assert.Equal(1, Assert.Single(navigated).RequestId);
    }

    [Theory]
    [InlineData(false, "go nie odesłał")]
    [InlineData(true, "nie pasuje do nowego klucza")]
    public async Task AnIssuedCertificateWithoutItsPfx_SaysToRevokeIt(bool ofAnotherKey, string expected)
    {
        var (h, page, navigated) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        h.IssuingCa.AnswerCertificate = ofAnotherKey ? PkiSamples.DcLdapsDer() : [];
        FillServer(page, "www.contoso.test");
        Run(h);

        await page.PreviewCommand.ExecuteAsync(null);

        var result = page.Result!;
        Assert.Single(h.IssuingCa.Records, r => r.CertificateDer is not null);
        Assert.Equal("Certyfikat wystawiony, ale plik .pfx nie powstał: odwołaj certyfikat", result.StatusText);
        Assert.Contains(expected, result.Message, StringComparison.Ordinal);
        Assert.True(result.IsFailure);
        Assert.False(result.CanSaveCertificate);
        Assert.False(page.SaveCertificateCommand.CanExecute(null));
        Assert.False(page.HasUnwrittenPfx);
        Assert.Null(h.Files.Content(PfxFile));
        page.OpenInCaCommand.Execute(null);
        Assert.Equal(1, Assert.Single(navigated).RequestId);
    }

    [Fact]
    public async Task ASubmitWithoutAnAnswer_MayHaveIssued_AndPointsToTheRequestsSinceThen()
    {
        var (h, page, navigated) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        h.IssuingCa.FailNext = CaErrorKind.Timeout;
        await OpenRequestAsync(h, page, RequestSamples.Web("www.contoso.test"));
        Choose(page, CertificateRequestTemplates.Server);
        // The plan reads the roles first: the time-out is the submit's.
        h.IssuingCa.FailNext = null;
        h.CertificateDialogs.Preview = async preview =>
        {
            h.IssuingCa.FailNext = CaErrorKind.Timeout;
            await preview.ExecuteCommand.ExecuteAsync(null);
        };

        await page.PreviewCommand.ExecuteAsync(null);

        var result = page.Result!;
        Assert.Equal("Urząd mógł wystawić certyfikat", result.StatusText);
        Assert.True(result.IsFailure);
        Assert.True(result.CanOpenInCa);
        page.OpenInCaCommand.Execute(null);
        var opened = Assert.Single(navigated);
        Assert.Null(opened.RequestId);
        Assert.NotNull(opened.SubmittedFrom);
    }

    [Fact]
    public async Task AnUnwrittenPfx_KeepsItsBytes_UntilItIsSavedAgain()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        FillServer(page, "www.contoso.test");
        FailTheMoveTo(h, PfxFile);
        Run(h);

        await page.PreviewCommand.ExecuteAsync(null);

        var result = page.Result!;
        Assert.Equal("Certyfikat wystawiony, ale nie zapisano pliku .pfx", result.StatusText);
        Assert.Contains("otwarty w innym programie", result.Message, StringComparison.Ordinal);
        Assert.True(result.IsFailure);
        Assert.True(result.CanSavePfxAgain);
        Assert.True(page.HasUnwrittenPfx);
        Assert.Equal(PageStatusKind.Attention, page.Status.Current.Kind);
        Assert.Contains("Zapisz go ponownie", page.Status.Current.Message, StringComparison.Ordinal);
        Assert.Equal("Najpierw zapisz plik .pfx poprzedniego certyfikatu.", page.PreviewDisabledReason);
        Assert.False(page.PreviewCommand.CanExecute(null));

        // Another DC or a disconnect do not lose it (the bytes are the only copy of the key).
        await h.B2.Sessions.DisconnectAsync();
        Assert.True(page.HasUnwrittenPfx);
        Assert.False(page.Result!.CanOpenInCa);

        h.Files.FailChange = null;
        var other = Path.Combine(KeyFileSamples.Root, "www-2.pfx");
        h.B2.Files.NextSavePath = other;
        Assert.True(page.SavePfxAgainCommand.CanExecute(null));
        await page.SavePfxAgainCommand.ExecuteAsync(null);

        Assert.False(page.HasUnwrittenPfx);
        Assert.Equal("Wystawiono certyfikat i zapisano go z kluczem", page.Result!.StatusText);
        Assert.Equal("Plik: www-2.pfx", page.Result.FileText);
        Assert.True(Pkcs12Info.Decode(h.Files.Content(other)!, out _).VerifyMac(GoodPassword));
    }

    [Fact]
    public async Task ANewRequest_GivesUpAnUnwrittenPfx_OnlyAfterAsking()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        FillServer(page, "www.contoso.test");
        FailTheMoveTo(h, PfxFile);
        Run(h);
        await page.PreviewCommand.ExecuteAsync(null);

        h.B2.Dialogs.ConfirmAnswers.Enqueue(false);
        await page.NewRequestCommand.ExecuteAsync(null);
        Assert.True(page.HasUnwrittenPfx);
        Assert.NotEmpty(page.Names);

        h.B2.Dialogs.ConfirmAnswers.Enqueue(true);
        await page.NewRequestCommand.ExecuteAsync(null);
        Assert.Null(page.Result);
        Assert.Empty(page.Names);
        Assert.Empty(page.PfxPath);
        Assert.All(h.B2.Dialogs.ConfirmDestructive, Assert.True);
    }

    [Fact]
    public async Task ClosingTheWindow_WithAnUnwrittenPfx_AsksFirst()
    {
        var h = await CertificatesHarness.CreateAsync(sigFiles: false);
        using var _ = h;
        h.Pki.Builder.AddCertificateRequestSample(h.Pki.Company, h.Pki.Sample);
        h.Files.AddFolder(KeyFileSamples.Root);
        using var window = h.WindowServices().CreateWindow(new PkiPageRequest(PkiPageKind.Request));
        await window.InitializeAsync();
        var page = Assert.IsType<CertificatesRequestPageViewModel>(window.CurrentPage);
        FillServer(page, "www.contoso.test");
        FailTheMoveTo(h, PfxFile);
        Run(h);
        await page.PreviewCommand.ExecuteAsync(null);
        Assert.True(page.HasUnwrittenPfx);

        h.B2.Dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(await window.CanCloseAsync());
        Assert.Contains(h.B2.Dialogs.Shown, s => s.Contains("Pliku .pfx nie zapisano", StringComparison.Ordinal));

        h.B2.Dialogs.ConfirmAnswers.Enqueue(true);
        Assert.True(await window.CanCloseAsync());
    }

    [Fact]
    public async Task TheConnectionWindow_CanSeeAnUnwrittenPfx_AndAskForIt()
    {
        var h = await CertificatesHarness.CreateAsync(sigFiles: false);
        using var _ = h;
        h.Pki.Builder.AddCertificateRequestSample(h.Pki.Company, h.Pki.Sample);
        h.Files.AddFolder(KeyFileSamples.Root);
        using var window = h.WindowServices().CreateWindow(new PkiPageRequest(PkiPageKind.Request));
        await window.InitializeAsync();
        var page = Assert.IsType<CertificatesRequestPageViewModel>(window.CurrentPage);
        Assert.False(window.HasUnwrittenPfx);
        Assert.True(await window.ConfirmDiscardUnwrittenPfxAsync());

        FillServer(page, "www.contoso.test");
        FailTheMoveTo(h, PfxFile);
        Run(h);
        await page.PreviewCommand.ExecuteAsync(null);

        Assert.True(window.HasUnwrittenPfx);
        h.B2.Dialogs.ConfirmAnswers.Enqueue(false);
        Assert.False(await window.ConfirmDiscardUnwrittenPfxAsync());
        h.B2.Dialogs.ConfirmAnswers.Enqueue(true);
        Assert.True(await window.ConfirmDiscardUnwrittenPfxAsync());
        Assert.True(window.HasUnwrittenPfx); // only the answer: the bytes go when the window does
    }

    [Fact]
    public async Task ANewSession_ForgetsAResultThatNeedsNothing()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await OpenRequestAsync(h, page, RequestSamples.Web("www.contoso.test"));
        Choose(page, CertificateRequestTemplates.Server);
        Run(h);
        await page.PreviewCommand.ExecuteAsync(null);
        Assert.NotNull(page.Result);

        await h.B2.Sessions.DisconnectAsync();

        Assert.Null(page.Result);
        Assert.Empty(page.Templates);
        Assert.False(page.PreviewCommand.CanExecute(null));
        // The operator's request file stays in the form.
        Assert.True(page.HasRequest);
    }

    [Fact]
    public async Task TheLanguageSwitch_RebuildsTheTexts()
    {
        var (h, page, _) = await CreateAsync();
        using var __ = h;
        using var ___ = page;
        await OpenRequestAsync(h, page, RequestSamples.Web("www.contoso.test"));
        Choose(page, CertificateRequestTemplates.Server);
        Run(h);
        await page.PreviewCommand.ExecuteAsync(null);
        var changed = new List<string?>();
        page.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        h.B2.Localizer.SetCulture(English);

        Assert.Equal("Issue a certificate…", page.Title);
        Assert.Contains(page.RequestLines, l => l.Label == "Alternative names");
        Assert.Equal(CertificateRequestTemplates.Server, page.SelectedTemplate?.Cn);
        Assert.Contains("The names of the certificate come from the request.", page.Requirements);
        Assert.Equal("The certificate was issued", page.Result!.StatusText);
        Assert.Contains(nameof(page.SelectedTemplate), changed);
        Assert.Contains(nameof(page.SelectedEncryption), changed);
    }

    [Fact]
    public async Task TheCaDatabase_SavesTheCertificateOfAnIssuedRow()
    {
        var h = await CertificatesHarness.CreateAsync(sigFiles: false);
        using var _ = h;
        using var folder = new TempFolder();
        var (certificate, key) = KeyFileSamples.IssueSigningCertificate(
            (await h.Issuance.ReadPeopleAsync([h.Sample.Lucja], Ct)).Single(), 0x6B01);
        using (key)
        {
            h.IssuingCa.AddIssued(certificate, @"CONTOSO\lucja", CertificateRequestTemplates.Server, PkiSamples.Now.AddDays(-1));
        }

        h.IssuingCa.AddPending(RequestSamples.Web("www.contoso.test"), @"CONTOSO\lucja", CertificateRequestTemplates.Server, PkiSamples.Now);
        using var page = new CertificatesCaDatabasePageViewModel(h.WindowServices());
        await page.ActivateAsync(null);
        page.SelectedAuthority = page.Authorities.Single(a => a.Ca == KeyFileSamples.IssuingCa);
        page.SelectedView = page.Views.First(v => v.View is null);
        await page.LoadAsync();

        page.SelectedRow = page.Rows.Single(r => r.Disposition == CaRowDisposition.Pending);
        Assert.False(page.SaveCertificateCommand.CanExecute(null));
        page.SelectedRow = page.Rows.Single(r => r.Disposition == CaRowDisposition.Issued);
        Assert.True(page.SaveCertificateCommand.CanExecute(null));
        var path = Path.Combine(folder.Path, "lucja.pem");
        h.B2.Files.NextSavePath = path;
        await page.SaveCertificateCommand.ExecuteAsync(null);

        Assert.Contains("BEGIN CERTIFICATE", await File.ReadAllTextAsync(path, Ct), StringComparison.Ordinal);
        Assert.Equal(PageStatusKind.Done, page.Status.Current.Kind);
        Assert.Empty(h.B2.AuditLog.Entries);
    }

    [Theory]
    [InlineData("pl-PL")]
    [InlineData("en-US")]
    public void TheFixedMessagesAndTheIssuesOfARequest_AreSaidInTheUiLanguage(string culture)
    {
        var localizer = new ResxLocalizer(CultureInfo.GetCultureInfo(culture));
        var errors = new ErrorTranslator(localizer);
        string[] messages =
        [
            BatchExecutor.ServerRequestPendingMessage, BatchExecutor.PfxNotWrittenMessage,
            .. Enum.GetValues<ServerCertificateFailure>().Select(BatchExecutor.ServerCertificateFailureMessage),
        ];

        foreach (var message in messages)
        {
            var translated = errors.TranslateFailure(DirectoryErrorKind.Unknown, message);
            Assert.DoesNotContain("[", translated, StringComparison.Ordinal);
            if (culture == "pl-PL")
            {
                Assert.NotEqual(message, translated);
            }
        }

        foreach (var code in RequestIssueCodes.All)
        {
            var text = errors.TranslateIssue(new ValidationIssue(IssueSeverity.Error, code, "?") { Arguments = ["Locked"] });
            Assert.DoesNotContain("[", text, StringComparison.Ordinal);
            Assert.NotEqual("?", text);
        }

        // Why the chosen file cannot be written stands inside the sentence.
        var locked = new ChangeResult(
            new PlannedChange { Action = ChangeAction.SubmitCertificateRequest },
            false,
            DirectoryErrorKind.Unknown,
            BatchExecutor.ServerCertificateFailureMessage(ServerCertificateFailure.FileNotWritable))
        {
            CertificateAuthority = new CaStepOutcome
            {
                ServerCertificate = new ServerCertificateOutcome(ServerCertificateStatus.Failed)
                {
                    Failure = ServerCertificateFailure.FileNotWritable,
                    File = new KeyFileWriteOutcome(false) { Error = KeyFileErrorKind.Locked },
                },
            },
        };
        var why = errors.TranslateKeyFile(KeyFileErrorKind.Locked);
        Assert.EndsWith(": " + why + ".", errors.TranslateCaFailure(locked), StringComparison.Ordinal);

        // The arguments that are names of enums are said in words.
        Assert.DoesNotContain("Locked", errors.TranslateIssue(new ValidationIssue(IssueSeverity.Error, RequestIssueCodes.PfxFolderNotWritable, "?") { Arguments = ["Locked"] }), StringComparison.Ordinal);
        Assert.DoesNotContain("TooLong", errors.TranslateIssue(new ValidationIssue(IssueSeverity.Error, RequestIssueCodes.PfxPathInvalid, "?") { Arguments = ["TooLong"] }), StringComparison.Ordinal);
    }

    /// <summary>The fake store, whose reads wait until <see cref="Open"/>.</summary>
    private sealed class GatedReads(IKeyFileStore inner) : IKeyFileStore
    {
        private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Open() => _gate.SetResult();

        public async Task<byte[]> ReadAsync(string path, int maxBytes, CancellationToken cancellationToken)
        {
            await _gate.Task;
            return await inner.ReadAsync(path, maxBytes, cancellationToken);
        }

        public Task<bool> FolderExistsAsync(string folder, CancellationToken cancellationToken) => inner.FolderExistsAsync(folder, cancellationToken);

        public Task<IReadOnlyList<KeyFileEntry>> ListAsync(string folder, CancellationToken cancellationToken) => inner.ListAsync(folder, cancellationToken);

        public IAsyncEnumerable<KeyFileEntry> EnumerateFilesAsync(string root, bool recursive, CancellationToken cancellationToken) =>
            inner.EnumerateFilesAsync(root, recursive, cancellationToken);

        public Task CreateFolderAsync(string folder, CancellationToken cancellationToken) => inner.CreateFolderAsync(folder, cancellationToken);

        public Task WriteNewAsync(string path, byte[] content, CancellationToken cancellationToken) => inner.WriteNewAsync(path, content, cancellationToken);

        public Task MoveAsync(string source, string destination, CancellationToken cancellationToken) => inner.MoveAsync(source, destination, cancellationToken);

        public Task DeleteAsync(string path, CancellationToken cancellationToken) => inner.DeleteAsync(path, cancellationToken);
    }

    private sealed class PreviewSeen
    {
        public bool ExecuteByEnter { get; set; }

        public List<string> Rows { get; set; } = [];

        public string Script { get; set; } = string.Empty;
    }

    private sealed class TempFolder : IDisposable
    {
        public TempFolder()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "admng-p2b-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (IOException)
            {
                // Best effort.
            }
        }
    }
}
