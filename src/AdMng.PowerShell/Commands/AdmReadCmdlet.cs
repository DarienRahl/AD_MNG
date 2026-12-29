using System.Management.Automation;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.PowerShell.Completion;
using AdMng.PowerShell.Reading;

namespace AdMng.PowerShell.Commands;

/// <summary>
/// Base of Sternik AD's read commands (docs/dev/r1-powershell-window.md 12.0, part 2): reads only through the window's directory
/// (<see cref="IAdmWindowContext.Reader"/>, one DC - there is no <c>-Server</c> and no <c>-Credential</c>), on the pipeline thread
/// with the stop token of the pipeline, one object at a time (nothing is collected: a consumer that stops after 50 results stops
/// the read), every filter built by <see cref="AdmFilterBuilder"/> from <see cref="LdapFilter"/>.
/// </summary>
public abstract class AdmReadCmdlet : AdmCmdlet
{
    // One per command invocation, not per read (audit ps-commands-7): the "shown once" message of a hidden attribute was shown once per
    // identity, and the projector's cache of mandatory attributes was made again for every one.
    private readonly HashSet<string> _reportedHidden = new(StringComparer.OrdinalIgnoreCase);
    private AdmObjectProjector? _projector;

    // What the command has returned so far, over all its reads and pipeline input: -ResultSetSize counts the command, not each
    // read (ps-commands report note: each identity and each group got the whole limit).
    private int _returned;

    /// <summary>Attributes to return besides the defaults of the command; <c>*</c> returns everything the account may read.</summary>
    [Parameter]
    [ArgumentCompleter(typeof(AdmAttributeCompleter))]
    public string[]? Properties { get; set; }

    /// <summary>How many objects the domain controller returns per page (paged results); results are passed on as each page arrives.</summary>
    [Parameter]
    [ValidateRange(1, 10000)]
    public int ResultPageSize { get; set; } = 500;

    /// <summary>
    /// The most objects the command returns, over all its identities, groups and pipeline input; 0 (the default) returns all. Once the
    /// command has returned them it reads nothing more: an identity after that point is not looked at, so it is reported neither as
    /// not found nor as invalid.
    /// </summary>
    [Parameter]
    [ValidateRange(0, int.MaxValue)]
    public int ResultSetSize { get; set; }

    /// <summary>True once the command has returned the <see cref="ResultSetSize"/> objects it may (never without a limit).</summary>
    private protected bool ResultSetFull => ResultSetSize > 0 && _returned >= ResultSetSize;

    /// <summary>
    /// What the command may still return - the size limit of its next read - or 0 for no limit. It is 0 also once the command is full,
    /// so a caller checks <see cref="ResultSetFull"/> first and reads nothing then; a read with this 0 would read everything.
    /// </summary>
    private protected int ResultSetLeft => ResultSetSize == 0 ? 0 : Math.Max(ResultSetSize - _returned, 0);

    /// <summary>
    /// Reads the objects of one search and writes them to the pipeline; returns how many were written and whether the directory failed
    /// the read. Nothing is read once the command has returned its <see cref="ResultSetSize"/> (<see cref="ResultSetFull"/>).
    /// </summary>
    /// <param name="context">The window's services.</param>
    /// <param name="search">
    /// The search; <see cref="DirectorySearch.PageSize"/> and <see cref="DirectorySearch.SizeLimit"/> (what the command may still
    /// return) are filled in here.
    /// </param>
    /// <param name="projection">The attributes of the result objects.</param>
    /// <param name="target">What a directory error names (the identity or the search base).</param>
    /// <param name="missingBaseIsAnError">
    /// False when the caller reads an object by its distinguished name and reports "not found" itself: the directory's "no such
    /// object" then reaches it as an exception instead of an error record.
    /// </param>
    private protected AdmReadResult WriteSearch(IAdmWindowContext context, DirectorySearch search, AdmProjection projection, string? target, bool missingBaseIsAnError = true)
    {
        if (ResultSetFull)
        {
            return new AdmReadResult(0, Failed: false);
        }

        var withLimits = search with { PageSize = ResultPageSize, SizeLimit = ResultSetLeft };
        return Stream(context, context.Reader.SearchAsync(withLimits, StopToken), projection, target, missingBaseIsAnError);
    }

    /// <summary>
    /// Writes the objects of <paramref name="source"/> projected as script objects; a directory error becomes an error record, and the
    /// result says so (audit ps-commands-1: a caller that saw only "nothing written" also reported the object as not found). Each
    /// object counts against <see cref="ResultSetSize"/>; a source that is not a <see cref="WriteSearch"/> is limited by its caller
    /// (<see cref="ResultSetLeft"/>), and nothing of it is read once the command has returned them all.
    /// </summary>
    private protected AdmReadResult Stream(IAdmWindowContext context, IAsyncEnumerable<DirectoryObject> source, AdmProjection projection, string? target, bool missingBaseIsAnError = true)
    {
        if (ResultSetFull)
        {
            return new AdmReadResult(0, Failed: false);
        }

        var projector = _projector ??= new AdmObjectProjector(context.Reader, context.KnownContainers);
        var reported = _reportedHidden;
        var written = 0;
        try
        {
            WriteAll(
                ProjectAsync(source, projector, projection, StopToken),
                projected =>
                {
                    foreach (var hidden in projected.HiddenAttributes)
                    {
                        if (reported.Add(hidden))
                        {
                            WriteError(AdmErrors.HiddenAttribute(UiCulture, hidden, (string)projected.Object.Properties["DistinguishedName"].Value));
                        }
                    }

                    written++;
                    _returned++;
                    return projected.Object;
                });
        }
        catch (DirectoryException error) when (error.Kind != DirectoryErrorKind.NoSuchObject || missingBaseIsAnError)
        {
            if (StopToken.IsCancellationRequested)
            {
                // The read ended because the operator stopped it, not because the directory failed.
                throw new PipelineStoppedException();
            }

            WriteError(AdmErrors.FromDirectory(UiCulture, error, target));
            return new AdmReadResult(written, Failed: true);
        }

        return new AdmReadResult(written, Failed: false);
    }

    /// <summary>The attributes and type names of the command's objects; ends the command with an error when a name is refused.</summary>
    private protected AdmProjection Project(IAdmWindowContext context, AdmObjectType type)
    {
        var projection = AdmProjection.Create(type, Properties, context.Reader.Schema, UiCulture, out var problem);
        if (projection is null)
        {
            ThrowTerminatingError(AdmErrors.InvalidArgument(problem!, "AdmInvalidProperty", Properties));
        }

        return projection!;
    }

    /// <summary>The filter text of a ready LDAP filter; ends the command with an error when its syntax is wrong.</summary>
    private protected string CheckLdapFilter(string filter)
    {
        var problem = AdmFilterBuilder.CheckRaw(filter, out var wrapped);
        if (problem is not null)
        {
            ThrowTerminatingError(AdmErrors.InvalidArgument(Text(AdmText.Keys.LdapFilterInvalid, problem), "AdmInvalidLdapFilter", filter));
        }

        return wrapped;
    }

    private static async IAsyncEnumerable<AdmProjected> ProjectAsync(
        IAsyncEnumerable<DirectoryObject> source,
        AdmObjectProjector projector,
        AdmProjection projection,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var obj in source.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            yield return await projector.ProjectAsync(obj, projection, cancellationToken).ConfigureAwait(false);
        }
    }
}

/// <summary>What one read wrote: how many objects, and whether the directory failed it (its error was written).</summary>
internal readonly record struct AdmReadResult(int Written, bool Failed);

/// <summary>A read command that searches below a base: <c>-SearchBase</c> and <c>-SearchScope</c>.</summary>
public abstract class AdmSearchCmdlet : AdmReadCmdlet
{
    /// <summary>The container to search in (a distinguished name); the domain by default.</summary>
    [Parameter]
    [ArgumentCompleter(typeof(AdmContainerCompleter))]
    public string? SearchBase { get; set; }

    /// <summary>How deep to search below <c>-SearchBase</c>: Base, OneLevel or Subtree (the default).</summary>
    [Parameter]
    [Alias("Scope")]
    public SearchScope SearchScope { get; set; } = SearchScope.Subtree;

    /// <summary>The validated search base, or the domain; ends the command with an error for a text that is no distinguished name.</summary>
    private protected string ResolveBase(IAdmWindowContext context)
    {
        if (SearchBase is null)
        {
            return context.Reader.Info.DefaultNamingContext;
        }

        if (!DistinguishedName.TryParse(SearchBase, out var parsed) || parsed.IsRoot)
        {
            ThrowTerminatingError(AdmErrors.InvalidArgument(Text(AdmText.Keys.SearchBaseInvalid, SearchBase), "AdmInvalidSearchBase", SearchBase));
        }

        return SearchBase;
    }

    /// <summary>
    /// Reads the objects named by <paramref name="identities"/> (a DN, an <c>objectGUID</c>, a SID or an account name): an object
    /// that does not exist, or is not of <paramref name="kind"/>, is a non-terminating error that names it.
    /// </summary>
    private protected void ReadIdentities(IAdmWindowContext context, IEnumerable<string?> identities, ObjectKind kind, AdmProjection projection)
    {
        // A distinguished name is read where it is and ignores -SearchBase, but a base that is no distinguished name is an error all the
        // same, before anything is read (ps-commands report note: beside DN identities it was never checked).
        if (SearchBase is not null)
        {
            ResolveBase(context);
        }

        foreach (var text in identities)
        {
            if (StopToken.IsCancellationRequested)
            {
                throw new PipelineStoppedException();
            }

            if (ResultSetFull)
            {
                // The command returned what -ResultSetSize allows: the rest is not read, so it is not "not found" either.
                return;
            }

            var identity = AdmIdentity.Parse(text);
            if (identity is null)
            {
                WriteError(AdmErrors.InvalidIdentity(UiCulture));
                continue;
            }

            var searchBase = identity.Kind == AdmIdentityKind.DistinguishedName ? identity.Value : ResolveBase(context);
            var search = AdmSearchPlan.ForIdentity(context.Reader, identity, kind, projection.Request, SearchBase, SearchScope);

            AdmReadResult read;
            try
            {
                read = WriteSearch(context, search, projection, identity.Text, missingBaseIsAnError: false);
            }
            catch (DirectoryException error) when (error.Kind == DirectoryErrorKind.NoSuchObject)
            {
                read = new AdmReadResult(0, Failed: false);
            }

            // A read the directory failed was reported as its error: the object may well exist.
            if (read.Written == 0 && !read.Failed && !StopToken.IsCancellationRequested)
            {
                WriteError(AdmErrors.NotFound(UiCulture, identity.Text, kind, identity.Kind == AdmIdentityKind.DistinguishedName ? null : searchBase));
            }
        }
    }
}
