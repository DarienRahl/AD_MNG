using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.MailAddresses;
using AdMng.Core.Model;
using AdMng.Core.RareTabs;
using AdMng.Core.Security;
using AdMng.Presentation.Localization;
using AdMng.Presentation.Permissions;

namespace AdMng.Presentation.PropertySheets;

/// <summary>Builds the pages of a property sheet per object kind, in ADUC's order and with ADUC's names.</summary>
internal static class PropertyPageFactory
{
    /// <summary>Attributes always read by a sheet (header, computed fields, Object page, permissions of pages).</summary>
    public static IReadOnlyList<string> BaseAttributes { get; } =
    [
        Attr.ObjectClass, Attr.Name, Attr.DisplayName, Attr.DistinguishedName, Attr.CanonicalName, Attr.ObjectGuid,
        Attr.ObjectSid, Attr.WhenCreated, Attr.WhenChanged, Attr.UsnCreated, Attr.UsnChanged, Attr.UserAccountControl,
        Attr.UserAccountControlComputed, Attr.LockoutTime, Attr.PwdLastSet, Attr.GroupType, Attr.SamAccountName,
        Attr.DnsHostName, Attr.OperatingSystem, Attr.OperatingSystemVersion, Attr.OperatingSystemServicePack,
        Attr.AllowedToDelegateTo, Attr.ProxyAddresses, Attr.IsCriticalSystemObject, Attr.AdminCount,
    ];

    /// <summary>Text fields with a one-click copy button: what helpdesk copies into tickets, e-mails and chats.</summary>
    private static readonly HashSet<string> CopiedAttributes = new(StringComparer.OrdinalIgnoreCase)
    {
        Attr.Mail, Attr.DisplayName, Attr.SamAccountName, Attr.TelephoneNumber, Attr.Mobile, Attr.HomePhone, Attr.Pager,
        Attr.IpPhone, Attr.FacsimileTelephoneNumber, Attr.Title, Attr.Department, Attr.Company, Attr.Office,
        Attr.EmployeeId, Attr.EmployeeNumber,
    };

    private static readonly ObjectKind[] PersonKinds = [ObjectKind.User, ObjectKind.Contact];
    private static readonly ObjectKind[] ManagerKinds = [ObjectKind.User, ObjectKind.Contact, ObjectKind.Group];

    public static List<PropertyPageViewModel> Create(FieldContext context, DirectoryObject obj)
    {
        var builder = new Builder(context);
        return obj.Kind switch
        {
            ObjectKind.User or ObjectKind.InetOrgPerson => builder.User(obj),
            ObjectKind.Computer => builder.Computer(obj),
            ObjectKind.Group => builder.Group(obj),
            ObjectKind.Contact => builder.Contact(obj),
            ObjectKind.OrganizationalUnit => builder.OrganizationalUnit(),
            _ => builder.Other(),
        };
    }

    private sealed class Builder(FieldContext context)
    {
        private ILocalizer Localizer => context.Localizer;

        public List<PropertyPageViewModel> User(DirectoryObject obj)
        {
            var mail = Text(Attr.Mail);
            List<PropertyPageViewModel> pages =
            [
                Page(L.Pages.General, Section(null,
                    Text(Attr.GivenName), Text(Attr.Initials), Text(Attr.Sn), Text(Attr.DisplayName), Text(Attr.Description),
                    Text(Attr.Office), Text(Attr.TelephoneNumber, others: Attr.OtherTelephone), mail,
                    Text(Attr.WwwHomePage, others: Attr.Url))),
                AddressPage(),
                AccountPage(),
                Page(L.Pages.Profile,
                    Section(Localizer[L.Labels.UserProfile], Text(Attr.ProfilePath), Text(Attr.ScriptPath)),
                    Section(Localizer[L.Labels.HomeFolder], context.IsKnown(Attr.HomeDirectory) ? new HomeFolderFieldViewModel(context) : null)),
                TelephonesPage(),
                OrganizationPage(),
                .. CertificatePages(mappings: true),
                new MemberOfPageViewModel(context),
                .. Present(DialInPage(), UnixUserPage()),
            ];
            AddEmailPage(pages, obj, mail);
            pages.Add(ObjectPage());
            pages.Add(SecurityPage());
            pages.Add(new Helpdesk.PasswordPolicyPageViewModel(context));
            pages.Add(HistoryPage());
            pages.Add(new AttributeEditorPageViewModel(context));
            return pages;
        }

        public List<PropertyPageViewModel> Contact(DirectoryObject obj)
        {
            var mail = Text(Attr.Mail);
            List<PropertyPageViewModel> pages =
            [
                Page(L.Pages.General, Section(null,
                    Text(Attr.GivenName), Text(Attr.Initials), Text(Attr.Sn), Text(Attr.DisplayName), Text(Attr.Description),
                    Text(Attr.Office), Text(Attr.TelephoneNumber, others: Attr.OtherTelephone), mail,
                    Text(Attr.WwwHomePage, others: Attr.Url))),
                AddressPage(),
                TelephonesPage(),
                OrganizationPage(),
                .. CertificatePages(mappings: false),
                new MemberOfPageViewModel(context),
            ];
            AddEmailPage(pages, obj, mail);
            pages.Add(ObjectPage());
            pages.Add(SecurityPage());
            pages.Add(HistoryPage());
            pages.Add(new AttributeEditorPageViewModel(context));
            return pages;
        }

        public List<PropertyPageViewModel> Computer(DirectoryObject obj) =>
        [
            Page(L.Pages.General, Section(null,
                Info(Attr.Name, Localizer[L.Labels.ComputerName], o => o.Name),
                Info(Attr.SamAccountName, Localizer[L.Labels.ComputerNamePre2000], o => (o.GetString(Attr.SamAccountName) ?? string.Empty).TrimEnd('$')),
                Info(Attr.DnsHostName, context.Label(Attr.DnsHostName), o => o.GetString(Attr.DnsHostName) ?? string.Empty),
                Info(Attr.UserAccountControl, Localizer[L.Labels.ComputerRole], RoleText),
                Computers.ComputerStatusPageViewModel.TypeField(context),
                Text(Attr.Description))),
            Page(L.Pages.OperatingSystem, Section(null,
                Info(Attr.OperatingSystem, context.Label(Attr.OperatingSystem), o => o.GetString(Attr.OperatingSystem) ?? string.Empty),
                Info(Attr.OperatingSystemVersion, context.Label(Attr.OperatingSystemVersion), o => o.GetString(Attr.OperatingSystemVersion) ?? string.Empty),
                Info(Attr.OperatingSystemServicePack, context.Label(Attr.OperatingSystemServicePack), o => o.GetString(Attr.OperatingSystemServicePack) ?? string.Empty),
                Computers.ComputerStatusPageViewModel.ReleaseField(context),
                Computers.ComputerStatusPageViewModel.SupportField(context))),
            new Computers.ComputerStatusPageViewModel(context),
            .. CertificatePages(mappings: true),
            new MemberOfPageViewModel(context),
            Page(L.Pages.Delegation, Section(null,
                Info(Attr.UserAccountControl, Localizer[L.Labels.Delegation], DelegationText),
                Info(Attr.AllowedToDelegateTo, context.Label(Attr.AllowedToDelegateTo), o => string.Join(Environment.NewLine, o.GetStrings(Attr.AllowedToDelegateTo)), multiline: true))),
            .. Present(PasswordReplicationPage(obj)),
            Page(L.Pages.Location, Section(null, Text(Attr.Location))),
            ManagedByPage(),
            .. Present(DialInPage()),
            ObjectPage(),
            SecurityPage(),
            new Helpdesk.LapsPageViewModel(context),
            new Helpdesk.BitLockerPageViewModel(context),
            HistoryPage(),
            new AttributeEditorPageViewModel(context),
        ];

        public List<PropertyPageViewModel> Group(DirectoryObject obj)
        {
            var mail = Text(Attr.Mail);
            List<PropertyPageViewModel> pages =
            [
                Page(L.Pages.General, Section(null,
                    Info(Attr.Name, Localizer[L.Labels.GroupName], o => o.Name),
                    Text(Attr.SamAccountName, Localizer[L.Labels.GroupNamePre2000]),
                    Text(Attr.Description),
                    mail,
                    context.IsKnown(Attr.GroupType) ? new GroupTypeFieldViewModel(context) : null,
                    Text(Attr.Info, multiline: true))),
                new MembersPageViewModel(context),
                new MemberOfPageViewModel(context),
                ManagedByPage(managerCanUpdateMembership: true),
                .. Present(UnixGroupPage()),
            ];
            AddEmailPage(pages, obj, mail);
            pages.Add(ObjectPage());
            pages.Add(SecurityPage());
            pages.Add(HistoryPage());
            pages.Add(new AttributeEditorPageViewModel(context));
            return pages;
        }

        public List<PropertyPageViewModel> OrganizationalUnit() =>
        [
            Page(L.Pages.General, Section(null,
                Text(Attr.Description), Text(Attr.StreetAddress, multiline: true), Text(Attr.City), Text(Attr.State),
                Text(Attr.PostalCode), Country())),
            ManagedByPage(),
            ObjectPage(),
            SecurityPage(),
            HistoryPage(),
            new AttributeEditorPageViewModel(context),
        ];

        public List<PropertyPageViewModel> Other() =>
        [
            Page(L.Pages.General, Section(null, Text(Attr.Description))),
            ObjectPage(),
            SecurityPage(),
            HistoryPage(),
            new AttributeEditorPageViewModel(context),
        ];

        /// <summary>
        /// The History tab (docs/dev/p5-helpdesk.md): the replication metadata, for every object. It reads only when it is
        /// first shown, as the other helpdesk pages do (LAPS and BitLocker of a computer, the password policy of a user).
        /// </summary>
        private Helpdesk.ObjectHistoryPageViewModel HistoryPage() => new(context);

        /// <summary>
        /// The Security tab (docs/dev/p5-security-view.md): owner and access list, read only, for every object; ADUC has it
        /// right after Object. It is shown always, since it changes nothing, and reads only when it is first shown.
        /// </summary>
        private SecurityView.SecurityPageViewModel SecurityPage() => new(context, context.Csv, context.Connector);

        private FieldsPageViewModel AddressPage() =>
            Page(L.Pages.Address, Section(null,
                Text(Attr.StreetAddress, multiline: true), Text(Attr.PostOfficeBox), Text(Attr.City), Text(Attr.State),
                Text(Attr.PostalCode), Country()));

        private FieldsPageViewModel AccountPage()
        {
            var unlock = Known(Attr.LockoutTime, () => new CheckFieldViewModel(
                context,
                Attr.LockoutTime,
                Localizer[L.Labels.UnlockAccount],
                _ => false,
                value => value ? [new UnlockAccountOperation()] : [],
                visible: o => o.IsLockedOut));
            var mustChange = Known(Attr.PwdLastSet, () => new CheckFieldViewModel(
                context,
                Attr.PwdLastSet,
                Localizer[L.Labels.MustChangePassword],
                o => o.GetString(Attr.PwdLastSet) == "0",
                value => [new RequirePasswordChangeOperation(value)]));
            return Page(L.Pages.Account,
                Section(Localizer[L.AccountStatus.Title], new AccountStatusFieldViewModel(context)),
                Section(null,
                    Known(Attr.UserPrincipalName, () => new UpnFieldViewModel(context)),
                    Text(Attr.SamAccountName),
                    Known(Attr.LogonHours, () => new LogonHoursFieldViewModel(context)),
                    unlock),
                Section(Localizer[L.Labels.AccountOptions],
                    mustChange,
                    Permission(PermissionOption.CannotChangePassword), // ADUC's order
                    Flag(UserAccountControl.DontExpirePassword),
                    Flag(UserAccountControl.EncryptedTextPasswordAllowed),
                    Flag(UserAccountControl.AccountDisable),
                    Flag(UserAccountControl.SmartcardRequired),
                    Flag(UserAccountControl.NotDelegated),
                    Flag(UserAccountControl.UseDesKeyOnly),
                    Known(Attr.SupportedEncryptionTypes, () => new EncryptionTypesFieldViewModel(context)),
                    Flag(UserAccountControl.DontRequirePreauth)),
                Section(Localizer[L.Labels.AccountExpires], Known(Attr.AccountExpires, () => new ExpiryFieldViewModel(context))),
                Section(Localizer[L.Labels.LogOnTo], Known(Attr.UserWorkstations, () => new WorkstationsFieldViewModel(context))));
        }

        private FieldsPageViewModel TelephonesPage() =>
            Page(L.Pages.Telephones,
                Section(null,
                    Text(Attr.HomePhone, others: Attr.OtherHomePhone),
                    Text(Attr.Pager, others: Attr.OtherPager),
                    Text(Attr.Mobile, others: Attr.OtherMobile),
                    Text(Attr.FacsimileTelephoneNumber, others: Attr.OtherFacsimileTelephoneNumber),
                    Text(Attr.IpPhone, others: Attr.OtherIpPhone)),
                Section(context.Label(Attr.Info), Text(Attr.Info, multiline: true)));

        private FieldsPageViewModel OrganizationPage() =>
            Page(L.Pages.Organization, Section(null,
                Text(Attr.Title), Text(Attr.Department), Text(Attr.Company),
                Known(Attr.Manager, () => new DnFieldViewModel(context, Attr.Manager, PersonKinds)),
                Known(Attr.DirectReports, () => new ReferenceListFieldViewModel(context, Attr.DirectReports))));

        /// <remarks>
        /// <paramref name="managerCanUpdateMembership"/>: a group's page has ADUC's "Manager can update membership list"
        /// box under the manager; it follows the manager box (docs/dev/p5-acl.md).
        /// </remarks>
        private FieldsPageViewModel ManagedByPage(bool managerCanUpdateMembership = false)
        {
            var manager = Known(Attr.ManagedBy, () => new DnFieldViewModel(context, Attr.ManagedBy, ManagerKinds, showDetails: true));
            return Page(L.Pages.ManagedBy, Section(null,
                manager,
                managerCanUpdateMembership && manager is not null
                    ? Permission(PermissionOption.ManagerCanUpdateMembership, manager)
                    : null));
        }

        /// <summary>One of ADUC's permission-based options as a check box of a page; it is read from the DACL by itself.</summary>
        private PermissionOptionFieldViewModel Permission(PermissionOption option, DnFieldViewModel? manager = null) =>
            new(context, option, manager);

        /// <remarks>
        /// <para><paramref name="mail"/> is the General page's E-mail field: both tabs show the same field, so a primary
        /// SMTP change made here is visible there and the two tabs can never write different values.</para>
        /// <para>Sections (docs/dev/p3-exchange-attributes.md 3): the addresses, then <em>Exchange</em> (alias, target
        /// address - contacts and users only -, hiding) and <em>Custom attributes</em>. A field, and so a section, is shown
        /// only when the schema has its attribute: without Exchange the tab holds the addresses alone.</para>
        /// </remarks>
        private void AddEmailPage(List<PropertyPageViewModel> pages, DirectoryObject obj, FieldViewModel? mail)
        {
            if (!context.Session.Info.HasExchangeSchema && !obj.Has(Attr.ProxyAddresses))
            {
                return;
            }

            var proxies = Known(Attr.ProxyAddresses, () => new ProxyAddressesFieldViewModel(context));
            if (proxies is not null && mail is not null)
            {
                // Exchange keeps mail equal to the primary SMTP address.
                proxies.PrimarySmtpChanged += (_, address) =>
                {
                    if (address is not null && mail.IsEditable)
                    {
                        mail.Value = address;
                    }
                };
            }

            var alias = Alias();
            var target = obj.Kind == ObjectKind.Group ? null : TargetAddress();
            var hide = Known(Attr.HideFromAddressLists, () => new CheckFieldViewModel(
                context,
                Attr.HideFromAddressLists,
                context.Label(Attr.HideFromAddressLists),
                o => o.GetBoolean(Attr.HideFromAddressLists) == true,
                value => [new SetValuesOperation(Attr.HideFromAddressLists, value ? ["TRUE"] : [])]));
            // The note stands with the Exchange fields, never as a section of its own.
            var note = alias is null && target is null && hide is null ? null : PolicyNote();

            pages.Add(Page(L.Pages.EmailAddresses,
                Section(null, mail, proxies),
                Section(Localizer[L.ExchangeAttributes.SectionExchange], note, alias, target, hide),
                Section(Localizer[L.ExchangeAttributes.SectionCustom], CustomAttributeFields(obj))));
        }

        /// <summary><c>mailNickname</c>: a changed value must be an alias Exchange accepts.</summary>
        private FieldViewModel? Alias() => Known(Attr.MailNickname, () => new FieldViewModel(context, Attr.MailNickname)
        {
            Check = value => MailAddressRules.IsAcceptedNickname(value) ? null : Localizer[L.ExchangeAttributes.NicknameRefused],
        });

        /// <summary>
        /// <c>targetAddress</c>: stored as <c>SMTP:address</c>, and read-only for an account with a mailbox (a target
        /// address would redirect its mail).
        /// </summary>
        private FieldViewModel? TargetAddress()
        {
            string[] mailbox = [MailAddressRules.HomeMailboxDatabaseAttribute, MailAddressRules.RemoteRecipientTypeAttribute];
            return Known(Attr.TargetAddress, () => new FieldViewModel(context, Attr.TargetAddress)
            {
                ExtraReadAttributes = [.. mailbox.Where(context.IsKnown)],
                LockReason = o => MailAddressRules.HasMailbox(o) ? Localizer[L.ExchangeAttributes.TargetAddressLocked] : null,
                Normalize = MailAddressRules.NormalizeTargetAddress,
                Check = value => MailAddressRules.IsTargetAddress(value) ? null : Localizer[L.ExchangeAttributes.TargetAddressRefused],
            });
        }

        /// <summary>
        /// The warning that an email address policy covers the recipient and may overwrite the addresses; none when the
        /// schema has no mark of a policy.
        /// </summary>
        private NoteFieldViewModel? PolicyNote()
        {
            string[] marks =
            [
                MailAddressRules.PoliciesIncludedAttribute, MailAddressRules.PoliciesExcludedAttribute,
                MailAddressRules.RecipientDisplayTypeAttribute, MailAddressRules.RecipientTypeDetailsAttribute,
            ];
            string[] known = [.. marks.Where(context.IsKnown)];
            return known.Length == 0
                ? null
                : new NoteFieldViewModel(
                    context,
                    MailAddressRules.PoliciesIncludedAttribute,
                    Localizer[L.MailAddresses.MarkPolicy],
                    Localizer[L.ExchangeAttributes.PolicyNote],
                    known,
                    MailAddressRules.PolicyApplies);
        }

        /// <summary><c>extensionAttribute1–15</c> that the object's classes allow; only with a schema that was read.</summary>
        private PropertyFieldViewModel?[] CustomAttributeFields(DirectoryObject obj)
        {
            if (!context.HasSchema)
            {
                return [];
            }

            var allowed = new HashSet<string>(
                context.Schema.GetAllowedAttributes(obj.GetStrings(Attr.ObjectClass)), StringComparer.OrdinalIgnoreCase);
            return [.. MailAddressRules.CustomAttributes.Where(allowed.Contains).Select(a => Text(a))];
        }

        private FieldsPageViewModel ObjectPage() =>
            Page(L.Pages.Object, Section(null,
                Info(Attr.CanonicalName, Localizer[L.Labels.CanonicalName], o => o.GetString(Attr.CanonicalName) ?? o.Dn.ToCanonicalName(), copy: true),
                Info(Attr.ObjectClass, context.Label(Attr.ObjectClass), o => o.GetStrings(Attr.ObjectClass).LastOrDefault() ?? string.Empty, copy: true),
                Info(Attr.WhenCreated, context.Label(Attr.WhenCreated), o => Formatted(o, Attr.WhenCreated), copy: true),
                Info(Attr.WhenChanged, context.Label(Attr.WhenChanged), o => Formatted(o, Attr.WhenChanged), copy: true),
                Info(Attr.UsnCreated, Localizer[L.Labels.UsnOriginal], o => o.GetString(Attr.UsnCreated) ?? string.Empty, copy: true),
                Info(Attr.UsnChanged, Localizer[L.Labels.UsnCurrent], o => o.GetString(Attr.UsnChanged) ?? string.Empty, copy: true),
                Info(Attr.ObjectGuid, context.Label(Attr.ObjectGuid), o => o.ObjectGuid?.ToString("D") ?? string.Empty, copy: true),
                Info(Attr.ObjectSid, context.Label(Attr.ObjectSid), o => o.ObjectSid ?? string.Empty, copy: true),
                Info(Attr.DistinguishedName, context.Label(Attr.DistinguishedName), o => o.DistinguishedName, copy: true),
                Permission(PermissionOption.ProtectFromDeletion))); // ADUC's Object tab ends with it

        private string Formatted(DirectoryObject obj, string attribute) =>
            obj.TryGet(attribute, out var values) ? context.Formatter.Format(attribute, values, context.Culture) : string.Empty;

        private string RoleText(DirectoryObject obj)
        {
            var uac = (UserAccountControl)(obj.GetInt32(Attr.UserAccountControl) ?? 0);
            return uac.HasFlag(UserAccountControl.PartialSecretsAccount) ? Localizer[L.Labels.RoleReadOnlyDomainController]
                : uac.HasFlag(UserAccountControl.ServerTrustAccount) ? Localizer[L.Labels.RoleDomainController]
                : Localizer[L.Labels.RoleWorkstation];
        }

        private string DelegationText(DirectoryObject obj)
        {
            var uac = (UserAccountControl)(obj.GetInt32(Attr.UserAccountControl) ?? 0);
            if (uac.HasFlag(UserAccountControl.TrustedForDelegation))
            {
                return Localizer[L.Labels.DelegationUnconstrained];
            }

            if (obj.GetStrings(Attr.AllowedToDelegateTo).Count > 0)
            {
                return uac.HasFlag(UserAccountControl.TrustedToAuthForDelegation)
                    ? Localizer[L.Labels.DelegationConstrainedAnyProtocol]
                    : Localizer[L.Labels.DelegationConstrainedKerberos];
            }

            return Localizer[L.Labels.DelegationNone];
        }

        private FieldsPageViewModel Page(string key, params FieldSectionViewModel?[] sections) =>
            new(context, key, Localizer[key], [.. sections.OfType<FieldSectionViewModel>()]);

        private static FieldSectionViewModel? Section(string? header, params PropertyFieldViewModel?[] fields)
        {
            var present = fields.OfType<PropertyFieldViewModel>().ToList();
            return present.Count == 0 ? null : new FieldSectionViewModel(header, present);
        }

        private FieldViewModel? Text(string attribute, string? label = null, string? others = null, bool multiline = false)
        {
            if (!context.IsKnown(attribute))
            {
                return null;
            }

            return new FieldViewModel(context, attribute, label)
            {
                IsMultiline = multiline,
                Others = others is not null && context.IsKnown(others) ? new MultiValueFieldViewModel(context, others) : null,
                CanCopy = CopiedAttributes.Contains(attribute),
                QualifiedPrefix = attribute == Attr.SamAccountName && context.Session.Info.DomainNetBiosName is { Length: > 0 } netBios
                    ? netBios + @"\"
                    : null,
            };
        }

        private FieldViewModel Info(string attribute, string label, Func<DirectoryObject, string> reader, bool copy = false, bool multiline = false) =>
            new(context, attribute, label, reader) { CanCopy = copy, IsMultiline = multiline };

        private FlagFieldViewModel? Flag(UserAccountControl flag) =>
            context.IsKnown(Attr.UserAccountControl) ? new FlagFieldViewModel(context, flag) : null;

        private CountryFieldViewModel? Country() => context.IsKnown(Attr.Country) ? new CountryFieldViewModel(context) : null;

        private T? Known<T>(string attribute, Func<T> create)
            where T : PropertyFieldViewModel =>
            context.IsKnown(attribute) ? create() : null;

        // Phase 6 (docs/dev/p6-aduc-tabs.md): the rarer ADUC tabs need a schema that was read and that defines the attribute.
        private bool Defines(string attribute) => context.HasSchema && context.IsKnown(attribute);

        private FieldsPageViewModel? DialInPage()
        {
            if (!Defines(Attr.AllowDialin))
            {
                return null;
            }

            var callback = context.IsKnown(Attr.RadiusServiceType) && context.IsKnown(Attr.RadiusCallbackNumber)
                ? new CallbackFieldViewModel(context)
                : null;
            return Page(L.Pages.DialIn,
                Section(Localizer[L.RareTabs.AccessTitle], new DialInAccessFieldViewModel(context)),
                Section(Localizer[L.RareTabs.CallbackTitle], callback),
                Section(Localizer[L.RareTabs.AddressTitle], Known(Attr.RadiusFramedIpAddress, () => new StaticAddressFieldViewModel(context))),
                Section(Localizer[L.RareTabs.RoutesTitle], Known(Attr.RadiusFramedRoute, () => new StaticRoutesFieldViewModel(context))));
        }

        private bool DefinesUnix => Defines(Attr.UidNumber) && Defines(Attr.GidNumber);

        private FieldsPageViewModel? UnixUserPage() => !DefinesUnix
            ? null
            : Page(L.Pages.UnixAttributes,
                Section(Localizer[L.RareTabs.UnixTitle],
                    new UnixIdFieldViewModel(context, Attr.UidNumber, Localizer[L.RareTabs.UidNumber]),
                    new UnixGroupFieldViewModel(context),
                    Text(Attr.UnixHomeDirectory, Localizer[L.RareTabs.HomeDirectory]),
                    Text(Attr.LoginShell, Localizer[L.RareTabs.LoginShell])),
                Section(Localizer[L.RareTabs.GroupsTitle], Known(Attr.MemberOf, () => new UnixGroupListFieldViewModel(context))));

        private FieldsPageViewModel? UnixGroupPage() => !DefinesUnix
            ? null
            : Page(L.Pages.UnixAttributes,
                Section(Localizer[L.RareTabs.UnixTitle], new UnixIdFieldViewModel(context, Attr.GidNumber, Localizer[L.RareTabs.GroupGid])));

        private PasswordReplicationPageViewModel? PasswordReplicationPage(DirectoryObject computer) =>
            Defines(Attr.RevealOnDemandGroup) && PasswordReplicationRules.IsReadOnlyDomainController(computer)
                ? new PasswordReplicationPageViewModel(context)
                : null;

        private static IEnumerable<PropertyPageViewModel> Present(params PropertyPageViewModel?[] pages) =>
            pages.OfType<PropertyPageViewModel>();

        /// <summary>
        /// P1 (docs/dev/p-certificate-services.md 2.6): the read-only tabs <i>Opublikowane certyfikaty</i> and – for users and
        /// computers (<paramref name="mappings"/>) – <i>Mapowania nazw</i> and <i>Poświadczenia kluczy</i>, each only when the
        /// schema defines its attribute; after Organization / Stan and before Member Of (ADUC's order).
        /// </summary>
        private IEnumerable<PropertyPageViewModel> CertificatePages(bool mappings) =>
            new[]
            {
                PageIf(Core.Pki.PkiAttributes.UserCertificate, () => new Pki.PublishedCertificatesPageViewModel(context)),
                mappings ? PageIf(Core.Pki.PkiAttributes.AltSecurityIdentities, () => new Pki.NameMappingsPageViewModel(context)) : null,
                mappings ? PageIf(Core.Pki.PkiAttributes.KeyCredentialLink, () => new Pki.KeyCredentialsPageViewModel(context)) : null,
            }.OfType<PropertyPageViewModel>();

        /// <summary>A page that is shown only when the schema defines <paramref name="attribute"/> (<see cref="Known{T}"/> takes fields only).</summary>
        private PropertyPageViewModel? PageIf(string attribute, Func<PropertyPageViewModel> create) =>
            context.IsKnown(attribute) ? create() : null;
    }
}
