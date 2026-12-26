using System.Text.Json;
using AdMng.Core.Directory;
using AdMng.Core.Extraction;
using AdMng.Core.Filters;
using AdMng.Core.GroupSync;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.Schema;
using AdMng.Presentation.Extraction;
using AdMng.Presentation.Filters;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Views;
using Dn = AdMng.Core.Ldap.DistinguishedName;

namespace AdMng.Presentation.GroupSync;

/// <summary>A request of the query source, or why there is none (a resource key of the message).</summary>
internal readonly record struct GroupSyncQuery(ExtractionRequest? Request, string? Refusal, string? Detail = null)
{
    public static GroupSyncQuery Refused(string key, string? detail = null) => new(null, key, detail);

    /// <summary>No DN or filter.</summary>
    public override string ToString() => Refusal is null ? "GroupSyncQuery(request)" : $"GroupSyncQuery({Refusal})";
}

/// <summary>
/// The requests of the two query sources (docs/dev/p3-group-sync.md 4): a container with a typed LDAP filter and saved
/// filters, or a saved view. Nothing is read here. A request never hides advanced-view objects (a hidden member must not look
/// unwanted), has <see cref="ExtractionRequest.EnabledOnly"/> set explicitly and one column of DNs; a base outside the session's
/// domain and a condition that reads a secret or confidential attribute are refused.
/// </summary>
internal static class GroupSyncQueries
{
    private static readonly ExtractionColumn[] Columns = [new(ExtractionColumnKind.DistinguishedName)];

    /// <summary>The request of a container source.</summary>
    /// <param name="info">The session facts (the naming context).</param>
    /// <param name="schema">The schema of the domain.</param>
    /// <param name="filters">The saved filters.</param>
    /// <param name="containerDn">The search base.</param>
    /// <param name="scope">The container alone or with all sub-OUs.</param>
    /// <param name="typedFilter">An LDAP filter as typed; empty for none.</param>
    /// <param name="filterIds">The chosen saved filters.</param>
    /// <param name="types">The object types.</param>
    /// <param name="enabledOnly">Enabled accounts only.</param>
    /// <param name="pageSize">The page size of the searches.</param>
    /// <param name="now">Reference time of the date based saved filters.</param>
    public static GroupSyncQuery Container(
        SessionInfo info,
        ISchemaCatalog schema,
        FilterLibrary filters,
        string containerDn,
        SearchScope scope,
        string typedFilter,
        IReadOnlyList<string> filterIds,
        ExtractionObjectTypes types,
        bool enabledOnly,
        int pageSize,
        DateTimeOffset now)
    {
        var parts = new List<string>();
        var typed = typedFilter.Trim();
        if (typed.Length > 0)
        {
            var wrapped = LdapFilter.Wrap(typed);
            if (LdapFilter.Validate(wrapped) is not null)
            {
                return GroupSyncQuery.Refused(L.Views.InvalidFilter);
            }

            parts.Add(wrapped);
        }

        var saved = new List<SavedFilter>();
        foreach (var id in filterIds.Distinct(StringComparer.Ordinal))
        {
            if (filters.Find(id) is not { } filter)
            {
                return GroupSyncQuery.Refused(L.Extraction.FilterMissing);
            }

            saved.Add(filter);
        }

        SavedFilterPlan? plan = null;
        if (saved.Count > 0)
        {
            try
            {
                var context = new FilterContext { Now = now, DefaultNamingContext = info.DefaultNamingContext, Schema = schema };
                plan = SavedFilterPlan.Create(saved.Select(f => f.Definition), context);
            }
            catch (FilterDefinitionException)
            {
                return GroupSyncQuery.Refused(L.Extraction.FilterInvalid, string.Join(", ", saved.Select(f => f.Name)));
            }

            if (plan.ServerFilter is { } server)
            {
                parts.Add(server);
            }
        }

        var client = plan is { NeedsClientCheck: true } ? plan : null;
        Func<DirectoryObject, bool>? check = client is null ? null : obj => client.Matches(obj);
        return Checked(info, schema, new ExtractionRequest
        {
            Source = new ExtractionSource.Query(containerDn, scope),
            Types = types,
            EnabledOnly = enabledOnly,
            ExtraFilter = parts.Count == 0 ? null : LdapFilter.And(parts),
            ClientCheck = check,
            ClientCheckAttributes = client?.Attributes ?? [],
            Columns = Columns,
            PageSize = pageSize,
        });
    }

    /// <summary>The request of a saved view, with its filter, chips and saved filters as the lists apply them.</summary>
    public static GroupSyncQuery SavedView(
        ExtractionRequestFactory factory,
        string viewId,
        ExtractionObjectTypes types,
        bool enabledOnly,
        ExtractionRequestContext context)
    {
        var recipe = new ExtractionRecipe
        {
            Source = new ExtractionRecipeSource { Kind = ExtractionSourceKind.SavedView, ViewId = viewId },
            Types = types,
            EnabledOnly = enabledOnly,
            Columns = Columns,
        };
        var created = factory.Create(recipe, [], context);
        return created.Request is { } request
            ? Checked(context.Info, context.Schema, request with { PageSize = Math.Clamp(request.PageSize, 1, 5000) })
            : GroupSyncQuery.Refused(
                created.Refusal switch
                {
                    ExtractionRefusal.ViewMissing => L.Extraction.ViewMissing,
                    ExtractionRefusal.FilterMissing => L.Extraction.FilterMissing,
                    ExtractionRefusal.FilterInvalid => L.Extraction.FilterInvalid,
                    ExtractionRefusal.NoTypes => L.Extraction.NoTypes,
                    var other => throw new InvalidOperationException($"Unexpected refusal of a saved view: {other}."),
                },
                created.Detail);
    }

    /// <summary>
    /// What a query of this choice reads, as far as the libraries define it: the saved view and the saved filters it names.
    /// A comparison made from another signature is old.
    /// </summary>
    public static string Signature(ViewLibrary views, FilterLibrary filters, string? viewId, IReadOnlyList<string> filterIds)
    {
        var view = viewId is null ? null : views.FindView(viewId);
        var ids = filterIds.Concat(view?.SavedFilters ?? []).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
        return JsonSerializer.Serialize(new { View = view, Filters = ids.Select(filters.Find).ToList() }, JsonSettingsStore.SerializerOptions);
    }

    private static GroupSyncQuery Checked(SessionInfo info, ISchemaCatalog schema, ExtractionRequest request)
    {
        var baseDn = ((ExtractionSource.Query)request.Source).BaseDn;
        if (!Dn.TryParse(baseDn, out var dn) || !dn.DomainComponent.Equals(Dn.Parse(info.DefaultNamingContext)))
        {
            return GroupSyncQuery.Refused(L.GroupSync.RefusedOtherDomain);
        }

        return GroupSyncReader.ReadsSecretAttribute(request, schema)
            ? GroupSyncQuery.Refused(L.GroupSync.RefusedSecretCondition)
            : new GroupSyncQuery(request, null);
    }
}
