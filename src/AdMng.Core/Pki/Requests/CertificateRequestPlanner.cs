using System.Globalization;
using AdMng.Core.Batch;
using AdMng.Core.Directory;
using AdMng.Core.Model;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Issuance;
using AdMng.Core.Pki.KeyFiles;

namespace AdMng.Core.Pki.Requests;

/// <summary>
/// What the operator asks to have issued (docs/dev/p2b-certificate-issuance.md 1): a request from a file
/// (<see cref="Request"/>), or a server certificate (<see cref="Subject"/>, <see cref="Names"/>, the <c>.pfx</c>).
/// <see cref="ToString"/> prints the kind only.
/// </summary>
/// <param name="Kind">File or server kind.</param>
/// <param name="Ca">The CA.</param>
/// <param name="Template">The template (from the snapshot).</param>
public sealed record CertificateRequestPlanRequest(CertificateRequestKind Kind, CaTarget Ca, CertificateTemplate Template)
{
    /// <summary>File kind: the request read from the file.</summary>
    public CertificateRequestInfo? Request { get; init; }

    /// <summary>Server kind: the subject.</summary>
    public ServerSubject Subject { get; init; } = ServerSubject.Empty;

    /// <summary>Server kind: the normalized names (<see cref="ServerNames.Check"/>).</summary>
    public IReadOnlyList<ServerName> Names { get; init; } = [];

    /// <summary>Server kind: the <c>.pfx</c> file the operator chose.</summary>
    public string? PfxPath { get; init; }

    /// <summary>Server kind: the typed password (typed twice in the window). Never log it.</summary>
    public string? PfxPassword { get; init; }

    /// <summary>Server kind: the <c>.pfx</c> encryption.</summary>
    public KeyFilePfxEncryption PfxEncryption { get; init; } = KeyFilePfxEncryption.Aes256Sha256;

    /// <summary>The plan's title, localized by the caller.</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>The kind only.</summary>
    public override string ToString() => $"{nameof(CertificateRequestPlanRequest)}({Kind})";
}

/// <summary>What the planner needs besides the request. <see cref="ToString"/> prints the roles and state only.</summary>
/// <param name="Roles">The operator's roles on the CA.</param>
/// <param name="Snapshot">The window's PKI snapshot.</param>
/// <param name="ProtectedNames">The DC and domain names a certificate must not carry.</param>
/// <param name="Now">The window's local time (plan time and the <c>.bak_&lt;time&gt;</c> name).</param>
public sealed record CertificateRequestPlanContext(CaRoles Roles, PkiSnapshot Snapshot, ProtectedNames ProtectedNames, DateTimeOffset Now)
{
    /// <summary>Whether the CA can be reached from this window.</summary>
    public CaClientAvailability Availability { get; init; } = new(CaClientState.Available);

    /// <summary>The ESC findings of the templates, null when not checked.</summary>
    public PkiEscResult? Findings { get; init; }

    /// <summary>The roles and state only.</summary>
    public override string ToString() => $"{nameof(CertificateRequestPlanContext)}({Roles}, {Availability.State})";
}

/// <summary>A plan of one request and what the operator types before it runs. <see cref="ToString"/> prints counts.</summary>
/// <param name="Plan">The plan: one object (the CA's enrollment service) with one step.</param>
/// <param name="TypedConfirmation">A wildcard name the operator types, else null.</param>
public sealed record CertificateRequestPlan(ChangePlan Plan, string? TypedConfirmation)
{
    /// <summary>Counts only.</summary>
    public override string ToString() =>
        $"{nameof(CertificateRequestPlan)}({Plan.Objects.Count} objects, confirmation {TypedConfirmation is not null})";
}

/// <summary>
/// Plans a certificate request (docs/dev/p2b-certificate-issuance.md 6, rule 5): one object – the CA's enrollment service –
/// with one <see cref="ChangeAction.SubmitCertificateRequest"/> step, checked before any CA call (the CA can be reached, the
/// <i>Enroll</i> role, the refusals, the template fit, names, password and file), the <c>certreq</c> equivalent and, for a
/// wildcard, a name to type. The only write is the temporary file of the folder check, deleted again; nothing is sent to
/// the CA.
/// </summary>
public static class CertificateRequestPlanner
{
    private const string Certreq = "certreq";

    /// <summary>Plans <paramref name="request"/>; problems are issues of the plan's step.</summary>
    /// <param name="session">The window's session (server and configuration naming context).</param>
    /// <param name="request">What to issue.</param>
    /// <param name="context">The roles, snapshot, names and clock.</param>
    /// <param name="files">The file system of the <c>.pfx</c> (server kind).</param>
    /// <param name="cancellationToken">Cancels the file checks.</param>
    /// <exception cref="ArgumentException">A file request without its request, or a server request without a file store.</exception>
    public static async Task<CertificateRequestPlan> PlanAsync(
        IDirectorySession session,
        CertificateRequestPlanRequest request,
        CertificateRequestPlanContext context,
        IKeyFileStore? files,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var server = request.Kind == CertificateRequestKind.ServerKey;
        if (!server && request.Request is null)
        {
            throw new ArgumentException("The request holds no certification request.", nameof(request));
        }

        if (server && files is null)
        {
            throw new ArgumentException("A server certificate needs a file store.", nameof(files));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var issues = new List<ValidationIssue>();
        CheckCa(context, issues);

        var template = request.Template;
        if (!RequestTemplateFit.PublishedBy(context.Snapshot, request.Ca).Contains(template.Cn))
        {
            issues.Add(Error(RequestIssueCodes.TemplateNotPublished, "The certification authority does not publish the template."));
        }

        var commonName = server ? request.Subject.EffectiveCommonName(request.Names) : null;
        // Every name the certificate gets, the server's common name included.
        List<string> hostNames = server
            ? [.. request.Names.Select(n => n.Value).Prepend(commonName).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)]
            : [.. request.Request!.HostNames];
        var facts = server
            ? RequestFacts.Server(request.Names) with { HasWildcard = hostNames.Any(n => n.Contains('*', StringComparison.Ordinal)) }
            : RequestFacts.Of(request.Request!);
        var fit = RequestTemplateFit.Evaluate(template, facts, RequestTemplateFit.HasFindings(context.Findings, template));
        foreach (var blocker in fit.Blockers)
        {
            issues.Add(blocker == RequestTemplateBlocker.KeyTooSmall
                ? Error(RequestIssueCodes.Of(blocker), "The key is smaller than the template's minimum.",
                    Math.Max(template.MinimalKeySize ?? 0, EoboRequestBuilder.MinimumKeySize).ToString(CultureInfo.InvariantCulture))
                : Error(RequestIssueCodes.Of(blocker), "The template does not take this request."));
        }

        if (server)
        {
            CheckServerNames(request, context, commonName, issues);
        }
        else
        {
            foreach (var refusal in RequestRefusals.Of(request.Request!, context.ProtectedNames))
            {
                issues.Add(Error(RequestIssueCodes.Of(refusal), "The request is refused."));
            }
        }

        AddWarnings(fit.Warnings, issues);
        if (hostNames.Any(context.ProtectedNames.WildcardCovers))
        {
            issues.Add(Warning(RequestIssueCodes.WildcardCoversDomainController, "The wildcard also stands for a domain controller's name."));
        }

        if (!IsChainComplete(context.Snapshot, request.Ca))
        {
            issues.Add(Warning(RequestIssueCodes.ChainIncomplete, "Active Directory does not hold the whole chain of the certification authority."));
        }

        if (server)
        {
            await CheckPfxAsync(request, context, files!, issues, cancellationToken).ConfigureAwait(false);
        }

        issues.Add(Warning(IssueCodes.NotReversible, "An issued certificate cannot be withdrawn; it can only be revoked."));

        var step = new CertificateRequestStep
        {
            Kind = request.Kind,
            Ca = request.Ca,
            TemplateCn = template.Cn,
            Pkcs10 = server ? null : request.Request!.Der,
            Subject = server ? request.Subject : ServerSubject.Empty,
            Names = server ? [.. request.Names] : [],
            KeySize = EoboRequestBuilder.KeySize(template),
            PfxPath = server ? request.PfxPath : null,
            PfxEncryption = request.PfxEncryption,
            FriendlyName = commonName,
            IssuerCandidates = server ? [.. context.Snapshot.TrustMaterial.Roots, .. context.Snapshot.TrustMaterial.Intermediates] : [],
            RunTime = context.Now,
        };
        var password = server && request.PfxPassword is { } typed && KeyFilePassword.Check(typed) == KeyFilePasswordProblem.None
            ? typed
            : null;
        var change = new PlannedChange
        {
            Action = ChangeAction.SubmitCertificateRequest,
            Password = password,
            CertificateAuthority = new CertificateAuthorityChange { Ca = request.Ca, TemplateCn = template.Cn, Request = step },
            Issues = issues,
        };
        var displayName = server
            ? commonName
            : request.Request!.CommonNames.FirstOrDefault() ?? request.Request.Names.FirstOrDefault()?.Value;
        var plan = new ChangePlan
        {
            Objects =
            [
                new ObjectPlan
                {
                    DistinguishedName = CertificateAuthorityPlanner.EnrollmentServiceDn(session, request.Ca, context.Snapshot),
                    DisplayName = string.IsNullOrWhiteSpace(displayName) ? request.Ca.CaName : displayName,
                    Kind = ObjectKind.Unknown,
                    ObjectClasses = [PkiClasses.EnrollmentService],
                    Changes = [change],
                    PowerShell = Equivalent(step),
                },
            ],
            Title = request.Title,
            CreatedAt = context.Now,
            Server = session.Info.Server,
            OneAtATime = true,
        };
        return new CertificateRequestPlan(plan, hostNames.FirstOrDefault(n => n.Contains('*', StringComparison.Ordinal)));
    }

    /// <summary>
    /// The semantic PowerShell of a step: <c>certreq -submit</c>; for a server certificate first the INF of
    /// <c>certreq -new</c>. No password and no path of the operator.
    /// </summary>
    internal static PowerShellEquivalent Equivalent(CertificateRequestStep step)
    {
        var server = step.Kind == CertificateRequestKind.ServerKey;
        var requestFile = server ? "server.req" : "request.req";
        var submit = Native(
            PowerShellParameter.Switch("submit"),
            PowerShellParameter.Literal("config", step.Ca.ConfigString),
            PowerShellParameter.Literal("attrib", EoboRequestBuilder.CertificateTemplateAttribute + ":" + step.TemplateCn),
            PowerShellParameter.Positional("request", requestFile),
            PowerShellParameter.Positional("certificate", server ? "server.cer" : "certificate.cer"));
        if (!server)
        {
            return PowerShellEquivalent.Of(submit);
        }

        var inf = new PowerShellCommand("Set-Content",
        [
            PowerShellParameter.Literal("LiteralPath", "server.inf"),
            PowerShellParameter.Literal("Encoding", "Unicode"),
            PowerShellParameter.Literals("Value", InfLines(step)),
        ])
        {
            Module = string.Empty,
            Comment = "certreq keeps the private key in the Windows certificate store and writes no .pfx; the plan makes the key in memory and writes only the .pfx file.",
        };
        var create = Native(
            PowerShellParameter.Switch("new"),
            PowerShellParameter.Positional("inf", "server.inf"),
            PowerShellParameter.Positional("request", requestFile));
        return PowerShellEquivalent.Of(inf, create, submit);
    }

    private static PowerShellCommand Native(params PowerShellParameter[] parameters) => new(Certreq, parameters) { Module = string.Empty };

    private static List<string> InfLines(CertificateRequestStep step)
    {
        var lines = new List<string>
        {
            "[Version]",
            "Signature=\"$Windows NT$\"",
            "[NewRequest]",
            "Subject=" + InfQuote(SubjectText(step)),
            "KeyLength=" + step.KeySize.ToString(CultureInfo.InvariantCulture),
            "KeySpec=1",
            "KeyUsage=0xa0",
            "MachineKeySet=TRUE",
            "Exportable=TRUE",
            "HashAlgorithm=sha256",
            "RequestType=PKCS10",
            "[Extensions]",
            "2.5.29.17=\"{text}\"",
        };
        lines.AddRange(step.Names.Select(n =>
            "_continue_=" + InfQuote((n.Kind == ServerNameKind.IpAddress ? "ipaddress=" : "dns=") + n.Value + "&")));
        return lines;
    }

    private static string InfQuote(string value) => "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    private static string SubjectText(CertificateRequestStep step)
    {
        var parts = new List<string>();
        void Add(string name, string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return;
            }

            var text = value.Trim();
            if (text.IndexOfAny([',', '+', '=', '"', '<', '>', '#', ';']) >= 0)
            {
                text = InfQuote(text);
            }

            parts.Add(name + "=" + text);
        }

        Add("CN", step.Subject.EffectiveCommonName(step.Names));
        Add("O", step.Subject.Organization);
        Add("OU", step.Subject.OrganizationalUnit);
        Add("L", step.Subject.Locality);
        Add("S", step.Subject.State);
        Add("C", step.Subject.Country?.ToUpperInvariant());
        return string.Join(", ", parts);
    }

    private static void CheckCa(CertificateRequestPlanContext context, List<ValidationIssue> issues)
    {
        if (context.Availability.State != CaClientState.Available)
        {
            issues.Add(Error(CaIssueCodes.Unavailable, "The certification authority cannot be reached from this window; nothing is sent.",
                context.Availability.State.ToString()));
        }

        if (!CaPermissions.Allows(context.Roles, ChangeAction.SubmitCertificateRequest))
        {
            issues.Add(Error(CaIssueCodes.RoleMissing, "The operator lacks the role this action needs on the certification authority.",
                CaPermissions.Required(ChangeAction.SubmitCertificateRequest).ToString()));
        }
    }

    private static void CheckServerNames(
        CertificateRequestPlanRequest request, CertificateRequestPlanContext context, string? commonName, List<ValidationIssue> issues)
    {
        var problems = ServerNames.CheckAll(request.Names);
        if (problems.Any(p => p.Problem == ServerNameProblem.NoName))
        {
            issues.Add(Error(RequestIssueCodes.NoServerName, "No DNS name or IP address."));
        }

        var refused = problems.Count(p => p.Problem != ServerNameProblem.NoName);
        if (refused > 0)
        {
            issues.Add(Error(RequestIssueCodes.NamesInvalid, "A name is refused.", refused.ToString(CultureInfo.InvariantCulture)));
        }

        foreach (var field in request.Subject.Check(request.Names).Select(p => p.Field).Distinct())
        {
            var shortName = field switch
            {
                ServerSubjectField.CommonName => "CN",
                ServerSubjectField.Organization => "O",
                ServerSubjectField.OrganizationalUnit => "OU",
                ServerSubjectField.Locality => "L",
                ServerSubjectField.State => "S",
                _ => "C",
            };
            issues.Add(Error(RequestIssueCodes.SubjectInvalid, "A subject field is refused.", shortName));
        }

        if (context.ProtectedNames.Matches(commonName)
            || request.Names.Any(n => n.Kind == ServerNameKind.Dns && context.ProtectedNames.Matches(n.Value)))
        {
            issues.Add(Error(RequestIssueCodes.DomainName, "A name is a domain controller's or the domain's."));
        }
    }

    private static void AddWarnings(RequestTemplateWarnings warnings, List<ValidationIssue> issues)
    {
        void Add(RequestTemplateWarnings flag, string code, string message)
        {
            if (warnings.HasFlag(flag))
            {
                issues.Add(Warning(code, message));
            }
        }

        Add(RequestTemplateWarnings.ManagerApproval, RequestIssueCodes.WillWaitForApproval, "The request will wait for a certificate manager.");
        Add(RequestTemplateWarnings.Wildcard, RequestIssueCodes.WildcardName, "A wildcard name.");
        Add(RequestTemplateWarnings.NoAlternativeName, RequestIssueCodes.NoAlternativeName, "No subject alternative name.");
        Add(RequestTemplateWarnings.EmailOrUriNames, RequestIssueCodes.EmailOrUriNames, "E-mail or URI names.");
        Add(RequestTemplateWarnings.EscFindings, RequestIssueCodes.TemplateFinding, "The template has security findings.");
    }

    private static async Task CheckPfxAsync(
        CertificateRequestPlanRequest request,
        CertificateRequestPlanContext context,
        IKeyFileStore files,
        List<ValidationIssue> issues,
        CancellationToken cancellationToken)
    {
        var problem = request.PfxPassword is { } typed ? KeyFilePassword.Check(typed) : KeyFilePasswordProblem.TooShort;
        if (problem != KeyFilePasswordProblem.None)
        {
            issues.Add(Error(KeyFileIssueCodes.TypedPasswordRefused, "The typed password cannot be used.", problem.ToString()));
        }

        if (request.PfxEncryption == KeyFilePfxEncryption.TripleDesSha1)
        {
            issues.Add(Warning(KeyFileIssueCodes.TripleDes, "The .pfx is written with 3DES and SHA-1 for old software."));
        }

        if (string.IsNullOrWhiteSpace(request.PfxPath))
        {
            issues.Add(Error(RequestIssueCodes.NoPfxFile, "No .pfx file is chosen."));
            return;
        }

        if (!CertificateTargetFile.IsFullFilePath(request.PfxPath))
        {
            issues.Add(Error(RequestIssueCodes.PfxPathNotFull, "The .pfx needs a full path with a file name."));
            return;
        }

        var path = CertificateTargetFile.CheckPath(request.PfxPath, context.Now);
        if (path != KeyFilePathProblem.None)
        {
            issues.Add(Error(RequestIssueCodes.PfxPathInvalid, "The file name cannot be used.", path.ToString()));
            return;
        }

        if (await CertificateTargetFile.ProbeAsync(files, request.PfxPath, cancellationToken).ConfigureAwait(false) is { } failure)
        {
            issues.Add(Error(RequestIssueCodes.PfxFolderNotWritable, "The folder takes no file.", failure.ToString()));
            return;
        }

        try
        {
            var folder = Path.GetDirectoryName(request.PfxPath)!;
            var name = Path.GetFileName(request.PfxPath);
            var entries = await files.ListAsync(folder, cancellationToken).ConfigureAwait(false);
            if (entries.Any(e => !e.IsFolder && string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                issues.Add(Warning(RequestIssueCodes.PfxRenamed, "The existing file is renamed to .bak before the new one is written."));
            }
        }
        catch (KeyFileException)
        {
            // A folder that takes files but cannot be listed: the write renames an existing file anyway.
        }
    }

    /// <summary>The newest certificate of the CA reaches a self-signed one among the CA certificates AD publishes.</summary>
    private static bool IsChainComplete(PkiSnapshot snapshot, CaTarget ca)
    {
        if (snapshot.EnterpriseCas.FirstOrDefault(s => CaTarget.Of(s) == ca)?.Certificates.FirstOrDefault() is not { } certificate)
        {
            return false;
        }

        return IssuerChain.Build(certificate.Der, [.. snapshot.TrustMaterial.Roots, .. snapshot.TrustMaterial.Intermediates]).IsComplete;
    }

    private static ValidationIssue Error(string code, string message, params string[] arguments) =>
        new(IssueSeverity.Error, code, message) { Arguments = arguments };

    private static ValidationIssue Warning(string code, string message, params string[] arguments) =>
        new(IssueSeverity.Warning, code, message) { Arguments = arguments };
}
