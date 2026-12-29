using AdMng.Core.Delegation;
using AdMng.Core.Model;
using AdMng.Core.Security;
using AdMng.Presentation.Computers;
using AdMng.Presentation.Icons;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Delegation;

/// <summary>A task of the Delegate Control wizard with its check box.</summary>
public sealed partial class DelegationTaskChoice : ObservableObject
{
    private readonly Action _changed;

    internal DelegationTaskChoice(DelegationTask task, ILocalizer localizer, Action changed)
    {
        Task = task;
        _changed = changed;
        Text = DelegationText.TaskName(localizer, task);
    }

    public DelegationTask Task { get; }

    [ObservableProperty]
    public partial string Text { get; private set; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    internal void RefreshTexts(ILocalizer localizer) => Text = DelegationText.TaskName(localizer, Task);

    partial void OnIsSelectedChanged(bool value) => _changed();

    public override string ToString() => $"{nameof(DelegationTaskChoice)} ({Task})";
}

/// <summary>
/// A principal chosen in the Delegate Control wizard, with why it needs care. It holds directory values: memory only, and
/// <see cref="ToString"/> shows none.
/// </summary>
public sealed partial class DelegationPrincipalRow : ObservableObject
{
    internal DelegationPrincipalRow(DelegationPrincipal principal, ILocalizer localizer)
    {
        Principal = principal;
        Icon = ObjectIcons.For(principal.Kind, disabled: false, locked: false, securityGroup: !principal.IsDistributionGroup);
        RefreshTexts(localizer);
    }

    /// <summary>The principal as read.</summary>
    internal DelegationPrincipal Principal { get; }

    public string DistinguishedName => Principal.DistinguishedName;

    /// <summary>The object's name.</summary>
    public string Name => Principal.Name;

    /// <summary><c>DOMAIN\account</c>, or empty.</summary>
    public string Account => Principal.TrusteeName ?? string.Empty;

    public ObjectKind Kind => Principal.Kind;

    public ObjectIcon Icon { get; }

    /// <summary>"User", "Group"; empty for a principal that is gone.</summary>
    [ObservableProperty]
    public partial string KindText { get; private set; } = string.Empty;

    /// <summary>Why it needs care or cannot get rights; empty when nothing is wrong.</summary>
    [ObservableProperty]
    public partial string Note { get; private set; } = string.Empty;

    public bool HasNote => Note.Length > 0;

    /// <summary>Entries can be written for it: found, with a SID, not a distribution group.</summary>
    public bool CanReceive => Principal is { Found: true, Sid: not null, IsDistributionGroup: false };

    internal void RefreshTexts(ILocalizer localizer)
    {
        KindText = Principal.Found ? localizer.ObjectKindName(Kind) : string.Empty;
        var notes = new List<string>();
        if (!Principal.Found)
        {
            notes.Add(localizer[L.Delegation.PrincipalNotFound]);
        }
        else if (Principal.Sid is null)
        {
            notes.Add(localizer[L.Delegation.PrincipalNoSid]);
        }
        else if (Principal.IsDistributionGroup)
        {
            notes.Add(localizer[L.Delegation.PrincipalDistribution]);
        }
        else
        {
            if (Principal.IsAccount)
            {
                notes.Add(localizer[L.Delegation.PrincipalAccount]);
            }

            if (Principal.IsTier0)
            {
                notes.Add(localizer[L.Delegation.PrincipalTier0]);
            }

            if (Principal.IsBroad)
            {
                notes.Add(localizer[L.Delegation.PrincipalBroad]);
            }

            if (!Principal.Tier0Checked)
            {
                notes.Add(localizer[L.Delegation.PrincipalNotChecked]);
            }
        }

        Note = string.Join(" ", notes);
        OnPropertyChanged(nameof(HasNote));
    }

    /// <summary>The type name only.</summary>
    public override string ToString() => nameof(DelegationPrincipalRow);
}

/// <summary>
/// One entry the chosen tasks would write for a principal (the list of section 7 of docs/dev/p6-delegation.md): the plan can
/// write fewer, leaving out what is already there. It holds directory values: memory only, and <see cref="ToString"/> shows
/// none.
/// </summary>
public sealed class DelegationPlannedEntryRow
{
    internal DelegationPlannedEntryRow(AceSpec ace, ILocalizer localizer, Core.Schema.ISchemaCatalog schema)
    {
        Ace = ace;
        Principal = AceText.Trustee(ace, localizer);
        AccessText = localizer[L.SecurityView.Allow];
        Rights = AceText.Rights(ace, localizer, (type, use) => use switch
        {
            AceObjectTypeUse.ChildClass => DelegationText.ClassName(localizer, type),
            AceObjectTypeUse.Property => DelegationText.AttributeName(localizer, type, schema),
            _ => null,
        });
        AppliesTo = DelegationText.AppliesTo(localizer, ace);
        AccessibleName = string.Join(", ", Principal, AccessText, Rights, AppliesTo);
    }

    /// <summary>The entry as it would be written.</summary>
    internal AceSpec Ace { get; }

    /// <summary><c>DOMAIN\account</c>.</summary>
    public string Principal { get; }

    /// <summary>"Allow": the tasks only allow.</summary>
    public string AccessText { get; }

    public string Rights { get; }

    public string AppliesTo { get; }

    /// <summary>The entry in one sentence, for a screen reader.</summary>
    public string AccessibleName { get; }

    /// <summary>The type name only.</summary>
    public override string ToString() => nameof(DelegationPlannedEntryRow);
}
