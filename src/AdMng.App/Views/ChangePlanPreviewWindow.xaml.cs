using System.Windows;
using System.Windows.Controls;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.Presentation.Changes;

namespace AdMng.App.Views;

/// <summary>
/// The change plan preview (modal): every GPO operation is previewed and executed here (design note
/// docs/dev/k-computers-and-gpo.md 3.3). Its body is <see cref="ChangePlanPreviewBody"/>, which selects the results tab
/// after an execution.
/// </summary>
public partial class ChangePlanPreviewWindow : Window, IDialogResultWindow
{
    private readonly WindowViewModelHost _host;

    public ChangePlanPreviewWindow(ChangePlanPreviewViewModel viewModel)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = viewModel;
        InitializeComponent();
        UiLanguage.ApplyTo(this);
        _host = WindowViewModelHost.Attach(this, viewModel);
    }

    public ChangePlanPreviewViewModel ViewModel { get; }

    public bool? Result => _host.Result;

    // The parts of the body (tests).
    internal ItemsControl NotesList => Body.NotesList;

    internal ContentControl RollbackNote => Body.RollbackNote;

    internal TextBlock RollbackNoteText => Body.RollbackNoteText;

    internal TabControl PreviewTabs => Body.PreviewTabs;

    internal TabItem ChangesTab => Body.ChangesTab;

    internal TabItem PowerShellTab => Body.PowerShellTab;

    internal TabItem ResultsTab => Body.ResultsTab;

    internal Expander SettingChangesExpander => Body.SettingChangesExpander;

    internal ListView SettingChangesList => Body.SettingChangesList;

    internal ListView RowsList => Body.RowsList;

    internal TextBlock DiffHeaderText => Body.DiffHeaderText;

    internal ListBox DiffList => Body.DiffList;

    internal TextBox PowerShellBox => Body.PowerShellBox;

    internal ListView ResultsList => Body.ResultsList;

    internal ContentControl PasswordsNote => Body.PasswordsNote;

    internal TabItem PasswordsTab => Body.PasswordsTab;

    internal Button ExportPasswordsButton => Body.ExportPasswordsButton;

    internal ListView PasswordsList => Body.PasswordsList;
}
