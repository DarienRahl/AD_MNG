using AdMng.Core.Directory;

namespace AdMng.Core.Batch.Copying;

/// <summary>Reads the template of <em>copy user</em> (docs/dev/p3-copy-user.md 4): memory only, reads only, on the window's DC.</summary>
public interface IUserCopyReader
{
    /// <summary>
    /// The template at <paramref name="templateDn"/>. An account that cannot be copied (absent, not a user, schema not
    /// loaded) is a template with an error issue (<see cref="UserCopyTemplate.CanCopy"/>), not an exception. Secret and
    /// confidential attributes are never requested.
    /// </summary>
    /// <exception cref="DirectoryException">A read failed.</exception>
    Task<UserCopyTemplate> ReadAsync(IDirectoryReader reader, string templateDn, CancellationToken cancellationToken);
}
