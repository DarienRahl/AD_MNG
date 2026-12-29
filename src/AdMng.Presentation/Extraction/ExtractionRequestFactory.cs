using AdMng.Core.ActiveDirectory;
using AdMng.Core.Directory;
using AdMng.Core.Extraction;
using AdMng.Core.Filters;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.Schema;
using AdMng.Presentation.Filters;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Session;
using AdMng.Presentation.Settings;
using AdMng.Presentation.Views;

namespace AdMng.Presentation.Extraction;

/// <summary>Why the choices of a value extraction cannot be read. Refused before any search.</summary>
public enum ExtractionRefusal
{
    NoContainer,
    NoGroup,
    NoSelection,

    /// <summary>The saved view no longer exists.</summary>
    ViewMissing,

    /// <summary>A saved filter no longer exists: leaving it out would widen the result.</summary>
    FilterMissing,

    /// <summary>A saved filter cannot be compiled (a hand-edited settings file).</summary>
    FilterInvalid,

    /// <summary>A column is secret, confidential, binary or unknown to the schema of the domain.</summary>
    ColumnUnavailable,

    /// <summary><c>DOMAIN\logon</c> in a session without the NetBIOS name of the domain.</summary>
    NoDomainName,
    NoTypes,
    NoColumns,
}

/// <summary>What the session and the settings of the moment add to the choices.</summary>
/// <param name="Info">The session facts (naming context, NetBIOS name).</param>
/// <param name="Schema">The schema of the domain.</param>
/// <param name="Policy">The domain policy (lockout duration, domain SID).</param>
/// <param name="Now">Reference time of the date based filters.</param>
/// <param name="Settings">The settings (days of the quick filters, advanced features, page size).</param>
public sealed record ExtractionRequestContext(
    SessionInfo Info, ISchemaCatalog Schema, DomainPolicy Policy, DateTimeOffset Now, AppSettings Settings)
{
    /// <summary>No DN, identity or value.</summary>
    public override string ToString() => "ExtractionRequestContext";
}

/// <summary>A request, or why there is none.</summary>
public sealed record ExtractionRequestResult
{
    private ExtractionRequestResult()
    {
    }

    public ExtractionRequest? Request { get; private init; }

    /// <summary>Why there is no request.</summary>
    public ExtractionRefusal? Refusal { get; private init; }

    /// <summary>The attribute of <see cref="ExtractionRefusal.ColumnUnavailable"/>, the filter names of <see cref="ExtractionRefusal.FilterInvalid"/>.</summary>
    public string? Detail { get; private init; }

    public static ExtractionRequestResult Of(ExtractionRequest request) => new() { Request = request };

    public static ExtractionRequestResult Refused(ExtractionRefusal refusal, string? detail = null) =>
        new() { Refusal = refusal, Detail = detail };

    public override string ToString() => Refusal is { } refusal ? $"ExtractionRequestResult({refusal})" : "ExtractionRequestResult(request)";
}

/// <summary>
/// The choices of the window (a recipe and the selection of the moment) to the request of the Core reader: the base and the
/// filters of the source as the lists build them (advanced view rule of a container, saved view as in the account review,
/// quick filters, saved filters with their client checks). Nothing is read here.
/// </summary>
public sealed class ExtractionRequestFactory
{
    private readonly ViewLibrary _views;
    private readonly FilterLibrary _filters;

    public ExtractionRequestFactory(ViewLibrary views, FilterLibrary filters)
    {
        _views = views ?? throw new ArgumentNullException(nameof(views));
        _filters = filters ?? throw new ArgumentNullException(nameof(filters));
    }

    /// <summary>The request of <paramref name="choices"/>, or why it cannot be read.</summary>
    /// <param name="choices">The recipe of the window (name and format are not used).</param>
    /// <param name="selection">The selection of the list the window was opened from.</param>
    /// <param name="context">The session and the settings.</param>
    public ExtractionRequestResult Create(ExtractionRecipe choices, IReadOnlyList<string> selection, ExtractionRequestContext context)
    {
        ArgumentNullException.ThrowIfNull(choices);
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(context);
        if (choices.Types == ExtractionObjectTypes.None)
        {
            return ExtractionRequestResult.Refused(ExtractionRefusal.NoTypes);
        }

        if (choices.Columns.Count == 0)
        {
            return ExtractionRequestResult.Refused(ExtractionRefusal.NoColumns);
        }

        foreach (var column in choices.Columns)
        {
            if (column.Kind == ExtractionColumnKind.Attribute && !ExtractionAttributes.IsAvailable(column.Attribute, context.Schema))
            {
                return ExtractionRequestResult.Refused(ExtractionRefusal.ColumnUnavailable, column.Attribute);
            }

            if (column.Kind == ExtractionColumnKind.DomainLogon && string.IsNullOrWhiteSpace(context.Info.DomainNetBiosName))
            {
                return ExtractionRequestResult.Refused(ExtractionRefusal.NoDomainName);
            }
        }

        var nc = context.Info.DefaultNamingContext;
        var source = choices.Source;
        var quick = new List<QuickFilterKind>();
        var filterIds = new List<string>();
        var parts = new List<string>();
        ExtractionSource target;
        switch (source.Kind)
        {
            case ExtractionSourceKind.Container:
                if (string.IsNullOrWhiteSpace(source.Dn))
                {
                    return ExtractionRequestResult.Refused(ExtractionRefusal.NoContainer);
                }

                target = new ExtractionSource.Query(Resolve(source.Dn, nc), source.Scope);

                // As the container list: objects of the advanced view only (System, LostAndFound...) stay out unless it is on.
                if (!context.Settings.ShowAdvancedFeatures)
                {
                    parts.Add(LdapFilter.Not(LdapFilter.Equal(Attr.ShowInAdvancedViewOnly, "TRUE")));
                }

                break;

            case ExtractionSourceKind.SavedView:
                if (source.ViewId is null || _views.FindView(source.ViewId) is not { } view)
                {
                    return ExtractionRequestResult.Refused(ExtractionRefusal.ViewMissing);
                }

                target = new ExtractionSource.Query(view.ResolveBaseDn(nc), view.Scope);
                parts.Add(LdapFilter.Wrap(view.Filter));
                quick.AddRange(view.QuickFilters ?? []);
                filterIds.AddRange(view.SavedFilters ?? []);
                break;

            case ExtractionSourceKind.Group:
                if (string.IsNullOrWhiteSpace(source.Dn))
                {
                    return ExtractionRequestResult.Refused(ExtractionRefusal.NoGroup);
                }

                target = new ExtractionSource.GroupMembers(Resolve(source.Dn, nc), source.Nested);
                break;

            case ExtractionSourceKind.Selection:
                if (selection.Count == 0)
                {
                    return ExtractionRequestResult.Refused(ExtractionRefusal.NoSelection);
                }

                target = new ExtractionSource.Objects(selection);
                break;

            default:
                return ExtractionRequestResult.Refused(ExtractionRefusal.NoContainer);
        }

        quick.AddRange(choices.QuickFilters);
        var chips = quick.Distinct().ToList();
        var days = QuickFilterDays.From(context.Settings);
        parts.AddRange(chips.Select(chip => QuickFilters.Build(chip, context.Now, days, context.Policy.DomainSid)));

        filterIds.AddRange(choices.SavedFilters);
        var saved = new List<SavedFilter>();
        foreach (var id in filterIds.Distinct(StringComparer.Ordinal))
        {
            if (_filters.Find(id) is not { } filter)
            {
                return ExtractionRequestResult.Refused(ExtractionRefusal.FilterMissing);
            }

            saved.Add(filter);
        }

        SavedFilterPlan? plan = null;
        if (saved.Count > 0)
        {
            try
            {
                var filterContext = new FilterContext { Now = context.Now, DefaultNamingContext = nc, Schema = context.Schema };
                plan = SavedFilterPlan.Create(saved.Select(f => f.Definition), filterContext);
            }
            catch (FilterDefinitionException)
            {
                return ExtractionRequestResult.Refused(ExtractionRefusal.FilterInvalid, string.Join(", ", saved.Select(f => f.Name)));
            }

            if (plan.ServerFilter is { } server)
            {
                parts.Add(server);
            }
        }

        var (check, attributes) = ClientChecks(plan, chips.Contains(QuickFilterKind.Locked), context);
        return ExtractionRequestResult.Of(new ExtractionRequest
        {
            Source = target,
            Types = choices.Types,
            EnabledOnly = choices.EnabledOnly,
            ExtraFilter = parts.Count == 0 ? null : LdapFilter.And(parts),
            ClientCheck = check,
            ClientCheckAttributes = attributes,
            Columns = [.. choices.Columns],
            PageSize = context.Settings.PageSize,
        });
    }

    private static string Resolve(string dn, string namingContext) =>
        dn.Replace(SavedView.DomainPlaceholder, namingContext, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// What the server cannot evaluate: the client part of the saved filters and, for the "locked" chip, whether the lock is
    /// still in force (lockoutTime stays set after the lockout duration ended), as the object list does.
    /// </summary>
    private static (Func<DirectoryObject, bool>? Check, IReadOnlyList<string> Attributes) ClientChecks(
        SavedFilterPlan? plan, bool lockedOnly, ExtractionRequestContext context)
    {
        var client = plan is { NeedsClientCheck: true } ? plan : null;
        if (client is null && !lockedOnly)
        {
            return (null, []);
        }

        var attributes = new List<string>(client?.Attributes ?? []);
        if (lockedOnly)
        {
            attributes.Add(Attr.LockoutTime);
        }

        var policy = context.Policy;
        var now = context.Now;
        return (
            obj => (!lockedOnly || (obj.Kind.IsAccount() && policy.GetLockState(obj.GetInt64(Attr.LockoutTime), now) != LockState.NotLocked))
                && (client is null || client.Matches(obj)),
            [.. attributes.Distinct(StringComparer.OrdinalIgnoreCase)]);
    }
}
