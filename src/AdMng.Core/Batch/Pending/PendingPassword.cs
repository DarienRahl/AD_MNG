using System.Runtime.InteropServices;
using System.Security;
using AdMng.Core.Security;

namespace AdMng.Core.Batch.Pending;

/// <summary>
/// A password of the pending change plan (docs/dev/r2b-powershell-create.md 4): one the operator typed, kept as a read-only
/// copy of the <see cref="SecureString"/>, or one the plan generates each time it is made. Memory only and thread-safe
/// (CLAUDE.md rule 2): <see cref="Dispose"/> clears a typed password, and the pending set disposes the passwords that leave it.
/// Nothing of it is printed: <see cref="ToString"/> says only whether it is typed or generated.
/// </summary>
public sealed class PendingPassword : IDisposable
{
    private readonly Lock _gate = new();
    private SecureString? _typed;

    private PendingPassword(SecureString? typed, int length)
    {
        _typed = typed;
        Length = length;
    }

    /// <summary>The plan generates the password when it is made.</summary>
    public bool IsGenerated => Length > 0;

    /// <summary>The length of a generated password; 0 for a typed one (its length is not told).</summary>
    public int Length { get; }

    /// <summary>A password the operator typed: a read-only copy, so the caller's object may be disposed afterwards.</summary>
    /// <exception cref="ArgumentException">The password is empty.</exception>
    public static PendingPassword Typed(SecureString password)
    {
        ArgumentNullException.ThrowIfNull(password);
        if (password.Length == 0)
        {
            throw new ArgumentException("The password is empty.", nameof(password));
        }

        var copy = password.Copy();
        copy.MakeReadOnly();
        return new PendingPassword(copy, 0);
    }

    /// <summary>A password of <paramref name="length"/> characters that the plan generates, one for each use.</summary>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Length outside <see cref="PasswordGenerator.MinimumLength"/>..<see cref="PasswordGenerator.MaximumLength"/>.
    /// </exception>
    public static PendingPassword Generated(int length = PasswordGenerator.DefaultLength)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(length, PasswordGenerator.MinimumLength);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, PasswordGenerator.MaximumLength);
        return new PendingPassword(null, length);
    }

    /// <summary>
    /// The clear text of a typed password, for the step of a plan that is made now. Null for a generated password and once the
    /// password was disposed (discarded). The caller must not keep it longer than the plan.
    /// </summary>
    public string? Reveal()
    {
        lock (_gate)
        {
            if (_typed is null)
            {
                return null;
            }

            var pointer = Marshal.SecureStringToGlobalAllocUnicode(_typed);
            try
            {
                return Marshal.PtrToStringUni(pointer, _typed.Length);
            }
            finally
            {
                Marshal.ZeroFreeGlobalAllocUnicode(pointer);
            }
        }
    }

    /// <summary>Clears a typed password; a generated one holds nothing.</summary>
    public void Dispose() => Discard();

    /// <summary>Clears a typed password and says whether there was one to clear.</summary>
    internal bool Discard()
    {
        lock (_gate)
        {
            if (_typed is null)
            {
                return false;
            }

            _typed.Dispose();
            _typed = null;
            return true;
        }
    }

    /// <summary>Typed or generated, nothing else: no length, no character.</summary>
    public override string ToString() => IsGenerated ? "generated password" : "typed password";
}
