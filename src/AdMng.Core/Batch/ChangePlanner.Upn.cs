using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch.Creation;
using AdMng.Core.Batch.Planning;
using AdMng.Core.Batch.UpnSuffixes;
using AdMng.Core.Ldap;
using AdMng.Core.MailAddresses;
using AdMng.Core.Model;

namespace AdMng.Core.Batch;

// UPN suffix change (docs/dev/p3-wizards.md 4, 7): the operation (applied per object) and the forest-wide uniqueness of
// the new userPrincipalName values (PlanningOptions.CheckUpnForest).
public sealed partial class ChangePlanner
{
    /// <summary>
    /// The new UPNs of the plan that another object of the forest holds, searched on the global catalog of the window's DC
    /// (<see cref="PlanningOptions.ForestReader"/>). One domain: the domain search covers it. Several domains without a
    /// reader: an info on every object. The domain's own duplicates are reported already and are not repeated.
    /// </summary>
    private static async Task CheckUpnForestAsync(PlanningContext context, IReadOnlyList<ObjectPlanDraft> drafts)
    {
        var claims = new Dictionary<string, List<ObjectPlanDraft>>(StringComparer.OrdinalIgnoreCase);
        foreach (var draft in drafts.Where(d => d.Current is not null))
        {
            if (FindChange(draft, Attr.UserPrincipalName) is not { Kind: AttributeChangeKind.Replace or AttributeChangeKind.AddValues } change)
            {
                continue;
            }

            foreach (var value in change.NewValues)
            {
                if (!claims.TryGetValue(value, out var claimants))
                {
                    claims[value] = claimants = [];
                }

                claimants.Add(draft);
            }
        }

        if (claims.Count == 0)
        {
            return;
        }

        var scope = MailAddressScope.For(await context.GetForestAsync().ConfigureAwait(false), context.Options.ForestReader is not null);
        if (scope == UniquenessScope.ForestSingleDomain)
        {
            return;
        }

        if (scope == UniquenessScope.Domain)
        {
            foreach (var draft in claims.Values.SelectMany(c => c).Distinct())
            {
                draft.AttributeIssues.Add(PlanValidation.Info(WizardIssueCodes.UpnCheckedInDomainOnly,
                    "The forest has several domains and no global catalog is used: the new UPN was checked in this domain only.",
                    Attr.UserPrincipalName));
            }

            return;
        }

        var baseDn = string.Empty;
        foreach (var chunk in claims.Keys.Chunk(PlanValidation.LookupBatchSize))
        {
            var filter = LdapFilter.Or(chunk.Select(upn => LdapFilter.Equal(Attr.UserPrincipalName, upn)));
            var (found, used) = await SearchForestAsync(
                context, context.Options.ForestReader!, baseDn, filter, [Attr.ObjectGuid, Attr.UserPrincipalName]).ConfigureAwait(false);
            baseDn = used;
            foreach (var owner in found)
            {
                ReportUpnOwner(claims, owner);
            }
        }
    }

    private static void ReportUpnOwner(Dictionary<string, List<ObjectPlanDraft>> claims, DirectoryObject owner)
    {
        if (owner.GetString(Attr.UserPrincipalName) is not { } upn || !claims.TryGetValue(upn, out var claimants))
        {
            return;
        }

        foreach (var draft in claimants)
        {
            // The same object, or the domain search said it already.
            if (IsSameObject(draft, owner)
                || draft.AttributeIssues.Any(i => i.Code == IssueCodes.Duplicate
                    && string.Equals(i.Attribute, Attr.UserPrincipalName, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            draft.AttributeIssues.Add(PlanValidation.Error(IssueCodes.Duplicate,
                $"The value '{upn}' of '{Attr.UserPrincipalName}' is already used by '{owner.DistinguishedName}'.", Attr.UserPrincipalName));
        }
    }

    private sealed partial class RequestAnalysis
    {
        private void PrepareUpnSuffix(int index, ChangeUpnSuffixOperation operation)
        {
            AddAttributes(Attr.UserPrincipalName, Attr.SamAccountName, Attr.ServicePrincipalName);
            var suffix = UpnSuffixRules.Normalize(operation.NewSuffix);
            if (!UpnSuffixRules.IsValidSuffix(suffix) || operation.FromSuffixes is null)
            {
                OperationErrors[index] ??= PlanValidation.Error(IssueCodes.InvalidValue,
                    $"'{suffix}' is not a valid UPN suffix.", Attr.UserPrincipalName);
            }
        }
    }

    private sealed partial class ObjectOperationPlanner
    {
        /// <summary>
        /// The current UPN with the new suffix; an account without one, with a service principal as UPN, <c>krbtgt</c> or
        /// with another suffix than asked for stays as it is, with a finding.
        /// </summary>
        private void ApplyChangeUpnSuffix(ChangeUpnSuffixOperation operation)
        {
            if (!RequireKind(IsPasswordAccount, "UPN suffix change"))
            {
                return;
            }

            var upn = _draft.CurrentValues(Attr.UserPrincipalName) is [var current, ..] ? current : null;
            var sam = _draft.CurrentValues(Attr.SamAccountName) is [var name, ..] ? name : null;
            var from = operation.FromSuffixes.Select(UpnSuffixRules.Normalize).Where(s => s.Length > 0).ToList();
            var change = UpnSuffixRules.Change(upn, sam, UpnSuffixRules.Normalize(operation.NewSuffix), from);
            if (change.NewUpn is null)
            {
                switch (change.State)
                {
                    case UpnAccountState.NoUpn:
                        _draft.Issues.Add(PlanValidation.Warning(WizardIssueCodes.UpnNone,
                            "The account has no userPrincipalName with a suffix; it is not changed.", Attr.UserPrincipalName));
                        break;
                    case UpnAccountState.OtherSuffix:
                        _draft.Issues.Add(PlanValidation.Info(WizardIssueCodes.UpnOtherSuffix,
                            "The UPN suffix is not one of the suffixes to change from; the account is not changed.", Attr.UserPrincipalName));
                        break;
                    case UpnAccountState.ServicePrincipal or UpnAccountState.Krbtgt:
                        _draft.Issues.Add(PlanValidation.Warning(WizardIssueCodes.UpnServiceAccount,
                            "The account is krbtgt or its UPN is a service principal; it is not changed.", Attr.UserPrincipalName));
                        break;
                }

                return;
            }

            Edit(Attr.UserPrincipalName).Replace([change.NewUpn]);
            var control = _current.GetInt32(Attr.UserAccountControl) ?? 0;
            if (((UserAccountControl)control).HasFlag(UserAccountControl.SmartcardRequired))
            {
                _draft.Issues.Add(PlanValidation.Warning(WizardIssueCodes.UpnSmartCard,
                    "The account requires a smart card; the certificate may name the old UPN.", Attr.UserPrincipalName));
            }

            if (_current.Has(Attr.ServicePrincipalName))
            {
                _draft.Issues.Add(PlanValidation.Warning(WizardIssueCodes.UpnServicePrincipalNames,
                    "The account has service principal names; keytabs may use the old UPN.", Attr.UserPrincipalName));
            }
        }
    }
}
