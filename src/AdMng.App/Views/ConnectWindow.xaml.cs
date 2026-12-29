using System.Windows;
using AdMng.App.Infrastructure;
using AdMng.App.Services;
using AdMng.Presentation.Connection;
using AdMng.Presentation.Infrastructure;

namespace AdMng.App.Views;

/// <summary>
/// Sign-in window (domain, domain controller, credentials, channel security, profiles). The password is handed to the
/// view model through <see cref="PasswordBoxInput"/> only when connecting and the box is cleared afterwards.
/// </summary>
public partial class ConnectWindow : Window
{
    /// <remarks><c>connection</c>: the connection window this dialog connects (null in hosts without connection windows).</remarks>
    public ConnectWindow(ConnectViewModel viewModel, Presentation.Connections.ConnectionContext? connection = null)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        Connections.ConnectionChrome.SetConnectionId(this, connection?.Id);
        InitializeComponent();
        UiLanguage.ApplyTo(this);
        DataContext = viewModel;
        viewModel.PasswordInput = new PasswordBoxInput(PasswordBox);
        viewModel.Connected += OnConnected;
        Loaded += OnLoaded;
    }

    /// <summary>Raised after a successful connection (the navigator then opens the main window).</summary>
    public event EventHandler? Connected;

    public ConnectViewModel ViewModel { get; }

    /// <summary>
    /// The first Connect window at program start, Shift not held (settings renewal N1, docs/dev/v5-settings.md D16): when it
    /// is shown it connects at once if the settings ask for it and the last connection uses the Windows account
    /// (<see cref="ConnectViewModel.ConnectAtStartAsync"/>); a failure leaves it open with its status line. Set before the
    /// window is shown; every other Connect window - a new window, after Disconnect, the smoke test - leaves it false.
    /// </summary>
    public bool ConnectsAtOnce { get; set; }

    protected override void OnClosed(EventArgs e)
    {
        ViewModel.Connected -= OnConnected;

        // A connect still running when the window closes is abandoned (its session would have no window).
        if (ViewModel.ConnectCommand.IsRunning)
        {
            ViewModel.ConnectCancelCommand.Execute(null);
        }

        ViewModel.PasswordInput = null;
        PasswordBox.Clear();
        base.OnClosed(e);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        var connectAtOnce = ConnectsAtOnce;
        ConnectsAtOnce = false;
        ViewModel.Initialize();

        // Start where typing is needed: the domain if empty, else the password / user name for explicit credentials.
        if (string.IsNullOrWhiteSpace(ViewModel.Domain))
        {
            DomainBox.Focus();
        }
        else if (ViewModel.RequiresCredentials && string.IsNullOrWhiteSpace(ViewModel.UserName))
        {
            UserNameBox.Focus();
        }
        else if (ViewModel.RequiresCredentials)
        {
            PasswordBox.Focus();
        }
        else
        {
            ConnectButton.Focus();
        }

        // Last, after the focus: the window's own Connect, so its status line, Stop and a failure are those of a Connect pressed
        // by the operator; a success closes the window (the navigator opens the main window), possibly before this returns.
        if (connectAtOnce)
        {
            ViewModel.ConnectAtStartAsync().Forget();
        }
    }

    private void OnConnected(object? sender, EventArgs e) => Connected?.Invoke(this, EventArgs.Empty);
}
