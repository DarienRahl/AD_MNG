using System.Globalization;
using System.Management.Automation;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Batch.Pending;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.Schema;
using AdMng.Core.Security;
using AdMng.PowerShell.Reading;

namespace AdMng.PowerShell.Planning;

/// <summary>
/// The rows the plan commands write (docs/dev/r2-powershell-writes.md 3): one row per change of each object as the plan holds
/// it, with the object, the change, the value before and after, a note (warnings and errors in the window's language) and the
/// distinguished name. Plain text; a secret value is masked.
/// </summary>
internal static class AdmPlanRows
{
    /// <summary>The type name of a row (its table view is in <c>Formats.AdmFormats</c>).</summary>
    public const string TypeName = "AdMng.PlanChange";

    /// <summary>The most characters of a cell of values.</summary>
    private const int MaxCell = 120;

    /// <summary>
    /// The rows of one object of a plan; an object without any change gives one row that says so. The first row carries the
    /// object's errors ("will not run") and warnings, each row its change's warnings. A password is never part of a row: the
    /// entry's <paramref name="operations"/> say whether it is generated or typed.
    /// </summary>
    public static IEnumerable<PSObject> Of(
        ObjectPlan plan,
        IReadOnlyList<BatchOperation> operations,
        ISchemaCatalog schema,
        CultureInfo culture,
        Func<ValidationIssue, string> describe)
    {
        var password = operations.Select(PendingOperations.PasswordOf).OfType<PendingPassword>().FirstOrDefault();
        var notes = Notes(plan.Issues, IssueSeverity.Warning, describe).ToList();
        var errors = Notes(plan.Issues.Concat(plan.Changes.SelectMany(c => c.Issues)), IssueSeverity.Error, describe).ToList();
        if (errors.Count > 0)
        {
            notes.Insert(0, AdmText.Format(culture, AdmText.Keys.PlanNoteSkipped, string.Join(" ", errors)));
        }

        if (plan.IsNoOp)
        {
            yield return Row(plan, AdmText.Get(culture, AdmText.Keys.PlanChangeNone), string.Empty, string.Empty, notes);
            yield break;
        }

        var first = true;
        foreach (var change in plan.Changes)
        {
            var mine = Notes(change.Issues, IssueSeverity.Warning, describe).ToList();
            foreach (var cell in Cells(plan, change, password, schema, culture))
            {
                yield return Row(plan, cell.Change, cell.Before, cell.After, first ? notes.Concat(mine).Distinct().ToList() : mine);
                first = false;
                mine = [];
            }
        }
    }

    private static IEnumerable<string> Notes(IEnumerable<ValidationIssue> issues, IssueSeverity severity, Func<ValidationIssue, string> describe) =>
        issues.Where(i => i.Severity == severity).Select(describe).Distinct();

    private static IEnumerable<(string Change, string Before, string After)> Cells(
        ObjectPlan plan,
        PlannedChange change,
        PendingPassword? password,
        ISchemaCatalog schema,
        CultureInfo culture)
    {
        string Label(string key, params object?[] args) => AdmText.Format(culture, key, args);
        switch (change.Action)
        {
            case ChangeAction.Create:
                yield return (NewLabel(plan.Kind, culture), string.Empty, ParentOf(plan.DistinguishedName));
                foreach (var attribute in change.Attributes)
                {
                    if (CreatedCells(attribute, schema, culture) is { } created)
                    {
                        yield return created;
                    }
                }

                break;
            case ChangeAction.ResetPassword:
                yield return (Label(AdmText.Keys.PlanChangePassword), string.Empty,
                    Label(password?.IsGenerated == true ? AdmText.Keys.PlanPasswordGenerated : AdmText.Keys.PlanPasswordTyped));
                break;
            case ChangeAction.Modify:
                foreach (var attribute in change.Attributes)
                {
                    yield return AttributeCells(attribute, schema, culture);
                }

                break;
            case ChangeAction.AddMember:
                yield return (Label(AdmText.Keys.PlanChangeAddMember), string.Empty, LeafName(change.TargetDn));
                break;
            case ChangeAction.RemoveMember:
                yield return (Label(AdmText.Keys.PlanChangeRemoveMember), LeafName(change.TargetDn), string.Empty);
                break;
            case ChangeAction.Rename:
                yield return (Label(AdmText.Keys.PlanChangeRename), LeafName(plan.DistinguishedName), LeafName(change.TargetDn));
                break;
            case ChangeAction.Move:
                yield return (Label(AdmText.Keys.PlanChangeMove), ParentOf(plan.DistinguishedName), change.TargetDn ?? string.Empty);
                break;
            case ChangeAction.Delete:
                yield return (Label(change.DeleteSubtree ? AdmText.Keys.PlanChangeDeleteSubtree : AdmText.Keys.PlanChangeDelete), string.Empty, string.Empty);
                break;
            case ChangeAction.ModifySecurity when change.IsParentEntry:
                yield return (Label(AdmText.Keys.PlanChangeChildDeletion), string.Empty, Label(AdmText.Keys.PlanDenied));
                break;
            case ChangeAction.ModifySecurity when DeletionProtection.Protects(change):
                yield return (Label(AdmText.Keys.PlanChangeProtection), string.Empty, Label(AdmText.Keys.PlanProtectionOn));
                break;
            default:
                yield return (change.Action.ToString(), string.Empty, string.Empty);
                break;
        }
    }

    private static string NewLabel(ObjectKind kind, CultureInfo culture) => AdmText.Get(culture, kind switch
    {
        ObjectKind.Group => AdmText.Keys.PlanChangeNewGroup,
        ObjectKind.Contact => AdmText.Keys.PlanChangeNewContact,
        ObjectKind.OrganizationalUnit => AdmText.Keys.PlanChangeNewOrganizationalUnit,
        _ => AdmText.Keys.PlanChangeNewUser,
    });

    /// <summary>One value of a new object; null for <c>objectClass</c>, which the first row already says.</summary>
    private static (string Change, string Before, string After)? CreatedCells(AttributeChange change, ISchemaCatalog schema, CultureInfo culture)
    {
        if (string.Equals(change.Attribute, Attr.ObjectClass, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (string.Equals(change.Attribute, Attr.UserAccountControl, StringComparison.OrdinalIgnoreCase)
            && change.NewValues is [var control] && int.TryParse(control, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var flags))
        {
            return (AdmText.Get(culture, AdmText.Keys.PlanChangeAccount), string.Empty, AccountState(flags, culture));
        }

        if (string.Equals(change.Attribute, Attr.GroupType, StringComparison.OrdinalIgnoreCase)
            && change.NewValues is [var type] && int.TryParse(type, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var groupType))
        {
            var scope = AdmText.Get(culture, GroupTypes.GetScope(groupType) switch
            {
                GroupScope.DomainLocal => AdmText.Keys.PlanScopeDomainLocal,
                GroupScope.Universal => AdmText.Keys.PlanScopeUniversal,
                _ => AdmText.Keys.PlanScopeGlobal,
            });
            var category = AdmText.Get(culture, GroupTypes.IsSecurity(groupType) ? AdmText.Keys.PlanCategorySecurity : AdmText.Keys.PlanCategoryDistribution);
            return (AdmText.Get(culture, AdmText.Keys.PlanChangeGroupType), string.Empty, $"{scope}, {category}");
        }

        return (change.Attribute, string.Empty, Cell(change.NewValues, SecretAttributes.IsSecret(change.Attribute, schema)));
    }

    private static string AccountState(int flags, CultureInfo culture) => AdmText.Get(culture,
        (flags & (int)UserAccountControl.AccountDisable) != 0 ? AdmText.Keys.PlanAccountDisabled : AdmText.Keys.PlanAccountEnabled);

    private static (string Change, string Before, string After) AttributeCells(AttributeChange change, ISchemaCatalog schema, CultureInfo culture)
    {
        if (AccountCells(change, culture) is { } account)
        {
            return account;
        }

        var secret = SecretAttributes.IsSecret(change.Attribute, schema);
        var before = Cell(change.OldValues, secret);
        var after = Cell(change.NewValues, secret);
        return change.Kind switch
        {
            AttributeChangeKind.AddValues => (AdmText.Format(culture, AdmText.Keys.PlanChangeValueAdd, change.Attribute), string.Empty, after),
            AttributeChangeKind.RemoveValues => (AdmText.Format(culture, AdmText.Keys.PlanChangeValueRemove, change.Attribute), after, string.Empty),
            AttributeChangeKind.Clear => (change.Attribute, before, string.Empty),
            _ => (change.Attribute, before, after),
        };
    }

    /// <summary>Enable/disable, unlock and "change password at next logon" as words instead of the stored numbers; null for every other change.</summary>
    private static (string Change, string Before, string After)? AccountCells(AttributeChange change, CultureInfo culture)
    {
        if (change.Kind == AttributeChangeKind.Replace && change.NewValues is ["0"]
            && string.Equals(change.Attribute, Attr.PwdLastSet, StringComparison.OrdinalIgnoreCase))
        {
            return (AdmText.Get(culture, AdmText.Keys.PlanChangeAtLogon), string.Empty, AdmText.Get(culture, AdmText.Keys.PlanRequired));
        }

        if (change.Kind != AttributeChangeKind.Replace || change.OldValues is not [var read] || change.NewValues is not [var written])
        {
            return null;
        }

        if (string.Equals(change.Attribute, Attr.LockoutTime, StringComparison.OrdinalIgnoreCase) && written == "0")
        {
            return (AdmText.Get(culture, AdmText.Keys.PlanChangeUnlock), AdmText.Get(culture, AdmText.Keys.PlanAccountLocked),
                AdmText.Get(culture, AdmText.Keys.PlanAccountUnlocked));
        }

        if (string.Equals(change.Attribute, Attr.UserAccountControl, StringComparison.OrdinalIgnoreCase)
            && int.TryParse(read, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var oldFlags)
            && int.TryParse(written, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var newFlags)
            && (oldFlags ^ newFlags) == (int)UserAccountControl.AccountDisable)
        {
            return (AdmText.Get(culture, AdmText.Keys.PlanChangeAccount), AccountState(oldFlags, culture), AccountState(newFlags, culture));
        }

        return null;
    }

    private static string Cell(IReadOnlyList<string> values, bool secret)
    {
        if (values.Count == 0)
        {
            return string.Empty;
        }

        if (secret)
        {
            return SecretAttributes.Mask;
        }

        var text = string.Join("; ", values).ReplaceLineEndings(" ");
        return text.Length > MaxCell ? string.Concat(text.AsSpan(0, MaxCell - 1), "…") : text;
    }

    private static string LeafName(string? dn) =>
        DistinguishedName.TryParse(dn, out var parsed) && !parsed.IsRoot ? parsed.Name : dn ?? string.Empty;

    private static string ParentOf(string dn) =>
        DistinguishedName.TryParse(dn, out var parsed) && parsed.Parent is { } parent ? parent.ToString() : string.Empty;

    private static PSObject Row(ObjectPlan plan, string change, string before, string after, IReadOnlyList<string> notes)
    {
        var row = new PSObject();
        row.Properties.Add(new PSNoteProperty("Object", plan.DisplayName));
        row.Properties.Add(new PSNoteProperty("Change", change));
        row.Properties.Add(new PSNoteProperty("Before", before));
        row.Properties.Add(new PSNoteProperty("After", after));
        row.Properties.Add(new PSNoteProperty("Note", string.Join(" ", notes)));
        row.Properties.Add(new PSNoteProperty("DistinguishedName", plan.DistinguishedName));
        row.TypeNames.Insert(0, TypeName);
        return row;
    }
}
