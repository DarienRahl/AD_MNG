using AdMng.Watchdog.Contracts.Configuration;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AdMng.Presentation.Watchdog;

/// <summary>
/// "Nazwa w powiadomieniach" on the Channels and SMTP sub-tab (docs/dev/rename-sternik-ad.md, RN-U5): the instance name
/// (<see cref="GeneralSettings.InstanceName"/> – the Status sub-tab, Teams previews and cards, test messages, the
/// webhook's <c>instance</c>) and the subject prefix (<see cref="NotificationSettings.SubjectPrefix"/> – the start of every
/// e-mail subject). A configuration saved before 0.18.0 keeps "AD Watchdog" and "[AD Watchdog]" until an administrator
/// changes them here (RN-D10), once the mail rules that match the prefix are ready. Each field writes only its own value,
/// without surrounding spaces, so opening the card or editing one field never rewrites the other. The service checks the
/// values (an empty instance name is <c>general.instanceName</c> <c>required</c>); its issues are shown under the fields.
/// </summary>
public sealed partial class WatchdogNotificationNamesViewModel : ObservableObject
{
    public const string InstanceNamePath = "general.instanceName";
    public const string SubjectPrefixPath = "notifications.subjectPrefix";

    private readonly WatchdogConfigSession _session;
    private readonly bool _loading;

    public WatchdogNotificationNamesViewModel(WatchdogConfigSession session)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _loading = true;
        InstanceName = session.Working?.General?.InstanceName ?? string.Empty;
        SubjectPrefix = session.Working?.Notifications?.SubjectPrefix ?? string.Empty;
        _loading = false;
        RefreshErrors();
    }

    public bool CanEdit => _session.CanEdit;

    /// <summary>The installation's name in notifications and on the Status sub-tab.</summary>
    [ObservableProperty]
    public partial string InstanceName { get; set; }

    /// <summary>The start of every e-mail subject ("[AD Watchdog]" in a configuration saved before 0.18.0).</summary>
    [ObservableProperty]
    public partial string SubjectPrefix { get; set; }

    /// <summary>The service's issue of the instance name (e.g. "This field is required."), or null.</summary>
    [ObservableProperty]
    public partial string? InstanceNameError { get; private set; }

    /// <summary>The service's issue of the subject prefix, or null.</summary>
    [ObservableProperty]
    public partial string? SubjectPrefixError { get; private set; }

    /// <summary>Shows the service's issues of the two values.</summary>
    public void RefreshErrors()
    {
        InstanceNameError = IssueOf(InstanceNamePath);
        SubjectPrefixError = IssueOf(SubjectPrefixPath);
    }

    partial void OnInstanceNameChanged(string value)
    {
        if (CanCommit())
        {
            var name = value.Trim();
            _session.Update(c => c with { General = (c.General ?? new GeneralSettings()) with { InstanceName = name } });
        }
    }

    partial void OnSubjectPrefixChanged(string value)
    {
        if (CanCommit())
        {
            var prefix = value.Trim();
            _session.Update(c => c with { Notifications = (c.Notifications ?? new NotificationSettings()) with { SubjectPrefix = prefix } });
        }
    }

    private bool CanCommit() => !_loading && CanEdit;

    private string? IssueOf(string path) =>
        _session.IssuesFor(path).Where(i => string.Equals(i.Issue.Path, path, StringComparison.OrdinalIgnoreCase)).Select(i => i.Text).FirstOrDefault();
}
