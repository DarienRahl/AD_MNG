using System.Globalization;
using System.Management.Automation;
using AdMng.PowerShell.Reading;

namespace AdMng.PowerShell.Commands;

/// <summary>
/// A typed parameter bound by property name, as a cell of a CSV file gives it (docs/dev/r2b-powershell-create.md 3). The
/// engine converts no text to a yes/no value or a switch, and it drops a value of a pipeline record that it cannot convert
/// without a word, so the object would get the default instead. Empty text and <c>$null</c> mean "not given", a word of the
/// type is taken, anything else is an error. No message quotes the value: a shifted column could put a password there.
/// </summary>
internal abstract class AdmCellAttribute(string messageKey) : ArgumentTransformationAttribute
{
    public sealed override object? Transform(EngineIntrinsics engineIntrinsics, object? inputData)
    {
        var value = inputData is PSObject wrapped ? wrapped.BaseObject : inputData;
        if (value is null)
        {
            // $null too means not given: ConvertFrom-Csv gives it for a trailing empty field, and a switch would take it as set.
            return NotGiven;
        }

        if (value is not string text)
        {
            return inputData;
        }

        text = text.Trim();
        if (text.Length == 0)
        {
            return NotGiven;
        }

        return Read(text) ?? throw new ArgumentTransformationMetadataException(
            AdmText.Get(engineIntrinsics.Host.CurrentUICulture, messageKey));
    }

    /// <summary>What empty text and <c>$null</c> mean.</summary>
    private protected virtual object? NotGiven => null;

    /// <summary>The value of the parameter that <paramref name="text"/> (trimmed, not empty) stands for, or null.</summary>
    private protected abstract object? Read(string text);

    /// <summary><c>True</c>, <c>False</c>, <c>1</c> or <c>0</c>, whatever the case.</summary>
    private protected static bool? ReadYesNo(string text) =>
        text.Equals(bool.TrueString, StringComparison.OrdinalIgnoreCase) || text == "1" ? true
        : text.Equals(bool.FalseString, StringComparison.OrdinalIgnoreCase) || text == "0" ? false
        : null;
}

/// <summary>A yes/no parameter (<c>bool?</c>).</summary>
internal sealed class AdmYesNoCellAttribute() : AdmCellAttribute(AdmText.Keys.PlanCellYesNo)
{
    private protected override object? Read(string text) => ReadYesNo(text);
}

/// <summary>A switch: <c>True</c> turns it on, <c>False</c>, <c>$null</c> and empty text leave it off.</summary>
internal sealed class AdmSwitchCellAttribute() : AdmCellAttribute(AdmText.Keys.PlanCellYesNo)
{
    private protected override object? NotGiven => new SwitchParameter(false);

    private protected override object? Read(string text) => ReadYesNo(text) is { } on ? new SwitchParameter(on) : null;
}

/// <summary>A whole number (<c>int?</c>).</summary>
internal sealed class AdmNumberCellAttribute() : AdmCellAttribute(AdmText.Keys.PlanCellNumber)
{
    private protected override object? Read(string text) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : null;
}

/// <summary><c>-GroupCategory</c>: its two names; empty text is the default.</summary>
internal sealed class AdmGroupCategoryCellAttribute() : AdmCellAttribute(AdmText.Keys.PlanCellGroupCategory)
{
    private protected override object? NotGiven => AdmGroupCategory.Security;

    private protected override object? Read(string text) =>
        text.Equals(nameof(AdmGroupCategory.Security), StringComparison.OrdinalIgnoreCase) ? AdmGroupCategory.Security
        : text.Equals(nameof(AdmGroupCategory.Distribution), StringComparison.OrdinalIgnoreCase) ? AdmGroupCategory.Distribution
        : null;
}

/// <summary><c>-OtherAttributes</c>: a cell is text, never a hashtable, so only empty text is taken.</summary>
internal sealed class AdmTableCellAttribute() : AdmCellAttribute(AdmText.Keys.PlanCellTable)
{
    private protected override object? Read(string text) => null;
}
