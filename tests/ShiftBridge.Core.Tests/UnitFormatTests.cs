using System.Globalization;
using ShiftBridge.Core.Localization;

namespace ShiftBridge.Core.Tests;

/// <summary>Unités affichées (E4) : conversions et textes, en culture invariante pour ne pas dépendre de la machine.</summary>
public class UnitFormatTests
{
    private static T Invariant<T>(Func<T> body)
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try { return body(); }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    [Theory]
    [InlineData(null, "auto")]
    [InlineData("", "auto")]
    [InlineData(" Metric ", "metric")]
    [InlineData("IMPERIAL", "imperial")]
    [InlineData("parsecs", "auto")]
    public void Settings_are_normalised(string? setting, string expected) => Assert.Equal(expected, UnitFormat.Normalize(setting));

    [Fact]
    public void Explicit_settings_resolve_whatever_the_region()
    {
        Assert.Equal(UnitSystem.Metric, UnitFormat.Resolve("metric"));
        Assert.Equal(UnitSystem.Imperial, UnitFormat.Resolve("imperial"));
    }

    [Fact]
    public void Speeds_are_shown_in_kmh_or_mph()
    {
        Assert.Equal("36.0 km/h", Invariant(() => UnitFormat.Speed(10, UnitSystem.Metric)));
        Assert.Equal("22.4 mph", Invariant(() => UnitFormat.Speed(10, UnitSystem.Imperial)));
    }

    [Theory]
    [InlineData(75.0)]
    [InlineData(8.4)]
    [InlineData(120.5)]
    public void Weights_round_trip_through_pounds(double kg)
    {
        double lb = UnitFormat.KgToDisplay(kg, UnitSystem.Imperial);
        Assert.Equal(kg, UnitFormat.DisplayToKg(lb, UnitSystem.Imperial), 9);
        Assert.Equal(kg, UnitFormat.KgToDisplay(kg, UnitSystem.Metric));
        Assert.Equal(kg, UnitFormat.DisplayToKg(kg, UnitSystem.Metric));
    }

    [Fact]
    public void Weight_texts_use_tenths_of_a_kilo_or_whole_pounds()
    {
        Assert.Equal("75.5", Invariant(() => UnitFormat.WeightText(75.5, UnitSystem.Metric)));
        Assert.Equal("75", Invariant(() => UnitFormat.WeightText(75, UnitSystem.Metric)));
        Assert.Equal("166", Invariant(() => UnitFormat.WeightText(75.5, UnitSystem.Imperial)));
        Assert.Equal("kg", UnitFormat.WeightUnit(UnitSystem.Metric));
        Assert.Equal("lb", UnitFormat.WeightUnit(UnitSystem.Imperial));
    }

    [Fact]
    public void Development_is_shown_in_metres_or_gear_inches()
    {
        // 34×14 sur une roue de 2,105 m : rapport 2,43 → 5,1 m ; diamètre 0,670 m = 26,4 in → 64 in.
        double ratio = 34.0 / 14;
        Assert.Equal("5.1 m", Invariant(() => UnitFormat.Development(ratio, 2.105, UnitSystem.Metric)));
        Assert.Equal("64 in", Invariant(() => UnitFormat.Development(ratio, 2.105, UnitSystem.Imperial)));
    }

    [Theory]
    [InlineData(0, 2.1)]
    [InlineData(2.0, 0)]
    [InlineData(double.NaN, 2.1)]
    public void An_unknown_ratio_or_wheel_gives_no_development(double ratio, double wheel) =>
        Assert.Equal("", UnitFormat.Development(ratio, wheel, UnitSystem.Metric));
}
