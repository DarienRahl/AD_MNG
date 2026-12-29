using System.Collections.Specialized;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.Presentation.Changes;
using AdMng.Presentation.PowerShell;

namespace AdMng.App.PowerShell;

/// <summary>
/// The PowerShell window of a connection (<see cref="PowerShellWindowViewModel"/>; track R, stages R1 and R2a): the scrollback, the
/// pending change plan, the line editor and the buttons. It owns one thing the view model cannot: the width of the output in characters (the engine formats tables for it)
/// and the follow of the end of the scrollback while the operator has not scrolled up. The window is closed with its connection
/// window; the runspace is disposed with the view model.
/// </summary>
public partial class PowerShellWindow : Window, IDialogResultWindow
{
    private readonly WindowViewModelLifecycle _lifecycle;
    private bool _following = true;
    private bool _scrollPending;
    private double _characterWidth;

    public PowerShellWindow(PowerShellWindowViewModel viewModel)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        InitializeComponent();
        UiLanguage.ApplyTo(this);
        DataContext = viewModel;
        _lifecycle = new WindowViewModelLifecycle(this, viewModel);
        ((INotifyCollectionChanged)viewModel.Output.Lines).CollectionChanged += OnLinesChanged;
        OutputList.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(OnOutputScrolled));
        OutputList.SizeChanged += (_, _) => TellTheWidth();
        PreviewKeyDown += OnPreviewKeyDown;
        viewModel.PropertyChanged += (_, e) =>
        {
            // A question of the command was asked, or answered: the keyboard goes to the editor either way.
            if (e.PropertyName is nameof(PowerShellWindowViewModel.PendingPrompt) or nameof(PowerShellWindowViewModel.IsReady))
            {
                Dispatcher.InvokeAsync(Editor.FocusInput, System.Windows.Threading.DispatcherPriority.Input);
            }
        };
        Loaded += (_, _) =>
        {
            TellTheWidth();
            Editor.FocusInput();
        };
        Closed += (_, _) => ((INotifyCollectionChanged)viewModel.Output.Lines).CollectionChanged -= OnLinesChanged;
    }

    public PowerShellWindowViewModel ViewModel { get; }

    public bool? Result => _lifecycle.Result;

    /// <summary>Completes when the view model finished starting the engine (it never throws).</summary>
    public Task Initialization => _lifecycle.Initialization;

    internal PowerShellEditor EditorControl => Editor;

    internal ListBox Output => OutputList;

    internal ListView Plan => PlanList;

    /// <summary>How many scroll requests the window queued (a test checks that a burst of changes queues one).</summary>
    internal int ScrollRequests { get; private set; }

    // ---- The scrollback ----------------------------------------------------------------------------------------------

    /// <summary>The columns the output has: the engine formats tables for this width (the glyph column, the padding and a scroll bar are not text).</summary>
    private void TellTheWidth()
    {
        if (_characterWidth <= 0)
        {
            var sample = new FormattedText(
                "0000000000",
                CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                new Typeface((FontFamily)FindResource("Ad.Font.Mono"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
                (double)FindResource("Ad.FontSize.Body"),
                Brushes.Black,
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
            _characterWidth = sample.WidthIncludingTrailingWhitespace / 10;
        }

        if (_characterWidth > 0 && OutputList.ActualWidth > 0)
        {
            var text = OutputList.ActualWidth - 16 - 20 - 20; // the padding of a line, the glyph column, the scroll bar
            ViewModel.SetOutputWidth((int)Math.Floor(text / _characterWidth));
        }
    }

    private void OnLinesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (!_following || _scrollPending)
        {
            return;
        }

        // One request at a time, after the layout: the new lines have a place by then (audit W-03: one queued closure per change made a
        // flood queue a scroll per line). The list may be empty by then - Ctrl+L, or Clear-Host at the end of a command - so the last item
        // is looked up when the request runs (audit W-05: Items[^1] of an empty list threw on the UI thread).
        _scrollPending = true;
        ScrollRequests++;
        Dispatcher.InvokeAsync(
            () =>
            {
                _scrollPending = false;
                var count = OutputList.Items.Count;
                if (_following && count > 0)
                {
                    OutputList.ScrollIntoView(OutputList.Items[count - 1]);
                }
            },
            System.Windows.Threading.DispatcherPriority.Background);
    }

    private void OnOutputScrolled(object sender, ScrollChangedEventArgs e)
    {
        // The operator at the end of the list follows it; one who scrolled up is left where he is.
        if (e.ExtentHeightChange == 0 && e.ViewportHeightChange == 0)
        {
            _following = e.VerticalOffset + e.ViewportHeight >= e.ExtentHeight - 0.5;
        }
    }

    // ---- Keys and the menu of the output ----------------------------------------------------------------------------------

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (PlanList.IsKeyboardFocusWithin)
        {
            // Enter opens the selected object, Esc goes back to the command line, as in the output.
            if (e.Key is Key.Enter or Key.Return && Keyboard.Modifiers == ModifierKeys.None && OpenPlanItem())
            {
                e.Handled = true;
            }
            else if (e.Key is Key.Escape)
            {
                Editor.FocusInput();
                e.Handled = true;
            }

            return;
        }

        if (!OutputList.IsKeyboardFocusWithin)
        {
            return;
        }

        var control = Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        if (e.Key == Key.C && control)
        {
            // Ctrl+C copies the selected lines; with nothing selected it stops the command, as at a console.
            if (OutputList.SelectedItems.Count > 0)
            {
                CopySelectedLines();
            }
            else
            {
                ViewModel.StopCommand.Execute(null);
            }

            e.Handled = true;
        }
        else if (e.Key is Key.Enter or Key.Return && Keyboard.Modifiers == ModifierKeys.None)
        {
            // Enter on a line with a distinguished name opens the first of them (a link is no tab stop).
            if (OutputList.SelectedItem is PowerShellOutputLine line && line.Runs.FirstOrDefault(run => run.IsLink).DistinguishedName is { } name)
            {
                ViewModel.OpenObjectCommand.Execute(name);
                e.Handled = true;
            }
        }
        else if (e.Key is Key.Escape)
        {
            Editor.FocusInput();
            e.Handled = true;
        }
    }

    /// <summary>
    /// Opens the properties of the object selected in the pending plan; false when none is selected. A new object is not in
    /// the directory yet (<see cref="PendingPlanItem.IsNew"/>): there is nothing to open, and the key or the double click is
    /// taken all the same, so that it does nothing.
    /// </summary>
    private bool OpenPlanItem()
    {
        if (PlanList.SelectedItem is not PendingPlanItem item)
        {
            return false;
        }

        if (!item.IsNew)
        {
            ViewModel.OpenObjectCommand.Execute(item.DistinguishedName);
        }

        return true;
    }

    private void OnPlanItemDoubleClick(object sender, MouseButtonEventArgs e) => e.Handled = OpenPlanItem();

    /// <summary><i>Open in the program</i> is for an object that exists.</summary>
    private void OnPlanSelectionChanged(object sender, SelectionChangedEventArgs e) =>
        PlanOpenMenu.IsEnabled = PlanList.SelectedItem is not PendingPlanItem { IsNew: true };

    private void OnPlanOpenClick(object sender, RoutedEventArgs e) => OpenPlanItem();

    private void OnPlanCopyDnClick(object sender, RoutedEventArgs e)
    {
        if (PlanList.SelectedItem is PendingPlanItem item)
        {
            ViewModel.CopyDistinguishedNameCommand.Execute(item.DistinguishedName);
        }
    }

    private void CopySelectedLines() =>
        ViewModel.CopyLines(OutputList.SelectedItems.OfType<PowerShellOutputLine>().OrderBy(line => OutputList.Items.IndexOf(line)));

    private void OnCopyLinesClick(object sender, RoutedEventArgs e) => CopySelectedLines();

    private void OnSelectAllClick(object sender, RoutedEventArgs e) => OutputList.SelectAll();
}
