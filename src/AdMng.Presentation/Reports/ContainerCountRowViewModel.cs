using AdMng.Core.Model;
using AdMng.Core.Reports;
using AdMng.Presentation.Icons;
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
    private const double IndentPerLevel = 16;

    private readonly ILocalizer _localizer;

    public ContainerCountRowViewModel(ContainerCount count, string domainDn, ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(count);
        ArgumentNullException.ThrowIfNull(domainDn);
        ArgumentNullException.ThrowIfNull(localizer);
        Count = count;
        _localizer = localizer;
        IsDomain = Dn.AreEqual(count.DistinguishedName, domainDn);
        Path = AddressResolver.ToDisplayPath(count.DistinguishedName);
        Name = IsDomain || !Dn.TryParse(count.DistinguishedName, out var name) || name.IsRoot ? Path : name.Name;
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

    /// <summary>The indentation of the name in a list (device independent pixels).</summary>
    public double Indent => Depth * IndentPerLevel;

    public bool IsOrganizationalUnit => Count.IsOrganizationalUnit;

    /// <summary>The row of the domain itself: it has no parent to show it in.</summary>
    public bool IsDomain { get; }

    public ObjectIcon Icon =>
        IsDomain ? ObjectIcon.Domain : IsOrganizationalUnit ? ObjectIcon.OrganizationalUnit : ObjectIcon.Container;

    /// <summary>"Organizational Unit", "Container" or "Domain".</summary>
    public string TypeText => _localizer.ObjectKindName(
        IsDomain ? ObjectKind.Domain : IsOrganizationalUnit ? ObjectKind.OrganizationalUnit : ObjectKind.Container);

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
