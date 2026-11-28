using ShiftBridge.Core.Config;
using ShiftBridge.Core.Input;
using ShiftBridge.Core.Mapping;
using ShiftBridge.Core.Obc;
using ShiftBridge.Platform;

namespace ShiftBridge.Core.Tests;

public class AppProfileTests
{
    private static async Task Until(Func<bool> cond, int ms = 3000)
    {
        var end = Environment.TickCount64 + ms;
        while (!cond()) { if (Environment.TickCount64 > end) throw new TimeoutException(); await Task.Delay(10); }
    }

    private static void Tap(BridgeService bridge, PhysicalButton button)
    {
        bridge.InjectEvents([new ButtonEvent(button, true)]);
        bridge.InjectEvents([new ButtonEvent(button, false)]);
    }

    private static byte[] Press(ObcButtonId id) => [0x01, (byte)id, 1];

    [Theory]
    [InlineData("TrainingPeaks Virtual", "trainingpeaks virtual")]
    [InlineData("  Zwift ", "zwift")]
    [InlineData(null, "")]
    [InlineData("   ", "")]
    public void App_keys_ignore_case_and_surrounding_spaces(string? appId, string expected) =>
        Assert.Equal(expected, AppProfileKey.Normalize(appId));

    [Fact]
    public async Task The_apps_profile_is_used_while_it_is_connected_and_the_default_one_otherwise()
    {
        await using var bridge = new BridgeService(new AppConfig());
        var app = new FakeTransport("appli");
        await bridge.AddTransportAsync(app);

        // Profil par défaut : « Retour » (RightB). Profil de l'appli : « Emote ».
        string key = bridge.CreateAppProfile("TrainingPeaks Virtual")!;
        bridge.GetProfile(key).Bindings[PhysicalButton.RightB] = new ButtonBinding { Actions = [ObcButtonId.Emote] };

        app.RaiseAppInfo(new ObcAppInfo(" TRAININGPEAKS virtual ", "1", []));
        Assert.Equal(key, bridge.ActiveProfileKey);
        Assert.Equal("TRAININGPEAKS virtual", bridge.ConnectedAppId);
        Tap(bridge, PhysicalButton.RightB);
        await Until(() => app.Sent.Count == 2);
        Assert.Equal(Press(ObcButtonId.Emote), app.Sent.First());

        app.Disconnect();
        Assert.Equal("", bridge.ActiveProfileKey);
        Assert.Same(bridge.DefaultProfile, bridge.Profile);
        Tap(bridge, PhysicalButton.RightB);
        await Until(() => app.Sent.Count == 4);
        Assert.Equal(Press(ObcButtonId.Back), app.Sent.ToArray()[2]);
    }

    [Fact]
    public async Task An_app_without_a_profile_uses_the_default_profile()
    {
        await using var bridge = new BridgeService(new AppConfig());
        var app = new FakeTransport("appli");
        await bridge.AddTransportAsync(app);
        bridge.CreateAppProfile("Zwift");

        app.RaiseAppInfo(new ObcAppInfo("MyWhoosh", "1", []));
        Assert.Equal("", bridge.ActiveProfileKey);
        Assert.Same(bridge.DefaultProfile, bridge.Profile);
        Assert.Equal("MyWhoosh", bridge.ConnectedAppId);
    }

    [Fact]
    public async Task Creating_a_profile_for_the_connected_app_activates_it_at_once_and_copies_the_default()
    {
        await using var bridge = new BridgeService(new AppConfig());
        var app = new FakeTransport("appli");
        await bridge.AddTransportAsync(app);
        app.RaiseAppInfo(new ObcAppInfo("Zwift", "1", []));
        int changes = 0;
        bridge.ActiveProfileChanged += () => changes++;

        string key = bridge.CreateAppProfile("Zwift")!;

        Assert.Equal("zwift", key);
        Assert.Equal(key, bridge.ActiveProfileKey);
        Assert.NotSame(bridge.DefaultProfile, bridge.Profile);
        Assert.Equal(bridge.DefaultProfile.Bindings.Count, bridge.Profile.Bindings.Count); // copie du profil par défaut
        Assert.Equal("Zwift", bridge.Profile.Name);
        Assert.True(changes >= 1);

        // Modifier le profil de l'appli ne touche pas au profil par défaut.
        bridge.Profile.Bindings.Remove(PhysicalButton.RightB);
        Assert.True(bridge.DefaultProfile.Bindings.ContainsKey(PhysicalButton.RightB));
    }

    [Fact]
    public async Task Deleting_the_active_profile_falls_back_to_the_default_one()
    {
        await using var bridge = new BridgeService(new AppConfig());
        var app = new FakeTransport("appli");
        await bridge.AddTransportAsync(app);
        string key = bridge.CreateAppProfile("Zwift")!;
        app.RaiseAppInfo(new ObcAppInfo("Zwift", "1", []));
        Assert.Equal(key, bridge.ActiveProfileKey);

        bridge.RemoveAppProfile(key);

        Assert.Equal("", bridge.ActiveProfileKey);
        Assert.Same(bridge.DefaultProfile, bridge.Profile);
        Assert.Empty(bridge.AppProfiles);
    }

    [Fact]
    public async Task Resetting_a_profile_restores_the_original_keys_and_keeps_its_name()
    {
        await using var bridge = new BridgeService(new AppConfig());
        string key = bridge.CreateAppProfile("Zwift")!;
        bridge.GetProfile(key).Bindings.Clear();

        bridge.ResetProfile(key);

        var profile = bridge.GetProfile(key);
        Assert.Equal("Zwift", profile.Name);
        Assert.Equal(Profile.ZwiftLike().Bindings.Count, profile.Bindings.Count);
    }

    [Fact]
    public async Task Resetting_the_default_profile_replaces_it_and_keeps_it_active()
    {
        await using var bridge = new BridgeService(new AppConfig());
        bridge.Profile.Bindings.Clear();

        bridge.ResetProfile("");

        Assert.Same(bridge.DefaultProfile, bridge.Profile);
        Assert.Same(bridge.Config.Profile, bridge.DefaultProfile);
        Assert.Equal(Profile.ZwiftLike().Bindings.Count, bridge.Profile.Bindings.Count);
    }

    [Fact]
    public void App_profiles_are_saved_and_an_old_config_without_them_still_loads()
    {
        string path = Path.Combine(Path.GetTempPath(), $"shiftbridge-test-{Guid.NewGuid():N}.json");
        try
        {
            var config = new AppConfig();
            var profile = Profile.ZwiftLike();
            profile.Name = "Zwift";
            profile.Bindings[PhysicalButton.RightA] = new ButtonBinding { Actions = [ObcButtonId.Emote] };
            config.AppProfiles["zwift"] = profile;
            ConfigStore.Save(config, path);

            var back = ConfigStore.Load(path);
            Assert.Equal([ObcButtonId.Emote], back.AppProfiles["zwift"].Bindings[PhysicalButton.RightA].Actions);
            Assert.Equal("Zwift", back.AppProfiles["zwift"].Name);

            File.WriteAllText(path, """{ "GearCount": 20 }"""); // config d'une version précédente
            var old = ConfigStore.Load(path);
            Assert.NotNull(old.AppProfiles);
            Assert.Empty(old.AppProfiles);
            Assert.Equal(20, old.GearCount);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Hand_edited_profile_keys_are_normalised_and_empty_ones_dropped()
    {
        string path = Path.Combine(Path.GetTempPath(), $"shiftbridge-test-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, """
                { "AppProfiles": { " Zwift ": { "Name": "Zwift", "Bindings": null }, "  ": { "Name": "vide" }, "Nul": null } }
                """);
            var c = ConfigStore.Load(path);
            Assert.Equal(["zwift"], c.AppProfiles.Keys.ToArray());
            Assert.NotNull(c.AppProfiles["zwift"].Bindings);
        }
        finally { File.Delete(path); }
    }

    // ---------- Réglages du trainer par appli (E5) ----------

    private static async Task<(BridgeService Bridge, FakeTransport App, string Key)> WithTrainerProfile(AppConfig config, TrainerOverrides overrides)
    {
        var bridge = new BridgeService(config);
        var app = new FakeTransport("appli");
        await bridge.AddTransportAsync(app);
        string key = bridge.CreateAppProfile("Zwift")!;
        bridge.SetProfileTrainer(key, overrides);
        return (bridge, app, key);
    }

    [Fact]
    public async Task An_apps_trainer_settings_apply_while_it_is_connected_and_the_general_ones_come_back_after()
    {
        var config = new AppConfig { GearCount = 24, ChainringTeeth = 34, CogTeeth = 14, AppHandlesShifting = false };
        var (bridge, app, _) = await WithTrainerProfile(config,
            new TrainerOverrides { GearCount = 12, ChainringTeeth = 50, CogTeeth = 17, AppHandlesShifting = true });
        await using var _b = bridge;

        // Profil par défaut actif : réglages généraux.
        Assert.Equal(24, bridge.Gear.GearCount);
        Assert.Null(bridge.TrainerSettingsProfileName);

        app.RaiseAppInfo(new ObcAppInfo("Zwift", "1", []));
        await Until(() => bridge.AppHandlesShifting);
        Assert.Equal(12, bridge.Gear.GearCount);
        Assert.Equal(new ShiftBridge.Core.Trainer.Drivetrain(50, 17), bridge.Drivetrain);
        Assert.True(bridge.AppHandlesShiftingSetting);
        Assert.Equal("Zwift", bridge.TrainerSettingsProfileName);

        app.Disconnect();
        await Until(() => !bridge.AppHandlesShifting);
        Assert.Equal(24, bridge.Gear.GearCount);
        Assert.Equal(new ShiftBridge.Core.Trainer.Drivetrain(34, 14), bridge.Drivetrain);
        Assert.Null(bridge.TrainerSettingsProfileName);
        // Les réglages généraux n'ont pas bougé.
        Assert.Equal(24, config.GearCount);
        Assert.False(config.AppHandlesShifting);
    }

    [Fact]
    public async Task Trainer_setters_write_to_the_active_profile_only_for_what_it_overrides()
    {
        var config = new AppConfig { GearCount = 24, ChainringTeeth = 34, CogTeeth = 14, AppHandlesShifting = false };
        var (bridge, app, key) = await WithTrainerProfile(config, new TrainerOverrides { GearCount = 12, AppHandlesShifting = false });
        await using var _b = bridge;
        app.RaiseAppInfo(new ObcAppInfo("Zwift", "1", []));
        Assert.Equal(12, bridge.Gear.GearCount);

        bridge.SetGearCount(16);                                       // remplacé par le profil
        bridge.SetDrivetrain(new ShiftBridge.Core.Trainer.Drivetrain(50, 17)); // non remplacé : réglage général
        await bridge.SetAppHandlesShiftingAsync(true);                 // remplacé par le profil

        var o = bridge.GetProfileTrainer(key)!;
        Assert.Equal(16, o.GearCount);
        Assert.True(o.AppHandlesShifting);
        Assert.Null(o.ChainringTeeth);
        Assert.Equal(24, config.GearCount);
        Assert.False(config.AppHandlesShifting);
        Assert.Equal(50, config.ChainringTeeth);
        Assert.Equal(17, config.CogTeeth);
        Assert.Equal(16, bridge.Gear.GearCount);
        Assert.True(bridge.AppHandlesShifting);
    }

    [Fact]
    public async Task Without_an_active_app_profile_the_setters_write_the_general_settings()
    {
        var config = new AppConfig { GearCount = 24 };
        var (bridge, _, key) = await WithTrainerProfile(config, new TrainerOverrides { GearCount = 12 });
        await using var _b = bridge;

        bridge.SetGearCount(18);

        Assert.Equal(18, config.GearCount);
        Assert.Equal(12, bridge.GetProfileTrainer(key)!.GearCount);
    }

    [Fact]
    public async Task Removing_a_profiles_trainer_settings_while_it_is_active_restores_the_general_ones()
    {
        var config = new AppConfig { GearCount = 24 };
        var (bridge, app, key) = await WithTrainerProfile(config, new TrainerOverrides { GearCount = 12 });
        await using var _b = bridge;
        app.RaiseAppInfo(new ObcAppInfo("Zwift", "1", []));
        Assert.Equal(12, bridge.Gear.GearCount);

        bridge.SetProfileTrainer(key, null);

        Assert.Equal(24, bridge.Gear.GearCount);
        Assert.Null(bridge.GetProfileTrainer(key));
        Assert.Null(bridge.TrainerSettingsProfileName);
    }
}

public class AppProfileOverDirConTests
{
    [Fact]
    public async Task A_real_dircon_session_makes_the_app_known_to_the_bridge()
    {
        await using var bridge = new BridgeService(new AppConfig());
        var dircon = new ShiftBridge.Platform.Obc.DirConServer();
        await bridge.AddTransportAsync(dircon);
        var changes = new List<string>();
        bridge.ActiveProfileChanged += () => changes.Add(bridge.ConnectedAppId);

        using var client = new System.Net.Sockets.TcpClient();
        await client.ConnectAsync("127.0.0.1", dircon.Port);
        var s = client.GetStream();
        // Séquence réelle de TPV : activation des notifications, puis App Info.
        await s.WriteAsync(new ShiftBridge.Core.DirCon.DirConPacket(0x05, 1, 0, [.. ShiftBridge.Core.DirCon.DirConPacket.UuidBytes(ShiftBridge.Platform.Obc.ObcGattUuids.ButtonState)]).Encode());
        var info = ObcMessages.EncodeAppInfo(new ObcAppInfo("trainingpeaks", "3.0", []));
        await s.WriteAsync(new ShiftBridge.Core.DirCon.DirConPacket(0x04, 2, 0, [.. ShiftBridge.Core.DirCon.DirConPacket.UuidBytes(ShiftBridge.Platform.Obc.ObcGattUuids.AppInfo), .. info]).Encode());

        var end = Environment.TickCount64 + 3000;
        while (bridge.ConnectedAppId.Length == 0 && Environment.TickCount64 < end) await Task.Delay(10);
        await Task.Delay(300); // laisse passer d'éventuelles notifications de clients tardives

        Assert.Equal("trainingpeaks", bridge.ConnectedAppId);
        Assert.Equal("trainingpeaks", bridge.ConnectedAppKey);
    }
}
