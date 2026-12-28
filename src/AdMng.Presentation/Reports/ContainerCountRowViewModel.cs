using AdMng.Core.Model;
using AdMng.Core.Reports;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Navigation;
using CommunityToolkit.Mvvm.ComponentModel;
using Dn = AdMng.Core.Ldap.DistinguishedName;

namespace AdMng.Presentation.Reports;

/// <summary>
/// One row of the <em>object counts</em> report: the base, an OU or a container. It holds directory values:
/// <see cref="ToString"/> counts only.
/// </summary>
public sealed class ContainerCountRowViewModel : ObservableObject
{
    private readonly ILocalizer _localizer;
    private readonly bool _isDomain;

    public ContainerCountRowViewModel(ContainerCount count, string domainDn, ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(count);
        ArgumentNullException.ThrowIfNull(domainDn);
        ArgumentNullException.ThrowIfNull(localizer);
        Count = count;
        _localizer = localizer;
        _isDomain = Dn.AreEqual(count.DistinguishedName, domainDn);
        Path = AddressResolver.ToDisplayPath(count.DistinguishedName);
        Name = _isDomain || !Dn.TryParse(count.DistinguishedName, out var name) || name.IsRoot ? Path : name.Name;
    }

    /// <summary>The counts as read.</summary>
    public ContainerCount Count { get; }

    public string DistinguishedName => Count.DistinguishedName;

    /// <summary>The name of the container (the domain name for the domain).</summary>
    public string Name { get; }

    /// <summary>The canonical path.</summary>
    public string Path { get; }

    /// <summary>Levels below the base of the report, for the indentation of a tree list.</summary>
    public int Depth => Count.Depth;

    public bool IsOrganizationalUnit => Count.IsOrganizationalUnit;

    /// <summary>"Organizational Unit", "Container" or "Domain".</summary>
    public string TypeText => _localizer.ObjectKindName(
        _isDomain ? ObjectKind.Domain : IsOrganizationalUnit ? ObjectKind.OrganizationalUnit : ObjectKind.Container);

    /// <summary>The objects directly in the container.</summary>
    public int Users => Count.Direct.Users;

    public int Computers => Count.Direct.Computers;

    public int Groups => Count.Direct.Groups;

    public int Contacts => Count.Direct.Contacts;

    public int Total => Count.Direct.Total;

    /// <summary>The objects in the container and in everything below it.</summary>
    public int AllUsers => Count.WithSubcontainers.Users;

    public int AllComputers => Count.WithSubcontainers.Computers;

    public int AllGroups => Count.WithSubcontainers.Groups;

    public int AllContacts => Count.WithSubcontainers.Contacts;

    public int AllTotal => Count.WithSubcontainers.Total;

    /// <summary>No object in the container and none below it.</summary>
    public bool IsEmpty => AllTotal == 0;

    public override string ToString() => $"ContainerCountRow(depth {Depth}, {Total} direct, {AllTotal} with subcontainers)";

    /// <summary>The language changed.</summary>
    internal void RefreshTexts() => OnPropertyChanged(nameof(TypeText));
}
