using System.Collections;
using System.Management.Automation;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Schema;
using AdMng.Core.Templates;
using AdMng.PowerShell.Completion;
using AdMng.PowerShell.Planning;
using AdMng.PowerShell.Reading;

namespace AdMng.PowerShell.Commands;

/// <summary>
/// <c>Set-AdmObject</c>: adds changes of attributes to the pending plan, in the order <c>Set-ADObject</c> applies them: the
/// removed values (<c>-Remove</c>), the added ones (<c>-Add</c>), the replaced ones (<c>-Replace</c>, <c>-DisplayName</c>,
/// <c>-Description</c>), then the cleared attributes (<c>-Clear</c>). A secret attribute is refused. Nothing is written to AD.
/// </summary>
[Cmdlet(VerbsCommon.Set, "AdmObject", SupportsShouldProcess = true)]
[OutputType(typeof(PSObject))]
public sealed class SetAdmObjectCommand : AdmIdentityPlanCmdlet
{
    private List<BatchOperation> _operations = [];

    /// <summary>The new display name.</summary>
    [Parameter]
    [AllowNull]
    [AllowEmptyString]
    public string? DisplayName { get; set; }

    /// <summary>The new description.</summary>
    [Parameter]
    [AllowNull]
    [AllowEmptyString]
    public string? Description { get; set; }

    /// <summary>Values to take away: <c>@{ proxyAddresses = 'smtp:jan@contoso.test' }</c>.</summary>
    [Parameter]
    public Hashtable? Remove { get; set; }

    /// <summary>Values to add to an attribute that holds several.</summary>
    [Parameter]
    public Hashtable? Add { get; set; }

    /// <summary>Attributes and the values they hold afterwards.</summary>
    [Parameter]
    public Hashtable? Replace { get; set; }

    /// <summary>Attributes to clear.</summary>
    [Parameter]
    [ArgumentCompleter(typeof(AdmAttributeCompleter))]
    public string[]? Clear { get; set; }

    private protected override IReadOnlyList<BatchOperation> Operations => _operations;

    protected override void BeginProcessing()
    {
        base.BeginProcessing();
        var schema = RequireContext().Reader.Schema;
        var replace = Values(Replace, schema);
        foreach (var (name, value) in new[] { (Attr.DisplayName, DisplayName), (Attr.Description, Description) })
        {
            var parameter = name == Attr.DisplayName ? nameof(DisplayName) : nameof(Description);
            if (!MyInvocation.BoundParameters.ContainsKey(parameter))
            {
                continue;
            }

            if (replace.Any(r => string.Equals(r.Attribute, name, StringComparison.OrdinalIgnoreCase)))
            {
                Refuse(Text(AdmText.Keys.PlanValueTwice, name), name);
            }

            if (string.IsNullOrEmpty(value))
            {
                Refuse(Text(AdmText.Keys.PlanValueEmpty, name), name);
            }

            replace.Add((name, [value!]));
        }

        var operations = new List<BatchOperation>();
        operations.AddRange(Values(Remove, schema).Select(r => new RemoveValuesOperation(r.Attribute, r.Values)));

        // AddValuesOperation renders templates: the braces of a value stay braces.
        operations.AddRange(Values(Add, schema).Select(a => new AddValuesOperation(a.Attribute, a.Values.Select(TemplateLiteral.Escape).ToArray())));
        operations.AddRange(replace.Select(r => new SetValuesOperation(r.Attribute, r.Values)));
        operations.AddRange((Clear ?? []).Select(c => new ClearAttributeOperation(Attribute(c, schema))));
        if (operations.Count == 0)
        {
            Refuse(Text(AdmText.Keys.PlanNothing), null);
        }

        _operations = operations;
    }

    /// <summary>The attributes and texts of a hashtable, the attributes in a fixed order.</summary>
    private List<(string Attribute, IReadOnlyList<string> Values)> Values(Hashtable? table, ISchemaCatalog schema)
    {
        var result = new List<(string, IReadOnlyList<string>)>();
        if (table is null)
        {
            return result;
        }

        foreach (var key in table.Keys.Cast<object>().OrderBy(k => Convert.ToString(k, System.Globalization.CultureInfo.InvariantCulture), StringComparer.OrdinalIgnoreCase))
        {
            var name = Attribute(Convert.ToString(key, System.Globalization.CultureInfo.InvariantCulture), schema);
            var texts = AdmPlanValues.ToTexts(name, table[key], UiCulture, out var problem);
            if (texts is null)
            {
                Refuse(problem!, name);
            }

            result.Add((name, texts!));
        }

        return result;
    }

    /// <summary>The attribute's name as the schema spells it; ends the command for a name that is none or a secret.</summary>
    private string Attribute(string? text, ISchemaCatalog schema)
    {
        var name = text?.Trim() ?? string.Empty;
        if (name.Length == 0 || !char.IsAsciiLetter(name[0]) || !name.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
        {
            Refuse(Text(AdmText.Keys.PlanAttributeInvalid, name), name);
        }

        if (SecretAttributes.IsSecret(name, schema))
        {
            Refuse(Text(AdmText.Keys.PlanAttributeSecret, name), name);
        }

        return schema.FindAttribute(name)?.LdapName ?? name;
    }

    private void Refuse(string message, object? target) =>
        ThrowTerminatingError(AdmErrors.InvalidArgument(message, "AdmPlanInvalidValue", target));
}
