namespace AdMng.Presentation.SecurityView;

/// <summary>Which entries the list shows by their kind.</summary>
public enum SecurityAccessFilter
{
    All,
    Allow,
    Deny,
}

/// <summary>A choice of the allow or deny filter.</summary>
public sealed record SecurityAccessChoice(SecurityAccessFilter Value, string Text);

/// <summary>
/// A choice of the principal filter (null SID: all of them). It holds a directory name: memory only, and
/// <see cref="ToString"/> shows none.
/// </summary>
public sealed record SecurityPrincipalChoice(string? Sid, string Name)
{
    /// <summary>The type name only.</summary>
    public override string ToString() => nameof(SecurityPrincipalChoice);
}

/// <summary>
/// Something the page says about what it shows. A warning can hold the reason of a failed read: memory only, and
/// <see cref="ToString"/> shows none.
/// </summary>
public sealed record SecurityNoteViewModel(string Text, bool IsWarning)
{
    /// <summary>The kind only.</summary>
    public override string ToString() => $"{nameof(SecurityNoteViewModel)} ({(IsWarning ? "warning" : "note")})";
}

/// <summary>The state of one managed setting (localized names of the setting, its state and why), as the check boxes show it.</summary>
public sealed record SecuritySettingViewModel(string Name, string State, string? Reason);
