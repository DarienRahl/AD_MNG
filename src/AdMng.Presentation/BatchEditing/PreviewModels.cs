using System.ComponentModel;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.DnsZones;
using AdMng.Core.Formatting;
using AdMng.Core.Ldap;
using AdMng.Core.Pki.Ca;
using AdMng.Core.Pki.Requests;
using AdMng.Core.Schema;
using AdMng.Presentation.Computers;
using AdMng.Presentation.Dialogs;
using AdMng.Presentation.Errors;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.BatchEditing;

/// <summary>Filter of the preview grid.</summary>
public enum PreviewFilter
{
    All,

    /// <summary>Rows that will change something.</summary>
    Changes,

    Warnings,
    Errors,

    /// <summary>Objects that need no change.</summary>
    NoChange,
}

/// <summary>Severity shown in a preview row (icon).</summary>
public enum RowSeverity
{
    None,
    Info,
    Warning,
    Error,
}

/// <summary>Filter of the results grid.</summary>
public enum ResultFilter
{
    All,
    Succeeded,

    /// <summary>Failed, partially succeeded or cancelled objects.</summary>
    Failed,

    Skipped,
}

/// <summary>
/// One block of the preview: an object with the include check box shared by all its rows. A container that is a target and
/// gets the entry that protects objects below it (<see cref="ObjectPlan.ParentProtection"/>) has two blocks, one after the
/// other: its own changes, and the entry, which follows the check boxes of the objects it serves.
/// </summary>
public sealed partial class PreviewObjectViewModel : ObservableObject
{
    private readonly bool _isServed;

    internal PreviewObjectViewModel(ObjectPlan plan, ObjectPlan? source = null, bool isEntry = false, bool isServed = false)
    {
        Plan = plan;
        Source = source ?? plan;
        IsEntry = isEntry;
        _isServed = isServed;
        IsIncluded = CanToggle;
    }

    public ObjectPlan Plan { get; }

    public string Name => Plan.DisplayName;

    public string Dn => Plan.DistinguishedName;

    /// <summary>CSV row (1-based, header excluded) for CSV imports.</summary>
    public int? SourceRow => Plan.SourceRow;

    public bool HasErrors => Plan.HasErrors;

    public bool HasWarnings => Plan.HasWarnings;

    public bool IsNoOp => !Plan.HasErrors && Plan.IsNoOp;

    /// <summary>
    /// Only objects that would change something can be excluded (others are skipped anyway) - and an object without a change
    /// of its own that a container gets an entry for: excluding it takes the entry's reason away. The entry itself is not
    /// excluded by itself.
    /// </summary>
    public bool CanToggle => !IsEntry && !Plan.HasErrors && (!Plan.IsNoOp || _isServed);

    /// <summary>Execute this object (excluded objects are removed from the plan before execution).</summary>
    [ObservableProperty]
    public partial bool IsIncluded { get; set; }

    public IReadOnlyList<PreviewRowViewModel> Rows { get; internal set; } = [];

    /// <summary>The object of the plan this block belongs to (the same for the two blocks of a container).</summary>
    internal ObjectPlan Source { get; }

    /// <summary>The entry of a container that protects objects below it.</summary>
    internal bool IsEntry { get; }

    /// <summary>The blocks of the objects an entry serves that are in this preview.</summary>
    internal IReadOnlyList<PreviewObjectViewModel> Served { get; set; } = [];

    /// <summary>Writes something when it is included.</summary>
    internal bool HasChanges => !Plan.HasErrors && !Plan.IsNoOp;

    /// <summary>
    /// Sets an entry's box by the objects it serves: it is added for any of them, and taken out (an undo) only with all of
    /// them. Without any of them in the preview it stays.
    /// </summary>
    internal void Follow()
    {
        if (IsEntry)
        {
            IsIncluded = Followed;
        }
    }

    private bool Followed =>
        Served.Count == 0 || (Source.ParentProtection!.RemovesEntry ? Served.All(o => o.IsIncluded) : Served.Any(o => o.IsIncluded));

    // An entry is included by the objects it serves only, whatever sets it.
    partial void OnIsIncludedChanged(bool value)
    {
        if (IsEntry && value != Followed)
        {
            IsIncluded = Followed;
        }
    }

    /// <summary>The blocks object by object: the object's own block, and its entry's block when it has one.</summary>
    internal static IEnumerable<(PreviewObjectViewModel? Own, PreviewObjectViewModel? Entry)> ByObject(IReadOnlyList<PreviewObjectViewModel> blocks)
    {
        for (var i = 0; i < blocks.Count; i++)
        {
            var first = blocks[i];
            var second = i + 1 < blocks.Count && ReferenceEquals(blocks[i + 1].Source, first.Source) ? blocks[++i] : null;
            yield return first.IsEntry ? (null, first) : (first, second);
        }
    }

    /// <summary>
    /// What the check boxes of an object's blocks leave of its plan; null when nothing. The entry that stays names the objects
    /// it serves that are included, so a retry asks for no other.
    /// </summary>
    internal static ObjectPlan? Included(PreviewObjectViewModel? own, PreviewObjectViewModel? entry)
    {
        var takeOwn = own is not null && (!own.CanToggle || own.IsIncluded);
        if (entry is null)
        {
            return takeOwn ? own!.Source : null;
        }

        if (!entry.IsIncluded)
        {
            return takeOwn ? own!.Plan : null;
        }

        var plan = own is null || takeOwn ? entry.Source : entry.Plan;
        var excluded = entry.Served.Where(o => !o.IsIncluded).Select(o => o.Dn).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return excluded.Count == 0 || plan.ParentProtection is not { } protection
            ? plan
            : plan with { ParentProtection = protection with { Children = [.. protection.Children.Where(c => !excluded.Contains(c))] } };
    }
}

/// <summary>One flattened preview row: object, action, attribute, before → after, finding.</summary>
public sealed class PreviewRowViewModel : INotifyPropertyChanged
{
    internal PreviewRowViewModel(PreviewObjectViewModel owner, string action, string attribute, string before, string after, RowSeverity severity, string issueText, bool isFirst)
    {
        Object = owner;
        Action = action;
        Attribute = attribute;
        Before = before;
        After = after;
        Severity = severity;
        IssueText = issueText;
        IsFirstOfObject = isFirst;
        owner.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PreviewObjectViewModel.IsIncluded))
            {
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsIncluded)));
            }
        };
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public PreviewObjectViewModel Object { get; }

    public string Name => Object.Name;

    public string Dn => Object.Dn;

    public int? SourceRow => Object.SourceRow;

    /// <summary>Localized action ("Modify", "Add to group", "Move"...) or "No change".</summary>
    public string Action { get; }

    /// <summary>Friendly attribute name (or the group / target for membership, rename and move).</summary>
    public string Attribute { get; }

    public string Before { get; }

    public string After { get; }

    public RowSeverity Severity { get; }

    /// <summary>Localized findings of the row.</summary>
    public string IssueText { get; }

    /// <summary>First row of its object (the view shows the name and the include check box only there).</summary>
    public bool IsFirstOfObject { get; }

    public bool CanToggle => Object.CanToggle;

    public bool IsIncluded
    {
        get => Object.IsIncluded;
        set => Object.IsIncluded = value;
    }

    /// <summary>True when the row changes something.</summary>
    public bool IsChange { get; init; }

    /// <summary>The SYSVOL step of a file row (its old and new content, for "Pokaż różnice"), else null.</summary>
    public SysvolChange? Sysvol { get; internal set; }
}

/// <summary>One object of the execution result.</summary>
public sealed class ResultRowViewModel
{
    internal ResultRowViewModel(ObjectResult result, string statusText, string message)
    {
        Result = result;
        StatusText = statusText;
        Message = message;
    }

    public ObjectResult Result { get; }

    public string Name => Result.Plan.DisplayName;

    /// <summary>DN after the batch (after a rename/move: the new DN).</summary>
    public string Dn => Result.FinalDn;

    public int? SourceRow => Result.Plan.SourceRow;

    public ObjectResultStatus Status => Result.Status;

    public string StatusText { get; }

    /// <summary>Localized error or the reason why the object was skipped.</summary>
    public string Message { get; }

    public bool IsFailure => Status is ObjectResultStatus.Failed or ObjectResultStatus.PartiallySucceeded or ObjectResultStatus.Cancelled;

    /// <summary>
    /// A new password was set (the export can include it after a confirmation). The typed key-file password of an issuance or of
    /// a requested server certificate does not count (<see cref="ChangePlan.ContainsPasswords"/>: never exported).
    /// </summary>
    public bool HasPassword => Result.Changes.Any(c => c.Succeeded && c.Change.Password is not null
        && c.Change.Action is not (ChangeAction.IssueCertificate or ChangeAction.SubmitCertificateRequest));
}

/// <summary>
/// Turns plans and results into localized grid rows. Passwords and the values of secret attributes
/// (<see cref="SecretAttributes"/>, including the schema's confidential attributes) are shown as a mask; logonHours
/// (hex in the plan) as the schedule's summary in the operator's local time (<paramref name="time"/>, UTC without it),
/// an absent logonHours of an existing object as "All hours" (what it means).
/// </summary>
internal sealed class PreviewBuilder(ILocalizer localizer, ErrorTranslator errors, IAttributeFormatter formatter, ISchemaCatalog schema, TimeProvider? time = null)
{
    /// <summary>
    /// The names of object types in the entries of permission steps, when the caller has them (the delegation review);
    /// null: <see cref="AceText"/> names the ones it knows.
    /// </summary>
    public Func<Guid, AceObjectTypeUse, string?>? ObjectTypeName { get; init; }

    public List<PreviewObjectViewModel> Build(ChangePlan plan)
    {
        // The objects whose protection an entry of a container serves: the entry follows their check boxes.
        var served = plan.Objects.SelectMany(o => o.ParentProtection?.Children ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var blocks = new List<PreviewObjectViewModel>(plan.Objects.Count);
        var own = new Dictionary<string, PreviewObjectViewModel>(StringComparer.OrdinalIgnoreCase);
        foreach (var objectPlan in plan.Objects)
        {
            var isServed = served.Contains(objectPlan.DistinguishedName);
            if (objectPlan.ParentProtection is null)
            {
                Add(new PreviewObjectViewModel(objectPlan, isServed: isServed));
            }
            else if (objectPlan.WithoutParentEntry() is { } rest && (!rest.IsNoOp || isServed))
            {
                Add(new PreviewObjectViewModel(rest, objectPlan, isServed: isServed));
                Add(new PreviewObjectViewModel(objectPlan.ParentEntryOnly(), objectPlan, isEntry: true));
            }
            else
            {
                Add(new PreviewObjectViewModel(objectPlan, isEntry: true));
            }
        }

        foreach (var entry in blocks.Where(o => o.IsEntry))
        {
            entry.Served = [.. entry.Source.ParentProtection!.Children.Where(own.ContainsKey).Select(c => own[c])];
            entry.Follow();
        }

        return blocks;

        void Add(PreviewObjectViewModel block)
        {
            block.Rows = Rows(block);
            blocks.Add(block);
            if (!block.IsEntry)
            {
                own.TryAdd(block.Dn, block);
            }
        }
    }

    public ResultRowViewModel BuildResult(ObjectResult result)
    {
        var status = localizer[DisplayNames.ObjectResultStatusKey(result.Status)];
        string message;
        var failed = result.Changes.FirstOrDefault(c => !c.Succeeded);
        if (failed is not null)
        {
            // A CA step (P2a + P4a, docs/dev/p-certificate-services.md 3.5) says what the CA or the issuance did, never its raw text.
            message = failed.CertificateAuthority is not null || failed.Change.CertificateAuthority is not null
                ? errors.TranslateCaFailure(failed)
                : errors.TranslateFailure(failed.ErrorKind, failed.ErrorMessage);
        }
        else if (result.Status == ObjectResultStatus.Skipped)
        {
            var reasons = result.Plan.Issues.Concat(result.Plan.Changes.SelectMany(c => c.Issues))
                .Where(i => i.Severity != IssueSeverity.Info || result.Plan.IsNoOp)
                .Select(i => errors.TranslateIssue(i, schema))
                .Distinct(StringComparer.Ordinal);
            message = string.Join(" ", reasons);
        }
        else
        {
            message = string.Empty;
        }

        return new ResultRowViewModel(result, status, message);
    }

    private List<PreviewRowViewModel> Rows(PreviewObjectViewModel owner)
    {
        var plan = owner.Plan;
        var rows = new List<PreviewRowViewModel>();
        var objectIssues = plan.Issues.ToList();

        void Add(string action, string attribute, string before, string after, IEnumerable<ValidationIssue> issues, bool isChange)
        {
            // Object level findings are shown on the object's first row.
            IReadOnlyList<ValidationIssue> all = [.. objectIssues, .. issues];
            objectIssues.Clear();
            var severity = all.Count == 0 ? RowSeverity.None : all.Max(i => i.Severity) switch
            {
                IssueSeverity.Error => RowSeverity.Error,
                IssueSeverity.Warning => RowSeverity.Warning,
                _ => RowSeverity.Info,
            };
            var text = string.Join(" ", all.Select(i => errors.TranslateIssue(i, schema)).Distinct(StringComparer.Ordinal));
            rows.Add(new PreviewRowViewModel(owner, action, attribute, before, after, severity, text, rows.Count == 0) { IsChange = isChange });
        }

        if (plan.Changes.Count == 0)
        {
            Add(plan.HasErrors ? localizer[L.Batch.NotExecuted] : localizer[L.Batch.NoChange], string.Empty, string.Empty, string.Empty, [], isChange: false);
            return rows;
        }

        foreach (var change in plan.Changes)
        {
            var action = localizer[DisplayNames.ChangeActionKey(change.Action)];
            switch (change.Action)
            {
                case ChangeAction.Modify or ChangeAction.Create:
                    if (change.Attributes.Count == 0)
                    {
                        Add(action, string.Empty, string.Empty, string.Empty, change.Issues, isChange: false);
                        break;
                    }

                    foreach (var attribute in change.Attributes)
                    {
                        var issues = change.Issues.Where(i => i.Attribute is null || string.Equals(i.Attribute, attribute.Attribute, StringComparison.OrdinalIgnoreCase));
                        var existing = change.Action == ChangeAction.Modify;
                        Add(action, localizer.AttributeName(attribute.Attribute, schema),
                            Format(attribute.Attribute, attribute.OldValues, existing), Format(attribute.Attribute, attribute.ResultValues, existing), issues, isChange: true);
                    }

                    // Findings about attributes that produced no change (e.g. an unknown attribute).
                    var orphaned = change.Issues.Where(i => i.Attribute is not null
                        && !change.Attributes.Any(a => string.Equals(a.Attribute, i.Attribute, StringComparison.OrdinalIgnoreCase))).ToList();
                    if (orphaned.Count > 0)
                    {
                        Add(action, string.Empty, string.Empty, string.Empty, orphaned, isChange: false);
                    }

                    break;
                case ChangeAction.AddMember:
                    Add(action, localizer.AttributeName(Attr.MemberOf, schema), string.Empty, NameOf(change.TargetDn), change.Issues, isChange: true);
                    break;
                case ChangeAction.RemoveMember:
                    Add(action, localizer.AttributeName(Attr.MemberOf, schema), NameOf(change.TargetDn), string.Empty, change.Issues, isChange: true);
                    break;
                case ChangeAction.Rename:
                    Add(action, localizer.AttributeName(Attr.Name, schema), NameOf(plan.DistinguishedName), RdnValue(change.TargetDn), change.Issues, isChange: true);
                    break;
                case ChangeAction.Move:
                    Add(action, localizer[L.Batch.Container], ParentPath(plan.DistinguishedName), PathOf(change.TargetDn), change.Issues, isChange: true);
                    break;
                case ChangeAction.Restore:
                    Add(action, localizer[L.Batch.Container], string.Empty, ParentPath(change.TargetDn ?? string.Empty), change.Issues, isChange: true);
                    break;
                case ChangeAction.ModifySecurity when change.Acl is { } acl:
                    // One row per ACE: trustee, the rights, removed (before) / added (after); the step's findings on the first.
                    var stepIssues = change.Issues;
                    foreach (var ace in acl.Removed)
                    {
                        Add(action, AceText.Trustee(ace, localizer), localizer.Format(L.Computers.AclRemoved, AceText.Describe(ace, localizer, schema, ObjectTypeName)), string.Empty, stepIssues, isChange: true);
                        stepIssues = [];
                    }

                    foreach (var ace in acl.Added)
                    {
                        Add(action, AceText.Trustee(ace, localizer), string.Empty, localizer.Format(L.Computers.AclAdded, AceText.Describe(ace, localizer, schema, ObjectTypeName)), stepIssues, isChange: true);
                        stepIssues = [];
                    }

                    break;
                case ChangeAction.ResetPassword:
                    Add(action, localizer[L.Batch.Password], string.Empty, change.Password is null ? string.Empty : SecretAttributes.Mask, change.Issues, isChange: true);
                    break;
                case ChangeAction.WriteGpoFile or ChangeAction.DeleteGpoFile:
                    // SYSVOL file rows: the path and the sizes; the content only through "Pokaż różnice" (K2).
                    Add(action, change.Sysvol?.RelativePath ?? string.Empty, SizeOf(change.Sysvol?.OldContent),
                        change.Action == ChangeAction.DeleteGpoFile ? localizer[L.PlanPreview.Absent] : SizeOf(change.Sysvol?.NewContent), change.Issues, isChange: true);
                    rows[^1].Sysvol = change.Sysvol;
                    break;
                case ChangeAction.WritePolicyDefinitionsFile or ChangeAction.DeletePolicyDefinitionsFile:
                    // Central store rows (K3): PolicyDefinitions/<path> and the sizes; the content through "Pokaż różnice".
                    Add(action, "PolicyDefinitions/" + (change.Sysvol?.RelativePath ?? string.Empty), SizeOf(change.Sysvol?.OldContent),
                        change.Action == ChangeAction.DeletePolicyDefinitionsFile ? localizer[L.PlanPreview.Absent] : SizeOf(change.Sysvol?.NewContent),
                        change.Issues, isChange: true);
                    rows[^1].Sysvol = change.Sysvol;
                    break;
                case ChangeAction.SetGpoVersion when change.GpoVersion is { } version:
                    Add(action, localizer[L.PlanPreview.Version], VersionText(version.Old), VersionText(version.New), change.Issues, isChange: true);
                    break;
                case ChangeAction.CreateGpoFolder or ChangeAction.DeleteGpoFolder:
                    Add(action, localizer[L.PlanPreview.Folder], string.Empty, string.Empty, change.Issues, isChange: true);
                    break;
                case ChangeAction.SyncGpoFolderSecurity or ChangeAction.SetGpoFolderSecurity:
                    Add(action, localizer[L.PlanPreview.FolderSecurity], string.Empty, string.Empty, change.Issues, isChange: true);
                    break;
                case ChangeAction.IssueCertificate or ChangeAction.ApproveCertificateRequest or ChangeAction.DenyCertificateRequest
                    or ChangeAction.RevokeCertificate or ChangeAction.UnrevokeCertificate or ChangeAction.PublishCrl
                    or ChangeAction.SubmitCertificateRequest
                    when change.CertificateAuthority is { } ca:
                    var (subject, before, after) = CertificateAuthorityCells(change, ca);
                    Add(action, subject, before, after, change.Issues, isChange: true);
                    break;
                case ChangeAction.WriteDnsRecords when change.Dns is { } dns:
                    var dnsIssues = change.Issues;
                    foreach (var (dnsAttribute, dnsBefore, dnsAfter) in DnsCells(dns))
                    {
                        Add(action, dnsAttribute, dnsBefore, dnsAfter, dnsIssues, isChange: true);
                        dnsIssues = [];
                    }

                    break;
                default:
                    Add(action, string.Empty, string.Empty, string.Empty, change.Issues, isChange: true);
                    break;
            }
        }

        return rows;
    }

    /// <summary>
    /// The cells of a CA step (P2a + P4a, docs/dev/p-certificate-services.md 3.5): what it acts on – the request or the serial, the
    /// CRL, or the new certificate's template – with the requester and the CA's configuration string; the disposition before and
    /// after (the revocation reason and its effective time; the key files of an issuance and how their password is made – a typed
    /// one is never shown). The object column names the person (or the CA's enrollment service); the step's issues say what cannot
    /// be undone.
    /// </summary>
    private (string Subject, string Before, string After) CertificateAuthorityCells(PlannedChange change, CertificateAuthorityChange ca)
    {
        string Join(params string?[] parts) => string.Join(" · ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
        string Disposition(CaRowDisposition disposition) => localizer[L.CertificatesCa.DispositionKey(disposition)];
        var before = ca.PlannedDisposition is { } planned ? Disposition(planned) : string.Empty;
        switch (change.Action)
        {
            case ChangeAction.IssueCertificate:
                var issuance = ca.Issuance;
                var template = ca.TemplateCn ?? issuance?.Template.Cn;
                var files = issuance is null
                    ? string.Empty
                    : string.Join("; ", new[] { issuance.Layout.PfxFileName, issuance.WriteSig ? issuance.Layout.SigFileName : null }.OfType<string>()
                        .Select(f => issuance.Layout.FolderName + "/" + f));
                var password = localizer[change.Password is null ? L.CertificatesIssue.PreviewGeneratedPassword : L.CertificatesIssue.PreviewTypedPassword];
                return (Join(localizer.Format(L.CertificatesIssue.PreviewTemplateOnCa, template ?? string.Empty, ca.Ca.ConfigString), ca.RequesterName ?? issuance?.Person.RequesterName),
                    string.Empty, Join(localizer[L.CertificatesIssue.PreviewNewCertificate], files, password));
            case ChangeAction.SubmitCertificateRequest when ca.Request is { } request:
                var (names, after) = RequestCells(request);
                return (Join(localizer.Format(L.CertificatesIssue.PreviewTemplateOnCa, request.TemplateCn, ca.Ca.ConfigString), names),
                    string.Empty, after);
            case ChangeAction.ApproveCertificateRequest:
                return (Join(localizer.Format(L.CertificatesCa.PreviewRequest, ca.RequestId ?? 0), ca.RequesterName, ca.TemplateCn, ca.Ca.ConfigString),
                    before, Disposition(CaRowDisposition.Issued));
            case ChangeAction.DenyCertificateRequest:
                return (Join(localizer.Format(L.CertificatesCa.PreviewRequest, ca.RequestId ?? 0), ca.RequesterName, ca.TemplateCn, ca.Ca.ConfigString),
                    before, Disposition(CaRowDisposition.Denied));
            case ChangeAction.RevokeCertificate:
                var reason = localizer[L.CertificatesCa.ReasonKey(ca.Reason ?? CaRevocationReason.Unspecified)];
                var revoked = ca.EffectiveAt is { } effective
                    ? localizer.Format(L.CertificatesCa.PreviewRevokedFrom, reason, LocalTime(effective))
                    : localizer.Format(L.CertificatesCa.PreviewRevoked, reason);
                return (Join(localizer.Format(L.CertificatesCa.PreviewCertificate, ca.SerialNumber ?? string.Empty), ca.RequesterName, ca.TemplateCn, ca.Ca.ConfigString),
                    before, revoked);
            case ChangeAction.UnrevokeCertificate:
                return (Join(localizer.Format(L.CertificatesCa.PreviewCertificate, ca.SerialNumber ?? string.Empty), ca.RequesterName, ca.TemplateCn, ca.Ca.ConfigString),
                    before, Disposition(CaRowDisposition.Issued));
            default:
                var crl = ca.Crl switch
                {
                    CaCrlPublish.Delta => L.CertificatesCa.PreviewCrlDelta,
                    CaCrlPublish.Base | CaCrlPublish.Delta => L.CertificatesCa.PreviewCrlBaseAndDelta,
                    _ => L.CertificatesCa.PreviewCrlBase,
                };
                return (Join(localizer[L.CertificatesCa.PreviewCrl], ca.Ca.ConfigString), string.Empty, localizer[crl]);
        }
    }

    /// <summary>
    /// A requested certificate (P2b, docs/dev/p2b-certificate-issuance.md 6): the names it gets, and the key and file – for a
    /// request from a file, its key; for a server certificate, the key made in memory, the <c>.pfx</c> and that its password was
    /// typed (never shown).
    /// </summary>
    private (string Names, string After) RequestCells(CertificateRequestStep request)
    {
        if (request.Kind == CertificateRequestKind.ServerKey)
        {
            var names = request.Names.Select(n => n.Value).Prepend(request.Subject.EffectiveCommonName(request.Names) ?? string.Empty)
                .Where(n => n.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase);
            return (string.Join(", ", names), string.Join(" · ",
                localizer[L.CertificatesRequest.PreviewNewCertificate],
                localizer.Format(L.CertificatesRequest.PreviewNewKey, request.KeySize.ToString(localizer.Culture)),
                localizer.Format(L.CertificatesRequest.PreviewPfx, Path.GetFileName(request.PfxPath) ?? string.Empty),
                localizer[L.CertificatesRequest.PreviewPassword]));
        }

        var info = CertificateRequestReader.Read(request.Pkcs10 ?? []).Request;
        if (info is null)
        {
            return (string.Empty, localizer[L.CertificatesRequest.PreviewNewCertificate]);
        }

        var key = info.KeyAlgorithm == RequestKeyAlgorithm.Other
            ? localizer[L.CertificatesRequest.KeyUnsupported]
            : localizer.Format(L.Pki.KeyText, info.KeyAlgorithm == RequestKeyAlgorithm.Rsa ? "RSA" : "ECDSA", info.KeySize.ToString(localizer.Culture));
        return (
            string.Join(", ", info.CommonNames.Concat(info.Names.Select(n => n.Value)).Distinct(StringComparer.OrdinalIgnoreCase)),
            string.Join(" · ", localizer[L.CertificatesRequest.PreviewNewCertificate], localizer.Format(L.CertificatesRequest.PreviewKeyFromRequest, key)));
    }

    /// <summary>
    /// The cells of a DNS step (docs/dev/n2-dns-writes.md 6): the records removed and added, paired in order (a change is one
    /// row, before → after), then the state of the name when it changes (new, deleted, in use). The tombstone value itself is
    /// no row: the state says what it means.
    /// </summary>
    private IEnumerable<(string Attribute, string Before, string After)> DnsCells(DnsRecordChange dns)
    {
        var removed = dns.Removed.Select(value => DnsRecordParser.Parse(value.Span)).ToList();
        var added = dns.Added.Select(value => DnsRecordParser.Parse(value.Span)).ToList();
        var oldRecords = removed.Where(record => record.Type != DnsRecordType.Tombstone).ToList();
        var newRecords = added.Where(record => record.Type != DnsRecordType.Tombstone).ToList();
        for (var i = 0; i < Math.Max(oldRecords.Count, newRecords.Count); i++)
        {
            var before = i < oldRecords.Count ? oldRecords[i] : null;
            var after = i < newRecords.Count ? newRecords[i] : null;
            yield return (localizer.Format(L.DnsZones.PreviewRecord, (after ?? before)!.TypeName), DnsValue(before), DnsValue(after));
        }

        var wasDeleted = dns.TombstonedBefore == true || (removed.Count > 0 && oldRecords.Count == 0);
        var isDeleted = dns.TombstonedAfter == true || (added.Count > 0 && newRecords.Count == 0);
        if (dns.CreatesNode || wasDeleted != isDeleted)
        {
            yield return (
                localizer[L.DnsZones.PreviewName],
                dns.CreatesNode ? string.Empty : localizer[wasDeleted ? L.DnsZones.PreviewNameDeleted : L.DnsZones.PreviewNameInUse],
                localizer[dns.CreatesNode ? L.DnsZones.PreviewNameNew : isDeleted ? L.DnsZones.PreviewNameDeleted : L.DnsZones.PreviewNameInUse]);
        }
    }

    /// <summary>"192.0.2.10 · TTL 3600 s · static"; empty without a record.</summary>
    private string DnsValue(DnsRecord? record)
    {
        if (record is null)
        {
            return string.Empty;
        }

        var age = record.Timestamp is { } stamp
            ? localizer.Format(L.DnsZones.PreviewDynamic, LocalTime(stamp))
            : localizer[L.DnsZones.Static];
        return localizer.Format(L.DnsZones.PreviewValue, record.Data.Text, record.TtlSeconds.ToString(localizer.Culture), age);
    }

    /// <summary>A time in the operator's local time (UTC without a clock), as the preview shows times.</summary>
    private string LocalTime(DateTimeOffset value) =>
        (time is null ? value.ToUniversalTime() : TimeZoneInfo.ConvertTime(value, time.LocalTimeZone)).ToString("g", localizer.Culture);

    /// <summary>
    /// The values of a preview cell. For an existing object (<paramref name="existing"/>) an absent logonHours is shown as
    /// the schedule it means ("All hours") - an empty cell would read like "no hours".
    /// </summary>
    private string Format(string attribute, IReadOnlyList<string> values, bool existing = false) =>
        values.Count == 0 ? (existing && IsLogonHours(attribute) ? localizer[L.LogonHours.Always] : string.Empty)
        : SecretAttributes.IsSecret(attribute, schema) ? SecretAttributes.Mask
        : string.Join("; ", values.Select(v => FormatValue(attribute, v)));

    private static bool IsLogonHours(string attribute) => string.Equals(attribute, Attr.LogonHours, StringComparison.OrdinalIgnoreCase);

    private string FormatValue(string attribute, string value)
    {
        if (IsLogonHours(attribute) && LogonHours.TryParseHex(value, out var hours))
        {
            return time is null
                ? LogonHoursText.Describe(hours, localizer, 0)
                : LogonHoursText.Describe(hours, localizer, time.LocalTimeZone, time.GetUtcNow());
        }

        return formatter.FormatValue(attribute, value, localizer.Culture);
    }

    /// <summary>"1 234 B" in the UI culture, "(brak)" for an absent file.</summary>
    private string SizeOf(byte[]? content) => content is null
        ? localizer[L.PlanPreview.Absent]
        : localizer.Format(L.PlanPreview.Bytes, content.Length.ToString("N0", localizer.Culture));

    /// <summary>"komputer 3, użytkownik 0".</summary>
    private string VersionText(Core.GroupPolicy.GpoVersion version) => localizer.Format(L.PlanPreview.VersionValue, version.Computer, version.User);

    private static string NameOf(string? dn) =>
        dn is not null && DistinguishedName.TryParse(dn, out var parsed) && !parsed.IsRoot ? parsed.Name : dn ?? string.Empty;

    private static string RdnValue(string? rdn)
    {
        if (string.IsNullOrEmpty(rdn))
        {
            return string.Empty;
        }

        return DistinguishedName.TryParse(rdn, out var parsed) && !parsed.IsRoot ? parsed.Name : rdn;
    }

    private static string PathOf(string? dn) => dn is null ? string.Empty : AddressResolver.ToDisplayPath(dn);

    private static string ParentPath(string dn) =>
        DistinguishedName.TryParse(dn, out var parsed) && parsed.Parent is { IsRoot: false } parent ? AddressResolver.ToDisplayPath(parent.ToString()) : string.Empty;
}
