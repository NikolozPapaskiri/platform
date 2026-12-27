using System.Globalization;
using Platform.Api.Storefront;
using Platform.Kernel.Contracts.Payments;

namespace Platform.Ticketing.Tests.Storefront;

public sealed class DisplayTextTests
{
    [Theory]
    [InlineData(2500, "GEL", "25.00 GEL")]
    [InlineData(5, "EUR", "0.05 EUR")]
    [InlineData(123456789, "GEL", "1,234,567.89 GEL")]
    [InlineData(1500, "JPY", "1,500 JPY")]
    [InlineData(12345, "KWD", "12.345 KWD")]
    [InlineData(long.MaxValue, "GEL", "92,233,720,368,547,758.07 GEL")]
    public void Price_UsesTheCurrencysOwnDecimals(long minor, string currency, string expected) =>
        Assert.Equal(expected, DisplayText.Price(Money.Of(minor, currency)));

    [Fact]
    public void Text_DoesNotDependOnTheServersLanguage()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

            Assert.Equal("45.50 GEL", DisplayText.Price(Money.Of(4550, "GEL")));
            Assert.Equal(
                "Friday, 12 June 2099, 20:00",
                DisplayText.Time(new DateTimeOffset(2099, 6, 12, 20, 0, 0, TimeSpan.FromHours(4))));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
