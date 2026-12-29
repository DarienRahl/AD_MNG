using System.Collections;
using System.Globalization;
using System.Management.Automation;
using System.Security;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch.Creation;
using AdMng.Core.Batch.Pending;
using AdMng.Core.Directory;
using AdMng.Core.Ldap;
using AdMng.Core.Model;
using AdMng.Core.Schema;
using AdMng.Core.Security;
using AdMng.PowerShell.Completion;
using AdMng.PowerShell.Planning;
using AdMng.PowerShell.Reading;

namespace AdMng.PowerShell.Commands;

/// <summary>
/// Base of the commands that add a new object to the pending plan (R2b, docs/dev/r2b-powershell-create.md 3): a user, a group,
/// a contact or an organizational unit. One object per call or per pipeline record; its values are written as given (nothing
/// is rendered, cut or numbered), the plan checks them. An object that is refused is an error that says why; the others are
/// added. Nothing is written to AD. Empty text and <c>$null</c> of a parameter mean that it was not given.
/// </summary>
public abstract class AdmNewPlanCmdlet : AdmPlanCmdlet
{
    private WellKnownObjectMap? _containers;

    /// <summary>The name of the new object (the value of its RDN).</summary>
    [Parameter(Mandatory = true, Position = 0, ValueFromPipelineByPropertyName = true)]
    [AllowEmptyString]
    public string Name { get; set; } = string.Empty;

    /// <summary>The container of the new object: a distinguished name.</summary>
    [Parameter(ValueFromPipelineByPropertyName = true)]
    [ArgumentCompleter(typeof(AdmContainerCompleter))]
    public string? Path { get; set; }

    /// <summary>The display name.</summary>
    [Parameter(ValueFromPipelineByPropertyName = true)]
    public string? DisplayName { get; set; }

    /// <summary>The description.</summary>
    [Parameter(ValueFromPipelineByPropertyName = true)]
    public string? Description { get; set; }

    /// <summary>Further attributes: <c>@{ extensionAttribute1 = 'x' }</c>.</summary>
    [Parameter(ValueFromPipelineByPropertyName = true)]
    [AdmTableCell]
    public Hashtable? OtherAttributes { get; set; }

    /// <summary>The kind of the new object.</summary>
    private protected abstract ObjectKind Kind { get; }

    /// <summary>The attribute type of its RDN.</summary>
    private protected virtual string RdnType => "CN";

    protected override void ProcessRecord()
    {
        var context = RequireContext();
        CountInput();
        if (string.IsNullOrWhiteSpace(Name))
        {
            Refuse(Text(AdmText.Keys.PlanNewNameEmpty), Name);
            return;
        }

        if (Container(context) is not { } container)
        {
            return;
        }

        var values = new NewValues();
        if (!Collect(context, values))
        {
            return;
        }

        values.Add(Attr.DisplayName, DisplayName);
        values.Add(Attr.Description, Description);
        if (!AddOtherAttributes(context.Reader.Schema, values))
        {
            return;
        }

        var dn = DistinguishedName.Parse(container).Child(RdnType, Name).ToString();
        var target = new PendingTarget(Guid.NewGuid(), dn, Name, Kind);
        var account = Account;
        var protect = ProtectFromDeletion;
        Choose(target, () => [new NewObjectOperation(Kind, values.Attributes, account?.Invoke()) { ProtectFromDeletion = protect }]);
    }

    /// <summary>The account settings of a user, made when the object is chosen; null for every other kind.</summary>
    private protected virtual Func<NewAccountSettings>? Account => null;

    /// <summary>The new object is protected from accidental deletion (an organizational unit only).</summary>
    private protected virtual bool ProtectFromDeletion => false;

    /// <summary>
    /// Adds the values of the command's own parameters to <paramref name="values"/>; false after an error record that says why
    /// the object is refused.
    /// </summary>
    private protected abstract bool Collect(IAdmWindowContext context, NewValues values);

    /// <summary>A refused object: a non-terminating error, so the other objects of the command are added.</summary>
    private protected void Refuse(string message, object? target) =>
        WriteError(AdmErrors.InvalidArgument(message, "AdmPlanInvalidValue", target));

    /// <summary>
    /// The DN of the object <paramref name="text"/> names as a manager: <paramref name="kinds"/> only. Null without a text;
    /// false after an error record.
    /// </summary>
    private protected bool TryResolveManager(
        IAdmWindowContext context, string? text, IReadOnlyList<ObjectKind> kinds, string messageKey, out string? dn)
    {
        dn = null;
        if (string.IsNullOrEmpty(text))
        {
            return true;
        }

        if (ResolveTarget(context, text, ObjectKind.Unknown) is not { } manager)
        {
            return false;
        }

        if (!kinds.Contains(manager.Kind))
        {
            Refuse(Text(messageKey, text), text);
            return false;
        }

        dn = manager.DistinguishedName;
        return true;
    }

    /// <summary>The container of the new object: <c>-Path</c>, else the domain's Users container (an OU: the domain).</summary>
    private string? Container(IAdmWindowContext context)
    {
        if (!string.IsNullOrEmpty(Path))
        {
            if (DistinguishedName.TryParse(Path, out var parsed) && !parsed.IsRoot)
            {
                return Path;
            }

            Refuse(Text(AdmText.Keys.PlanNewPathInvalid, Path), Path);
            return null;
        }

        var domain = context.Reader.Info.DefaultNamingContext;
        if (Kind == ObjectKind.OrganizationalUnit)
        {
            return domain;
        }

        if (_containers is null)
        {
            DirectoryObject? head;
            try
            {
                head = Wait(context.Reader.GetAsync(domain, WellKnownObjects.Attributes, StopToken));
            }
            catch (DirectoryException error)
            {
                if (StopToken.IsCancellationRequested)
                {
                    throw new PipelineStoppedException();
                }

                WriteError(AdmErrors.FromDirectory(UiCulture, error, domain));
                return null;
            }

            _containers = head is null ? WellKnownObjectMap.Empty : WellKnownObjectMap.FromDomainObject(head);
        }

        var users = _containers.Find(WellKnownContainer.Users);
        if (users is null)
        {
            Refuse(Text(AdmText.Keys.PlanNewNoDefaultContainer), domain);
        }

        return users;
    }

    /// <summary>The attributes of <c>-OtherAttributes</c>; false after an error record.</summary>
    private bool AddOtherAttributes(ISchemaCatalog schema, NewValues values)
    {
        if (OtherAttributes is null)
        {
            return true;
        }

        var keys = OtherAttributes.Keys.Cast<object>()
            .OrderBy(k => Convert.ToString(k, CultureInfo.InvariantCulture), StringComparer.OrdinalIgnoreCase);
        foreach (var key in keys)
        {
            var name = (Convert.ToString(key, CultureInfo.InvariantCulture) ?? string.Empty).Trim();
            if (name.Length == 0 || !char.IsAsciiLetter(name[0]) || !name.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
            {
                Refuse(Text(AdmText.Keys.PlanAttributeInvalid, name), name);
                return false;
            }

            if (SecretAttributes.IsSecret(name, schema))
            {
                Refuse(Text(AdmText.Keys.PlanNewAttributeSecret, name), name);
                return false;
            }

            var attribute = schema.FindAttribute(name)?.LdapName ?? name;
            if (values.Has(attribute) || IsGivenByParameter(attribute))
            {
                Refuse(Text(AdmText.Keys.PlanNewAttributeTwice, attribute), attribute);
                return false;
            }

            if (CreationValues.IsBlockedAttribute(attribute, Kind, schema))
            {
                Refuse(Text(AdmText.Keys.PlanNewAttributeBlocked, attribute), attribute);
                return false;
            }

            var value = OtherAttributes[key] is PSObject wrapped ? wrapped.BaseObject : OtherAttributes[key];
            if (value is null or "" || HasNoValue(value))
            {
                Refuse(Text(AdmText.Keys.PlanNewAttributeEmpty, attribute), attribute);
                return false;
            }

            var texts = AdmPlanValues.ToTexts(attribute, value, UiCulture, out var problem);
            if (texts is null)
            {
                Refuse(problem!, attribute);
                return false;
            }

            values.Set(attribute, texts);
        }

        return true;
    }

    /// <summary>
    /// A list without values, or with an empty one: <see cref="AdmPlanValues.ToTexts"/> would answer it as
    /// <c>Set-AdmObject</c> does, with <c>-Clear</c>, which these commands do not have.
    /// </summary>
    private static bool HasNoValue(object value)
    {
        if (value is string or byte[] or IDictionary or not IEnumerable)
        {
            return false;
        }

        var items = ((IEnumerable)value).Cast<object?>().Select(i => i is PSObject wrapped ? wrapped.BaseObject : i).ToList();
        return items.Count == 0 || items.Any(i => i is null or "");
    }

    /// <summary>The attributes a parameter sets even when it was not given: the name, and a user's or group's logon name.</summary>
    private bool IsGivenByParameter(string attribute) =>
        string.Equals(attribute, RdnType, StringComparison.OrdinalIgnoreCase)
        || string.Equals(attribute, "name", StringComparison.OrdinalIgnoreCase)
        || (Kind is ObjectKind.User or ObjectKind.Group && string.Equals(attribute, Attr.SamAccountName, StringComparison.OrdinalIgnoreCase));

    /// <summary>The values of a new object, in the order they are written.</summary>
    private protected sealed class NewValues
    {
        private readonly OrderedDictionary<string, IReadOnlyList<string>> _values = new(StringComparer.OrdinalIgnoreCase);

        public IReadOnlyList<NewObjectValue> Attributes => [.. _values.Select(v => new NewObjectValue(v.Key, v.Value))];

        /// <summary>Sets a value given by a parameter; empty text and null mean it was not given.</summary>
        public void Add(string attribute, string? value)
        {
            if (!string.IsNullOrEmpty(value))
            {
                _values[attribute] = [value];
            }
        }

        public void Set(string attribute, IReadOnlyList<string> values) => _values[attribute] = values;

        public bool Has(string attribute) => _values.ContainsKey(attribute);
    }
}

/// <summary>A command that adds a new person to the pending plan: a user or a contact.</summary>
public abstract class AdmNewPersonPlanCmdlet : AdmNewPlanCmdlet
{
    private static readonly ObjectKind[] ManagerKinds = [ObjectKind.User, ObjectKind.InetOrgPerson, ObjectKind.Contact];

    /// <summary>The first name.</summary>
    [Parameter(ValueFromPipelineByPropertyName = true)]
    public string? GivenName { get; set; }

    /// <summary>The last name.</summary>
    [Parameter(ValueFromPipelineByPropertyName = true)]
    public string? Surname { get; set; }

    /// <summary>The initials.</summary>
    [Parameter(ValueFromPipelineByPropertyName = true)]
    public string? Initials { get; set; }

    /// <summary>The e-mail address (<c>mail</c>).</summary>
    [Parameter(ValueFromPipelineByPropertyName = true)]
    public string? EmailAddress { get; set; }

    /// <summary>The job title.</summary>
    [Parameter(ValueFromPipelineByPropertyName = true)]
    public string? Title { get; set; }

    /// <summary>The department.</summary>
    [Parameter(ValueFromPipelineByPropertyName = true)]
    public string? Department { get; set; }

    /// <summary>The company.</summary>
    [Parameter(ValueFromPipelineByPropertyName = true)]
    public string? Company { get; set; }

    /// <summary>The office (<c>physicalDeliveryOfficeName</c>).</summary>
    [Parameter(ValueFromPipelineByPropertyName = true)]
    public string? Office { get; set; }

    /// <summary>The office phone (<c>telephoneNumber</c>).</summary>
    [Parameter(ValueFromPipelineByPropertyName = true)]
    public string? OfficePhone { get; set; }

    /// <summary>The mobile phone (<c>mobile</c>).</summary>
    [Parameter(ValueFromPipelineByPropertyName = true)]
    public string? MobilePhone { get; set; }

    /// <summary>The manager: a DN, <c>objectGUID</c>, SID or account name of a user or contact.</summary>
    [Parameter(ValueFromPipelineByPropertyName = true)]
    public string? Manager { get; set; }

    private protected override bool Collect(IAdmWindowContext context, NewValues values)
    {
        values.Add(Attr.GivenName, GivenName);
        values.Add(Attr.Sn, Surname);
        values.Add(Attr.Initials, Initials);
        values.Add(Attr.Mail, EmailAddress);
        values.Add(Attr.Title, Title);
        values.Add(Attr.Department, Department);
        values.Add(Attr.Company, Company);
        values.Add(Attr.Office, Office);
        values.Add(Attr.TelephoneNumber, OfficePhone);
        values.Add(Attr.Mobile, MobilePhone);
        if (!TryResolveManager(context, Manager, ManagerKinds, AdmText.Keys.PlanNewManagerKind, out var manager))
        {
            return false;
        }

        values.Add(Attr.Manager, manager);
        return true;
    }
}

/// <summary>
/// The passwords of the commands (docs/dev/r2b-powershell-create.md 3): only a <see cref="SecureString"/> is taken. The
/// parameters are declared as <c>object</c>, so that the engine's own binding error never quotes a plain string, and no
/// message here repeats the value.
/// </summary>
internal static class AdmPasswords
{
    /// <summary>
    /// The password of <paramref name="value"/>, or null when none was given. False with a message for anything that is not
    /// a non-empty <see cref="SecureString"/>.
    /// </summary>
    public static bool TryRead(object? value, string parameter, CultureInfo culture, out SecureString? password, out string? problem)
    {
        password = null;
        problem = null;
        if (value is PSObject wrapped)
        {
            value = wrapped.BaseObject;
        }

        switch (value)
        {
            case null or string { Length: 0 }:
                // Empty text, like $null, means not given: a CSV file has empty cells.
                return true;
            case SecureString { Length: 0 }:
                problem = AdmText.Format(culture, AdmText.Keys.PlanPasswordEmpty, parameter);
                return false;
            case SecureString secure:
                password = secure;
                return true;
            default:
                problem = AdmText.Format(culture, AdmText.Keys.PlanPasswordNotSecure, parameter);
                return false;
        }
    }

    /// <summary>The password of a new plan operation: a copy of the typed one, or a generated one of <paramref name="length"/>.</summary>
    public static PendingPassword? Create(SecureString? typed, bool generate, int length) =>
        typed is not null ? PendingPassword.Typed(typed) : generate ? PendingPassword.Generated(length) : null;

    /// <summary>
    /// The length of generated passwords; false with a message for a length outside the generator's range, or one given without
    /// <c>-GeneratePassword</c>.
    /// </summary>
    public static bool TryReadLength(int? value, bool generate, CultureInfo culture, out int length, out string? problem)
    {
        length = value ?? PasswordGenerator.DefaultLength;
        problem = null;
        if (value is null)
        {
            return true;
        }

        if (!generate)
        {
            problem = AdmText.Get(culture, AdmText.Keys.PlanPasswordLengthAlone);
            return false;
        }

        if (length is < PasswordGenerator.MinimumLength or > PasswordGenerator.MaximumLength)
        {
            problem = AdmText.Format(culture, AdmText.Keys.PlanPasswordLength, PasswordGenerator.MinimumLength, PasswordGenerator.MaximumLength);
            return false;
        }

        return true;
    }
}
