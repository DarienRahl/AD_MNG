using System.Windows.Controls;
using System.Windows.Input;
using AdMng.App.Behaviors;
using AdMng.App.Localization;
using AdMng.Core.Model;
using AdMng.Presentation.GroupPolicy;
using AdMng.Presentation.Infrastructure;
using AdMng.Presentation.Lists;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using AdMng.Presentation.Services;
using AdMng.Presentation.Shell;
using AdMng.Presentation.Views;
using CommunityToolkit.Mvvm.Input;

namespace AdMng.App.Views;

/// <summary>Context menu of a navigation tree node, built when it opens (the actions depend on the node type).</summary>
internal static class TreeMenu
{
    public static IReadOnlyList<Control> Create(TreeNodeViewModel node, ShellViewModel shell, ViewLibrary views, IDialogService dialogs)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(shell);
        var items = new List<Control>();
        switch (node)
        {
            case ContainerNodeViewModel container:
                items.Add(Item(L.Commands.OpenInNewTab, new AsyncRelayCommand(() =>
                    shell.OpenLocationInNewTabAsync(ListLocation.ForContainer(container.Dn, container.Name, container.Icon)))));
                items.Add(Item(L.Commands.Refresh, container.RefreshCommand));
                if (container is { Kind: ObjectKind.Domain, IsPinnedEntry: false })
                {
                    // As in ADUC: the domain root offers "Change Domain Controller...".
                    items.Add(CommandItem("session.changeDc", shell));
                }

                items.Add(new Separator());
                items.Add(NewMenu(shell, container));
                items.Add(Item(L.Extraction.Command, shell.ExtractValuesCommand, container.Dn));
                items.Add(Item(L.Reports.Containers.Command, shell.ShowContainerCountsCommand, container.Dn));
                items.Add(Item(L.MailAddresses.Command, shell.ShowMailAddressesCommand, container.Dn));
                items.Add(Item(L.Wizards.UpnCommand, shell.ChangeUpnSuffixCommand, container.Dn));
                items.Add(Item(L.Quarantine.Command, shell.ShowInactiveAccountsCommand, container.Dn));
                AddComparisonItems(items, shell, container);
                AddGroupPolicyItems(items, shell, container);
                AddCertificateItems(items, shell, container);
                AddDelegationItems(items, shell, container);
                AddHelpdeskItems(items, shell, container);
                items.Add(new Separator());
                if (container.IsPinnedEntry)
                {
                    items.Add(Item(L.Commands.UnpinContainer, shell.UnpinContainerCommand, container));
                    items.Add(Item(L.Common.MoveUp, shell.MovePinnedUpCommand, container));
                    items.Add(Item(L.Common.MoveDown, shell.MovePinnedDownCommand, container));
                }
                else
                {
                    var pin = Item(L.Commands.PinContainer, new AsyncRelayCommand(() => views.PinAsync(container.Dn, container.Name)));
                    pin.IsEnabled = !views.IsPinned(container.Dn);
                    items.Add(pin);
                }

                items.Add(new Separator());
                items.Add(Item(L.Commands.Properties, new AsyncRelayCommand(() => dialogs.ShowPropertiesAsync(container.Dn))));
                break;

            case ViewNodeViewModel { SavedView: { } saved } view:
                var isQuery = saved.QueryFolderId is not null;
                items.Add(Item(L.Extraction.Command, shell.ExtractValuesCommand, view));
                items.Add(new Separator());
                items.Add(Item(isQuery ? L.SavedQueries.EditCommand : L.Commands.EditView, shell.EditViewCommand, view));
                items.Add(Item(isQuery ? L.SavedQueries.DeleteCommand : L.Commands.DeleteView, shell.DeleteViewCommand, view));
                items.Add(new Separator());
                items.Add(Item(L.Common.MoveUp, shell.MoveViewUpCommand, view));
                items.Add(Item(L.Common.MoveDown, shell.MoveViewDownCommand, view));
                AddQueryViewItems(items, shell, view);
                break;

            case QueryFolderNodeViewModel queryFolder:
                AddQueryFolderItems(items, shell, queryFolder);
                break;

            case GpoNodeViewModel gpo:
                AddGpoItems(items, gpo);
                break;

            case GroupPolicyObjectsNodeViewModel gpoRoot:
                items.Add(Item(L.GroupPolicy.OpenCommand, shell.OpenGroupPolicyObjectsCommand));
                items.Add(Item(L.GroupPolicy.NewCommand, new AsyncRelayCommand(() => gpoRoot.GroupPolicy.Actions.NewAsync())));
                items.Add(Item(L.GroupPolicy.RestoreCommand, new AsyncRelayCommand(gpoRoot.GroupPolicy.Actions.RestoreAsync)));
                items.Add(Item(L.GpoDiagnostics.Command, shell.OpenGroupPolicyDiagnosticsCommand));
                items.Add(Item(L.GpoSearch.Command, shell.OpenGroupPolicySearchCommand));
                items.Add(Item(L.GpoCleanup.Command, shell.OpenGroupPolicyCleanupCommand));
                items.Add(new Separator());
                items.Add(Item(L.GroupPolicy.RefreshCommand, gpoRoot.RefreshCommand));
                break;

            case WmiFiltersNodeViewModel wmi:
                items.Add(Item(L.GroupPolicy.OpenCommand, shell.OpenWmiFiltersCommand));
                items.Add(Item(L.GroupPolicy.NewCommand, new AsyncRelayCommand(() => wmi.GroupPolicy.Actions.NewWmiFilterAsync())));
                break;

            case SitesNodeViewModel sites:
                items.Add(Item(L.GroupPolicy.RefreshCommand, sites.RefreshCommand));
                break;

            case SiteNodeViewModel site:
                items.Add(Item(L.GroupPolicy.ContainerPoliciesCommand, shell.OpenContainerPoliciesCommand, site.Dn));
                items.Add(Item(L.GroupPolicy.NewLinkedCommand, shell.NewLinkedGpoCommand, site.Dn));
                items.Add(Item(L.GroupPolicy.LinkExistingCommand, shell.LinkExistingGpoCommand, site.Dn));
                break;

            case PkiNodeViewModel pki:
                // P1 (docs/dev/p-certificate-services.md 2.5): the node's page of the Certificates window, and from the root node
                // the four PKI documents.
                var openPki = Item(L.Pki.OpenCommand, new RelayCommand(() => shell.OpenPki(pki.Request)));
                openPki.IsEnabled = shell.CanOpenCertificatesWindow;
                openPki.FontWeight = System.Windows.FontWeights.SemiBold;
                items.Add(openPki);
                if (pki is PublicKeyServicesNodeViewModel)
                {
                    items.Add(new Separator());
                    items.Add(CommandItem("pki.overview", shell));
                    items.Add(CommandItem("pki.templates", shell));
                    items.Add(CommandItem("pki.security", shell));
                    items.Add(CommandItem("pki.readiness", shell));
                }

                break;

            case FolderNodeViewModel folder when ReferenceEquals(folder, shell.Tree.ViewsNode):
                items.Add(CommandItem("view.importViews", shell));
                items.Add(CommandItem("view.exportViews", shell));
                break;
        }

        return items;
    }

    /// <summary>
    /// What a saved view or query offers beyond the view actions (docs/dev/p4-saved-queries.md): rename, move to another
    /// folder of Saved queries or back to Views, and export of this one query. New items stay at the end of the menu.
    /// </summary>
    private static void AddQueryViewItems(List<Control> items, ShellViewModel shell, ViewNodeViewModel view)
    {
        items.Add(new Separator());
        items.Add(Item(L.SavedQueries.RenameCommand, shell.RenameViewCommand, view));
        items.Add(MoveToMenu(shell, view, shell.MoveQueryCommand));
        items.Add(Item(L.SavedQueries.ExportMenu, shell.ExportSavedQueriesCommand, view));
    }

    /// <summary>
    /// The root of Saved queries or a folder: new query and folder, for a folder also rename, move and delete, the XML files
    /// of saved queries, and on the root also the export and import of all views (JSON).
    /// </summary>
    private static void AddQueryFolderItems(List<Control> items, ShellViewModel shell, QueryFolderNodeViewModel folder)
    {
        items.Add(Item(L.SavedQueries.NewQueryCommand, shell.NewQueryCommand, folder));
        items.Add(Item(L.SavedQueries.NewFolderCommand, shell.NewQueryFolderCommand, folder));
        if (!folder.IsRoot)
        {
            items.Add(new Separator());
            items.Add(Item(L.SavedQueries.RenameCommand, shell.RenameQueryFolderCommand, folder));
            items.Add(MoveToMenu(shell, folder, shell.MoveQueryFolderCommand));
            items.Add(Item(L.SavedQueries.DeleteFolderCommand, shell.DeleteQueryFolderCommand, folder));
        }

        items.Add(new Separator());
        items.Add(Item(L.SavedQueries.ImportMenu, shell.ImportSavedQueriesCommand, folder));
        items.Add(Item(L.SavedQueries.ExportMenu, shell.ExportSavedQueriesCommand, folder));
        if (folder.IsRoot)
        {
            items.Add(new Separator());
            items.Add(CommandItem("view.importViews", shell));
            items.Add(CommandItem("view.exportViews", shell));
        }
    }

    /// <summary>"Move to": the places <see cref="ShellViewModel.QueryMoveTargets"/> offers; disabled when there is none.</summary>
    private static MenuItem MoveToMenu(ShellViewModel shell, TreeNodeViewModel node, ICommand command)
    {
        var menu = new MenuItem();
        menu.SetBinding(HeaderedItemsControl.HeaderProperty, new TrBinding(L.SavedQueries.MoveToMenu));
        foreach (var target in shell.QueryMoveTargets(node))
        {
            menu.Items.Add(new MenuItem { Header = HeaderText(target.Label), Command = command, CommandParameter = target.Request });
        }

        menu.IsEnabled = menu.Items.Count > 0;
        return menu;
    }

    /// <summary>A name as a menu header: WPF reads a single <c>_</c> as the mark of an access key.</summary>
    private static string HeaderText(string name) => name.Replace("_", "__", StringComparison.Ordinal);

    /// <summary>
    /// Group Policy of a domain or OU (K2): "Zasady grupy", "Utwórz GPO w tej domenie i połącz je tutaj…", "Połącz istniejący
    /// GPO…", "Zablokuj dziedziczenie" (as GPMC) - when the window has the Group Policy services.
    /// </summary>
    private static void AddGroupPolicyItems(List<Control> items, ShellViewModel shell, ContainerNodeViewModel container)
    {
        if (!shell.IsGroupPolicyAvailable || container.Kind is not (ObjectKind.Domain or ObjectKind.OrganizationalUnit))
        {
            return;
        }

        items.Add(new Separator());
        items.Add(Item(L.GroupPolicy.ContainerPoliciesCommand, shell.OpenContainerPoliciesCommand, container.Dn));
        items.Add(Item(L.GroupPolicy.NewLinkedCommand, shell.NewLinkedGpoCommand, container.Dn));
        items.Add(Item(L.GroupPolicy.LinkExistingCommand, shell.LinkExistingGpoCommand, container.Dn));
        items.Add(Item(L.GroupPolicy.BlockInheritanceCommand, shell.ToggleBlockInheritanceCommand, container.Dn));
    }

    /// <summary>
    /// <i>Compare OUs…</i> of an OU (docs/dev/p4-compare.md 4): the window opens with this OU as side A - when the window can
    /// be shown.
    /// </summary>
    private static void AddComparisonItems(List<Control> items, ShellViewModel shell, ContainerNodeViewModel container)
    {
        if (shell.CanCompareWithConnections && container.Kind == ObjectKind.OrganizationalUnit)
        {
            items.Add(Item(L.Comparison.CompareOusCommand, shell.CompareOusCommand, container.Dn));
        }
    }

    /// <summary>
    /// <i>Wystaw certyfikaty…</i> of an OU (P2a, docs/dev/p-certificate-services.md 3.4): the wizard of the Certificates window
    /// with the users of its subtree - when the window can be shown.
    /// </summary>
    private static void AddCertificateItems(List<Control> items, ShellViewModel shell, ContainerNodeViewModel container)
    {
        if (!shell.CanOpenCertificatesWindow || container.Kind != ObjectKind.OrganizationalUnit)
        {
            return;
        }

        items.Add(new Separator());
        items.Add(Item(L.CertificatesWindow.IssueForObjectsCommand, shell.IssueCertificatesCommand, container.Dn));
    }

    /// <summary>
    /// "Delegate Control…" and "Delegation review…" of the domain and of an OU (docs/dev/p6-delegation.md 8), where ADUC
    /// offers delegation too.
    /// </summary>
    private static void AddDelegationItems(List<Control> items, ShellViewModel shell, ContainerNodeViewModel container)
    {
        if (container.Kind is not (ObjectKind.Domain or ObjectKind.OrganizationalUnit))
        {
            return;
        }

        items.Add(new Separator());
        items.Add(Item(L.Delegation.DelegateControlCommand, shell.ShowDelegateControlCommand, container.Dn));
        items.Add(Item(L.Delegation.ReviewCommand, shell.ShowDelegationReviewCommand, container.Dn));
    }

    /// <summary>
    /// The helpdesk windows of the domain node (docs/dev/p5-helpdesk.md): the password policies and the search for a
    /// BitLocker recovery key.
    /// </summary>
    private static void AddHelpdeskItems(List<Control> items, ShellViewModel shell, ContainerNodeViewModel container)
    {
        if (container is not { Kind: ObjectKind.Domain, IsPinnedEntry: false })
        {
            return;
        }

        items.Add(new Separator());
        items.Add(CommandItem("tools.passwordPolicies", shell));
        items.Add(CommandItem("tools.bitlockerSearch", shell));
    }

    /// <summary>A GPO node: Stan GPO, Kopia zapasowa…, Kopiuj, Zmień nazwę, Usuń, Porównaj z…, Historia w Watchdogu.</summary>
    private static void AddGpoItems(List<Control> items, GpoNodeViewModel node)
    {
        var actions = node.GroupPolicy.Actions;
        var gpo = node.Gpo;
        var open = Item(L.GroupPolicy.OpenCommand, new RelayCommand(() => actions.OpenGpo(gpo.Id, gpo.DisplayName)));
        open.FontWeight = System.Windows.FontWeights.SemiBold;
        items.Add(open);
        items.Add(Item(L.GroupPolicy.GpoStatusCommand, new RelayCommand(() => actions.OpenGpo(gpo.Id, gpo.DisplayName, GpoDocumentTab.Status))));
        items.Add(new Separator());
        items.Add(Item(L.GroupPolicy.BackupCommand, new AsyncRelayCommand(() => actions.BackupAsync([gpo]))));
        items.Add(Item(L.GroupPolicy.CopyCommand, new AsyncRelayCommand(() => actions.CopyAsync(gpo))));
        items.Add(Item(L.GroupPolicy.RenameCommand, new AsyncRelayCommand(() => actions.RenameAsync(gpo))));
        var delete = Item(L.GroupPolicy.DeleteCommand, new AsyncRelayCommand(() => actions.DeleteAsync(gpo)));
        delete.IsEnabled = !gpo.IsDefault;
        items.Add(delete);
        items.Add(new Separator());
        items.Add(Item(L.GroupPolicy.CompareWithCommand, new AsyncRelayCommand(() => actions.CompareAsync(gpo))));
        var history = Item(L.GroupPolicy.HistoryCommand, new AsyncRelayCommand(() => actions.ShowHistoryAsync(gpo)));
        history.IsEnabled = actions.CanShowHistory;
        items.Add(history);
    }

    private static MenuItem NewMenu(ShellViewModel shell, ContainerNodeViewModel container)
    {
        var menu = new MenuItem();
        menu.SetBinding(HeaderedItemsControl.HeaderProperty, new TrBinding(L.Shell.MenuNew));

        // Creates in the right-clicked container itself, not in the current tab's (it may show another container).
        // Its permissions are read now: classes the operator may not create there are disabled, with the reason.
        menu.Items.Add(NewItem(shell, L.Commands.NewUser, shell.NewUserCommand, ObjectKind.User, container.Dn));
        menu.Items.Add(NewItem(shell, L.Commands.NewGroup, shell.NewGroupCommand, ObjectKind.Group, container.Dn));
        menu.Items.Add(NewItem(shell, L.Commands.NewOrganizationalUnit, shell.NewOrganizationalUnitCommand, ObjectKind.OrganizationalUnit, container.Dn));
        menu.Items.Add(NewItem(shell, L.Commands.NewComputer, shell.NewComputerCommand, ObjectKind.Computer, container.Dn));
        menu.Items.Add(NewItem(shell, L.Commands.NewContact, shell.NewContactCommand, ObjectKind.Contact, container.Dn));
        menu.Items.Add(Item(L.BulkCreate.Command, shell.BulkCreateCommand, container.Dn)); // F3: enabled when connected; the wizard checks the kind
        shell.LoadCreatePermissionsAsync(container.Dn).Forget();
        return menu;
    }

    private static MenuItem NewItem(ShellViewModel shell, string titleKey, ICommand command, ObjectKind kind, string containerDn)
    {
        var item = Item(titleKey, command, containerDn);
        DisabledReasonToolTip.Apply(item, titleKey, shortcut: null, () => shell.CreateBlockedReason(kind, containerDn));
        return item;
    }

    private static MenuItem CommandItem(string id, ShellViewModel shell)
    {
        var item = new MenuItem();
        CommandMenu.SetId(item, id);
        if (shell.CommandPalette.Find(id) is { } descriptor)
        {
            CommandMenu.Apply(item, descriptor);
        }

        return item;
    }

    private static MenuItem Item(string titleKey, ICommand command, object? parameter = null)
    {
        var item = new MenuItem { Command = command, CommandParameter = parameter };
        item.SetBinding(HeaderedItemsControl.HeaderProperty, new TrBinding(titleKey));
        return item;
    }
}
