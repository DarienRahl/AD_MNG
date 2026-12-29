using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Templates;

namespace AdMng.Core.Batch.Renaming;

/// <summary>Plans a surname change (docs/dev/p3-wizards.md 3, 7).</summary>
public interface INameChangePlanner
{
    /// <summary>
    /// The plan of the chosen values: the names and <c>sAMAccountName</c> / <c>userPrincipalName</c>
    /// (<see cref="SetValuesOperation"/>), the address (<see cref="SetPrimaryMailAddressOperation"/>) and the rename last.
    /// UPNs and addresses are checked in the whole forest through <see cref="PlanningOptions.ForestReader"/>, <c>cn</c> in the
    /// container and <c>sAMAccountName</c> in the domain. The warnings of the change are added to the object.
    /// </summary>
    /// <exception cref="ArgumentException">The account cannot be changed.</exception>
    Task<ChangePlan> PlanAsync(
        IDirectorySession session,
        NameChangeAccount account,
        NameChangeChoice choice,
        PlanningOptions? options,
        string title,
        IProgress<int>? progress,
        CancellationToken cancellationToken);
}

/// <summary>The default <see cref="INameChangePlanner"/>. Stateless.</summary>
/// <param name="planner">The change planner.</param>
public sealed class NameChangePlanner(IChangePlanner planner) : INameChangePlanner
{
    private readonly IChangePlanner _planner = planner ?? throw new ArgumentNullException(nameof(planner));

    public async Task<ChangePlan> PlanAsync(
        IDirectorySession session,
        NameChangeAccount account,
        NameChangeChoice choice,
        PlanningOptions? options,
        string title,
        IProgress<int>? progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(choice);
        ArgumentNullException.ThrowIfNull(title);
        if (!account.CanChange)
        {
            throw new ArgumentException("The account cannot be changed.", nameof(account));
        }

        var request = new BatchRequest([account.DistinguishedName], Operations(account, choice)) { Title = title };
        var planning = (options ?? new PlanningOptions()) with { CheckUpnForest = true };
        var plan = await _planner.PlanAsync(session, request, planning, progress, cancellationToken).ConfigureAwait(false);
        return plan with { Objects = [.. plan.Objects.Select(o => Warn(o, account, choice))] };
    }

    private static List<BatchOperation> Operations(NameChangeAccount account, NameChangeChoice choice)
    {
        var operations = new List<BatchOperation>();
        foreach (var (attribute, value) in new[]
                 {
                     (Attr.Sn, choice.Surname),
                     (Attr.GivenName, choice.GivenName),
                     (Attr.DisplayName, choice.DisplayName),
                     (Attr.SamAccountName, choice.SamAccountName),
                     (Attr.UserPrincipalName, choice.UserPrincipalName),
                 })
        {
            if (Chosen(value) is { } chosen)
            {
                operations.Add(new SetValuesOperation(attribute, [chosen]));
            }
        }

        if (Chosen(choice.Mail) is { } mail)
        {
            operations.Add(new SetPrimaryMailAddressOperation(mail, choice.KeepOldAddress));
        }

        // Last: the other steps name the object by its current DN.
        if (Chosen(choice.FullName) is { } name && name != account.Name)
        {
            operations.Add(new RenameOperation(TemplateLiteral.Escape(name)));
        }

        return operations;
    }

    private static string? Chosen(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>The warnings of the change, by what the plan writes.</summary>
    private static ObjectPlan Warn(ObjectPlan plan, NameChangeAccount account, NameChangeChoice choice)
    {
        var written = plan.Changes.SelectMany(c => c.Attributes).Select(a => a.Attribute).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var issues = new List<ValidationIssue>();
        var samChanges = written.Contains(Attr.SamAccountName);
        if (samChanges)
        {
            issues.Add(new ValidationIssue(IssueSeverity.Warning, WizardIssueCodes.NameChangeSamAccountName,
                "The pre-Windows 2000 name changes: the person signs in with the new one, and what uses the old name is affected.",
                Attr.SamAccountName));
        }

        if (written.Contains(Attr.UserPrincipalName))
        {
            if (account.RequiresSmartCard)
            {
                issues.Add(new ValidationIssue(IssueSeverity.Warning, WizardIssueCodes.UpnSmartCard,
                    "The account requires a smart card; the certificate may name the old UPN.", Attr.UserPrincipalName));
            }

            if (account.HasServicePrincipalName)
            {
                issues.Add(new ValidationIssue(IssueSeverity.Warning, WizardIssueCodes.UpnServicePrincipalNames,
                    "The account has service principal names; keytabs may use the old UPN.", Attr.UserPrincipalName));
            }
        }

        var surnameChanges = Chosen(choice.Surname) is { } surname && surname != account.Surname;
        foreach (var (attribute, path) in new[]
                 {
                     (Attr.HomeDirectory, account.HomeDirectory),
                     (Attr.ProfilePath, account.ProfilePath),
                     (Attr.ScriptPath, account.ScriptPath),
                 })
        {
            if (path is not null && ((samChanges && Holds(path, account.SamAccountName)) || (surnameChanges && Holds(path, account.Surname))))
            {
                issues.Add(new ValidationIssue(IssueSeverity.Info, WizardIssueCodes.NameChangePathKeepsOldName,
                    "The path still holds the old name; folders and scripts are not renamed.", attribute));
            }
        }

        return issues.Count == 0 ? plan : plan with { Issues = [.. plan.Issues, .. issues] };
    }

    /// <summary>The path holds the name (of three letters or more), with or without Polish letters.</summary>
    private static bool Holds(string path, string? name) =>
        name is { Length: > 2 }
        && Diacritics.Remove(path).Contains(Diacritics.Remove(name), StringComparison.OrdinalIgnoreCase);
}
