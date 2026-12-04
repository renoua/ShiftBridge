using ShiftBridge.Core;
using ShiftBridge.Core.Localization;
using ShiftBridge.Core.Trainer;
using ShiftBridge.Platform.Trainer;
using ShiftBridge.Presentation;

namespace ShiftBridge.Core.Tests;

public class HealthTests
{
    private static readonly DateTime T0 = new(2026, 1, 1, 18, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Session_runs_from_the_first_to_the_last_activity()
    {
        var s = new SessionStats();
        s.AddReconnection();                     // avant toute activité : pas de séance
        s.AddPower(0, T0);
        Assert.Null(s.Snapshot());

        s.AddShift(T0);
        s.AddPower(100, T0.AddMinutes(1));
        s.AddPower(201, T0.AddMinutes(2));
        s.AddPower(0, T0.AddMinutes(10));        // à l'arrêt : ne prolonge pas
        s.AddReconnection();

        Assert.Equal(new SessionSnapshot(TimeSpan.FromMinutes(2), 1, 1, 150), s.Snapshot());
    }

    [Fact]
    public void A_long_pause_opens_a_new_session_and_rearms_battery_alerts()
    {
        var s = new SessionStats();
        s.AddShift(T0);
        Assert.True(s.TryAlertBattery("AA"));
        Assert.False(s.TryAlertBattery("AA"));
        Assert.True(s.TryAlertBattery("BB"));

        s.AddShift(T0 + SessionStats.IdleGap);   // pile à la limite : même séance
        Assert.Equal(2, s.Snapshot()!.Shifts);
        s.AddShift(T0 + SessionStats.IdleGap + SessionStats.IdleGap + TimeSpan.FromSeconds(1));
        Assert.Equal(new SessionSnapshot(TimeSpan.Zero, 1, 0, null), s.Snapshot());
        Assert.True(s.TryAlertBattery("AA"));
    }

    [Fact]
    public void Session_line_lists_only_what_happened()
    {
        Assert.Equal("", SessionText.Describe(null));
        var line = SessionText.Describe(new SessionSnapshot(TimeSpan.FromMinutes(72), 84, 2, 185));
        Assert.Contains("1 h 12", line);
        Assert.Contains("84", line);
        Assert.Contains("185 W", line);
        Assert.DoesNotContain(Loc.Plural(0, Strings.Session_Reconnects_One, Strings.Session_Reconnects_Many),
            SessionText.Describe(new SessionSnapshot(TimeSpan.FromMinutes(5), 1, 0, null)));
    }

    [Theory]
    [InlineData(45, "45 s")]
    [InlineData(12 * 60 + 59, "12 min")]
    [InlineData(65 * 60, "1 h 05")]
    public void Outage_durations_are_short(int seconds, string expected) =>
        Assert.Equal(expected, TrainerOutage.Duration(TimeSpan.FromSeconds(seconds)));

    [Theory]
    [InlineData(RelocateOutcome.None)]
    [InlineData(RelocateOutcome.NotFound)]
    [InlineData(RelocateOutcome.SameAddress)]
    [InlineData(RelocateOutcome.Ambiguous)]
    public void Outage_text_gives_duration_attempts_and_the_matching_advice(RelocateOutcome outcome)
    {
        var text = TrainerOutage.Describe(TimeSpan.FromMinutes(3), 7, outcome);
        Assert.Contains("3 min", text);
        Assert.Contains("7", text);
        Assert.EndsWith(TrainerOutage.Advice(outcome), text);
    }

    [Fact]
    public void Compatibility_text_covers_control_gears_features_and_hidden_services()
    {
        var full = MainViewModel.DescribeCompatibility(new TrainerCompatibility(TrainerControl.Ftms,
            new FtmsFeatures(1u << 1, 1u << 13), OffersZwiftShifting: true, NativeActive: false, ["0x180A"]));
        Assert.Contains(Strings.Compat_ControlFtms, full);
        Assert.Contains(Strings.Compat_NativeUnused, full);
        Assert.Contains(Loc.Fmt(Strings.Compat_Features, Strings.Compat_Yes, Strings.Compat_No, Strings.Compat_Yes), full);
        Assert.Contains("0x180A", full);

        var none = MainViewModel.DescribeCompatibility(new TrainerCompatibility(TrainerControl.None, null, false, false, []));
        Assert.Equal(Strings.Compat_ControlNone + Environment.NewLine + Strings.Compat_FeaturesUnknown, none);
    }

    [Fact]
    public void A_machine_with_a_network_card_is_not_reported_offline_without_cause()
    {
        // Même source que la liste d'adresses affichée page Application : une adresse listée implique un réseau.
        if (LocalNetwork.GetIPv4Addresses().Count > 0) Assert.True(LocalNetwork.HasNetwork);
    }
}
