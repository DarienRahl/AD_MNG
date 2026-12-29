using AdMng.Presentation.Comparison;
using AdMng.Presentation.Localization;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.Presentation.Shell;

/// <summary>
/// "Compare…" on two selected objects and "Compare OUs…" (design note docs/dev/p4-compare.md 4): read only; the windows are
/// opened by the launcher of the connection.
/// </summary>
public sealed partial class ShellViewModel
{
    private IRelayCommand[] ComparisonStateCommands => [CompareTwoCommand, CompareOusCommand];

    /// <summary>
    /// "Compare…": two users, groups, computers or contacts of this connection (the kinds may differ); A is the first in the
    /// order of the list.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanCompareTwo))]
    private Task CompareTwoAsync() => _comparison is { } comparison && CompareTwoBlockedReason() is null && OrderedSelection() is [var a, var b]
        ? comparison.ComparePairAsync(a.Dn, b.Dn)
        : Task.CompletedTask;

    private bool CanCompareTwo() => _comparison is not null && CompareTwoBlockedReason() is null;

    /// <summary>Why the comparison of two objects cannot start (the selection), or null when it can.</summary>
    private string? CompareTwoBlockedReason() =>
        IsConnected && CurrentSelection is [var a, var b] && SelectedRowsStillLoading() == 0
        && ObjectMatcher.CanCompare(a.Kind) && ObjectMatcher.CanCompare(b.Kind)
            ? null
            : Localizer[L.Comparison.DisabledSelectTwo];

    /// <summary>
    /// "Compare OUs…": the window with OU A taken from <paramref name="containerDn"/> (the tree's context menu), else from
    /// the one container selected, else from the container shown; B is chosen in the window.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanCompareOus))]
    private Task CompareOusAsync(string? containerDn)
    {
        if (_comparison is not { } comparison || !IsConnected)
        {
            return Task.CompletedTask;
        }

        var baseDn = containerDn
            ?? (CurrentSelection is [{ IsContainer: true } row] && SelectedRowsStillLoading() == 0 ? row.Dn : ShownContainerDn);
        return comparison.CompareOusAsync(baseDn);
    }

    private bool CanCompareOus(string? containerDn) => _comparison is not null && IsConnected;

    private IEnumerable<CommandDescriptor> ComparisonCommandDescriptors()
    {
        const string obj = L.CommandCategories.Object;
        yield return new("object.compareTwo", L.Comparison.CompareTwoPaletteCommand, obj, string.Empty, CompareTwoCommand)
        {
            MenuTitleKey = L.Comparison.CompareTwoCommand,
            DisabledReason = _ => CompareTwoBlockedReason(),
        };
        yield return new("object.compareOus", L.Comparison.CompareOusPaletteCommand, obj, string.Empty, CompareOusCommand)
        {
            MenuTitleKey = L.Comparison.CompareOusCommand,
        };
    }
}
