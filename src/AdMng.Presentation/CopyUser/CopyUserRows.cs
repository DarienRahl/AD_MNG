using AdMng.Core.Batch;
using AdMng.Core.Batch.Copying;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.CopyUser;

// The rows of the "copy user" window (docs/dev/p3-copy-user.md 7). They hold directory values of the template and of the new
// account in memory only (rule 1); every ToString prints flags only.

/// <summary>A finding of the template or of the account to create, translated.</summary>
/// <param name="Severity">Error blocks <em>Next</em>.</param>
/// <param name="Text">The localized sentence.</param>
public sealed record CopyUserMessage(IssueSeverity Severity, string Text)
{
    public override string ToString() => $"Copy message ({Severity})";
}

/// <summary>One copied attribute of the template: what it holds, what the new account gets and whether it is copied.</summary>
public sealed partial class CopyAttributeViewModel : ObservableObject
{
    private readonly Action _changed;

    internal CopyAttributeViewModel(UserCopyAttribute source, Action changed)
    {
        Source = source;
        _changed = changed;
    }

    /// <summary>The LDAP display name.</summary>
    public string Attribute => Source.Attribute;

    /// <summary>The template's values as they are.</summary>
    internal UserCopyAttribute Source { get; }

    /// <summary>The localized name of the attribute.</summary>
    [ObservableProperty]
    public partial string Label { get; internal set; } = string.Empty;

    /// <summary>What the template holds, as shown.</summary>
    [ObservableProperty]
    public partial string TemplateValue { get; internal set; } = string.Empty;

    /// <summary>What the new account gets (paths with its logon name, a rule's value); empty until the account is computed.</summary>
    [ObservableProperty]
    public partial string NewValue { get; internal set; } = string.Empty;

    /// <summary>A warning about this attribute (a folder that is the template's), or null.</summary>
    [ObservableProperty]
    public partial string? Note { get; internal set; }

    /// <summary>The attribute is copied (on by default).</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; } = true;

    partial void OnIsSelectedChanged(bool value) => _changed();

    public override string ToString() => $"Copy attribute {Attribute} (selected={IsSelected})";
}

/// <summary>A group of the template: a membership or the primary group.</summary>
public sealed partial class CopyGroupViewModel : ObservableObject
{
    // Null until the row is set up: the first state is not a change.
    private readonly Action? _changed;

    internal CopyGroupViewModel(UserCopyGroup group, string path, Action changed)
    {
        Group = group;
        Path = path;
        CanSelect = !group.IsDomainUsers;

        // Domain Users is the primary group of every new account: it is a member either way.
        IsSelected = group.IsDomainUsers || group.SelectedByDefault;
        _changed = changed;
    }

    internal UserCopyGroup Group { get; }

    public string DistinguishedName => Group.DistinguishedName;

    public string Name => Group.Name;

    /// <summary>The container of the group ("contoso.test/Firma/Grupy").</summary>
    public string Path { get; }

    public bool IsPrivileged => Group.IsPrivileged;

    /// <summary>The template's primary group: checked, it becomes the new account's primary group.</summary>
    public bool IsPrimary => Group.IsPrimary;

    /// <summary>False for Domain Users as the primary group: nothing to choose.</summary>
    public bool CanSelect { get; }

    /// <summary>What happens to this group (primary group, privileged), or null.</summary>
    [ObservableProperty]
    public partial string? Note { get; internal set; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    partial void OnIsSelectedChanged(bool value) => _changed?.Invoke();

    public override string ToString() => $"Copy group row (selected={IsSelected}, primary={IsPrimary}, privileged={IsPrivileged})";
}

/// <summary>An attribute the schema marks and the template holds, but that is not copied, and why.</summary>
public sealed partial class CopySkippedViewModel : ObservableObject
{
    internal CopySkippedViewModel(UserCopySkipped skipped) => Skipped = skipped;

    internal UserCopySkipped Skipped { get; }

    public string Attribute => Skipped.Attribute;

    /// <summary>The localized name of the attribute.</summary>
    [ObservableProperty]
    public partial string Label { get; internal set; } = string.Empty;

    /// <summary>Why it is not copied.</summary>
    [ObservableProperty]
    public partial string Reason { get; internal set; } = string.Empty;

    public override string ToString() => $"Copy skipped {Attribute}: {Skipped.Reason}";
}
