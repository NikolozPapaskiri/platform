using System.Globalization;
using Platform.Kernel.Contracts.Payments;

namespace Platform.Api.Storefront;

/// <summary>
/// How money and times are written on the storefront. Always the invariant culture: a page must not
/// change with the language of the server that renders it. Localised pages come with the real storefront.
/// </summary>
public static class DisplayText
{
    // ISO 4217 currencies whose minor unit is not a hundredth. Every other one in use has two decimals.
    private static readonly Dictionary<string, int> _decimals = new(StringComparer.Ordinal)
    {
        ["BIF"] = 0,
        ["CLP"] = 0,
        ["DJF"] = 0,
        ["GNF"] = 0,
        ["ISK"] = 0,
        ["JPY"] = 0,
        ["KMF"] = 0,
        ["KRW"] = 0,
        ["PYG"] = 0,
        ["RWF"] = 0,
        ["UGX"] = 0,
        ["VND"] = 0,
        ["VUV"] = 0,
        ["XAF"] = 0,
        ["XOF"] = 0,
        ["XPF"] = 0,
        ["BHD"] = 3,
        ["IQD"] = 3,
        ["JOD"] = 3,
        ["KWD"] = 3,
        ["LYD"] = 3,
        ["OMR"] = 3,
        ["TND"] = 3,
    };

    /// <summary>For example <c>25.00 GEL</c>, or <c>1,500 JPY</c>.</summary>
    public static string Price(Money price)
    {
        var decimals = _decimals.GetValueOrDefault(price.Currency, 2);
        var minorUnitsPerUnit = decimals switch { 0 => 1m, 3 => 1000m, _ => 100m };

        // decimal, not double: dividing by a power of ten is exact.
        return (price.AmountMinor / minorUnitsPerUnit).ToString("N" + decimals, CultureInfo.InvariantCulture) + " " + price.Currency;
    }

    /// <summary>For example <c>Saturday, 12 June 2027, 20:00</c>, in the time's own offset.</summary>
    public static string Time(DateTimeOffset time) =>
        time.ToString("dddd, d MMMM yyyy, HH:mm", CultureInfo.InvariantCulture);

    /// <summary>The machine-readable form for an HTML <c>time</c> element.</summary>
    public static string MachineTime(DateTimeOffset time) =>
        time.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);
}
