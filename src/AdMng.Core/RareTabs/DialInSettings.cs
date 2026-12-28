using System.Globalization;
using AdMng.Core.ActiveDirectory;
using AdMng.Core.Batch;
using AdMng.Core.Model;

namespace AdMng.Core.RareTabs;

/// <summary>"Network access permission" of the Dial-in tab: <c>msNPAllowDialin</c>.</summary>
public enum DialInAccess
{
    /// <summary>The attribute is absent: the NPS network policy decides.</summary>
    ControlThroughPolicy,

    /// <summary><c>TRUE</c>.</summary>
    Allow,

    /// <summary><c>FALSE</c>.</summary>
    Deny,
}

/// <summary>"Callback options": <c>msRADIUSServiceType</c> and <c>msRADIUSCallbackNumber</c>.</summary>
public enum CallbackMode
{
    None,

    /// <summary>Service type 4, no number.</summary>
    SetByCaller,

    /// <summary>Service type 4 and the number.</summary>
    Always,
}

/// <summary>
/// The dial-in attributes of a user or computer (docs/dev/p6-aduc-tabs.md 3.1): read from an object
/// (<see cref="Read"/>), and the operations that turn what was read into an edited copy (<see cref="OperationsTo"/>,
/// which writes nothing for a part that did not change).
/// </summary>
public sealed record DialInSettings
{
    /// <summary>The <c>msRADIUSServiceType</c> of a callback ("Callback Framed").</summary>
    public const int CallbackServiceType = 4;

    /// <summary>The attributes <see cref="Read"/> needs.</summary>
    public static IReadOnlyList<string> Attributes { get; } =
        [Attr.AllowDialin, Attr.RadiusServiceType, Attr.RadiusCallbackNumber, Attr.RadiusFramedIpAddress, Attr.RadiusFramedRoute];

    public DialInAccess Access { get; init; }

    public CallbackMode Callback { get; init; }

    /// <summary>Meaningful with <see cref="CallbackMode.Always"/>.</summary>
    public string CallbackNumber { get; init; } = string.Empty;

    /// <summary>The stored <c>msRADIUSServiceType</c> (not edited by itself: <see cref="Callback"/> decides what is written).</summary>
    public int? ServiceType { get; init; }

    /// <summary>"Assign static IP address"; null = none.</summary>
    public FramedIpv4Address? StaticAddress { get; init; }

    public IReadOnlyList<FramedRoute> Routes { get; init; } = [];

    /// <summary><see cref="CallbackMode.Always"/> without a number: the edit cannot be written.</summary>
    public bool IsCallbackNumberMissing => Callback == CallbackMode.Always && string.IsNullOrWhiteSpace(CallbackNumber);

    /// <summary>
    /// The settings of an object read with <see cref="Attributes"/>. A callback number means "always"; otherwise service type 4
    /// means "set by caller"; otherwise there is no callback.
    /// </summary>
    public static DialInSettings Read(DirectoryObject obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        var number = obj.GetString(Attr.RadiusCallbackNumber) ?? string.Empty;
        var serviceType = obj.GetInt32(Attr.RadiusServiceType);
        return new DialInSettings
        {
            Access = obj.GetBoolean(Attr.AllowDialin) switch
            {
                true => DialInAccess.Allow,
                false => DialInAccess.Deny,
                null => DialInAccess.ControlThroughPolicy,
            },
            Callback = number.Length > 0 ? CallbackMode.Always
                : serviceType == CallbackServiceType ? CallbackMode.SetByCaller
                : CallbackMode.None,
            CallbackNumber = number,
            ServiceType = serviceType,
            StaticAddress = FramedIpv4Address.FromStored(obj.GetString(Attr.RadiusFramedIpAddress)),
            Routes = [.. obj.GetStrings(Attr.RadiusFramedRoute).Select(FramedRoute.Parse)],
        };
    }

    /// <summary>
    /// The operations that change these settings (as read) into <paramref name="edited"/>. A part that did not change writes
    /// nothing, so an inconsistent state of the directory stays until the operator edits that part.
    /// </summary>
    /// <exception cref="InvalidOperationException">The callback changed to "always" without a number.</exception>
    public IReadOnlyList<SetValuesOperation> OperationsTo(DialInSettings edited)
    {
        ArgumentNullException.ThrowIfNull(edited);
        var operations = new List<SetValuesOperation>();
        if (edited.Access != Access)
        {
            operations.Add(new SetValuesOperation(Attr.AllowDialin, edited.Access switch
            {
                DialInAccess.Allow => ["TRUE"],
                DialInAccess.Deny => ["FALSE"],
                _ => [],
            }));
        }

        if (edited.Callback != Callback
            || (edited.Callback == CallbackMode.Always && !string.Equals(edited.CallbackNumber, CallbackNumber, StringComparison.Ordinal)))
        {
            AddCallback(operations, edited);
        }

        if (edited.StaticAddress != StaticAddress)
        {
            operations.Add(new SetValuesOperation(Attr.RadiusFramedIpAddress, edited.StaticAddress is { } address
                ? [address.StoredValue.ToString(CultureInfo.InvariantCulture)]
                : []));
        }

        if (!edited.Routes.Select(r => r.Text).Order(StringComparer.Ordinal).SequenceEqual(Routes.Select(r => r.Text).Order(StringComparer.Ordinal)))
        {
            operations.Add(new SetValuesOperation(Attr.RadiusFramedRoute, [.. edited.Routes.Select(r => r.Text)]));
        }

        return operations;
    }

    private void AddCallback(List<SetValuesOperation> operations, DialInSettings edited)
    {
        string[] serviceType = [CallbackServiceType.ToString(CultureInfo.InvariantCulture)];
        switch (edited.Callback)
        {
            case CallbackMode.SetByCaller:
                operations.Add(new SetValuesOperation(Attr.RadiusServiceType, serviceType));
                operations.Add(new SetValuesOperation(Attr.RadiusCallbackNumber, []));
                break;

            case CallbackMode.Always:
                if (edited.IsCallbackNumberMissing)
                {
                    throw new InvalidOperationException("A callback number is required.");
                }

                operations.Add(new SetValuesOperation(Attr.RadiusServiceType, serviceType));
                operations.Add(new SetValuesOperation(Attr.RadiusCallbackNumber, [edited.CallbackNumber.Trim()]));
                break;

            default:
                operations.Add(new SetValuesOperation(Attr.RadiusCallbackNumber, []));

                // Another service type is not a callback setting; it is left alone.
                if (ServiceType == CallbackServiceType)
                {
                    operations.Add(new SetValuesOperation(Attr.RadiusServiceType, []));
                }

                break;
        }
    }
}
