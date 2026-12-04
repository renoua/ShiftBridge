using ShiftBridge.Platform.Trainer;

namespace ShiftBridge.Core.Tests;

public class DirConRelocatorTests
{
    private static DiscoveredTrainer T(string name, string host = "10.0.0.2", int port = 36866, string? mac = null) =>
        new(name, host, port, mac is null ? [] : new Dictionary<string, string> { ["mac-address"] = mac });

    private static Dictionary<string, string> Mac(string mac) => new() { ["mac-address"] = mac };

    [Fact]
    public void Finds_by_mac_even_if_renamed()
    {
        var found = DirConRelocator.Find([T("A", mac: "11"), T("B", mac: "22")], "ancien nom", Mac("22"));
        Assert.Equal("B", found?.Name);
    }

    [Fact]
    public void Same_name_with_another_mac_is_another_device() =>
        Assert.Null(DirConRelocator.Find([T("KICKR", mac: "11")], "KICKR", Mac("22")));

    [Fact]
    public void Finds_by_name_without_txt() =>
        Assert.Equal("KICKR 1", DirConRelocator.Find([T("KICKR 2"), T("KICKR 1")], "KICKR 1", null)?.Name);

    [Fact]
    public void A_known_trainer_is_never_replaced_by_the_only_visible_one() =>
        Assert.Null(DirConRelocator.Find([T("KICKR 2")], "KICKR 1", null));

    [Fact]
    public void Without_identity_takes_the_only_trainer_and_ignores_our_own_adverts() =>
        Assert.Equal("KICKR", DirConRelocator.Find([T("ShiftBridge Trainer"), T("KICKR")], "", null)?.Name);

    [Fact]
    public void Without_identity_and_several_trainers_finds_nothing() =>
        Assert.Null(DirConRelocator.Find([T("A"), T("B")], "", null));

    [Fact]
    public async Task Reconnects_at_the_new_address_after_the_old_one_is_refused()
    {
        int alive = 1000;
        var relocator = new DirConRelocator("10.0.0.2", 1000, "KICKR", null,
            (_, port, _) => port == alive
                ? Task.FromResult<ITrainerLink>(new FakeLink())
                : Task.FromException<ITrainerLink>(new IOException("connexion refusée")),
            () => Task.FromResult(new List<DiscoveredTrainer> { T("KICKR", port: alive) }),
            browseInterval: TimeSpan.Zero);
        var links = new List<ITrainerLink>();
        await using var link = new ReconnectingTrainerLink(async ct =>
        {
            var l = await relocator.ConnectAsync(ct);
            lock (links) links.Add(l);
            return l;
        }, initialDelay: TimeSpan.FromMilliseconds(10), maxDelay: TimeSpan.FromMilliseconds(20), silenceTimeout: TimeSpan.FromMinutes(5));
        var moves = new List<int>();
        relocator.Moved += (_, port) => moves.Add(port);
        await link.ConnectAsync();

        alive = 2000; // le trainer redémarre sur un autre port
        ((FakeLink)links[0]).Drop();

        var end = Environment.TickCount64 + 4000;
        while (link.ReconnectCount == 0 && Environment.TickCount64 < end) await Task.Delay(10);
        Assert.Equal(1, link.ReconnectCount);
        Assert.Equal(2000, relocator.Port);
        Assert.Equal([2000], moves);
    }

    [Fact]
    public async Task Does_not_search_again_before_the_interval()
    {
        int searches = 0;
        var relocator = new DirConRelocator("10.0.0.2", 1000, "KICKR", null,
            (_, _, _) => Task.FromException<ITrainerLink>(new IOException("connexion refusée")),
            () => { searches++; return Task.FromResult(new List<DiscoveredTrainer>()); });

        await Assert.ThrowsAsync<IOException>(() => relocator.ConnectAsync(default));
        await Assert.ThrowsAsync<IOException>(() => relocator.ConnectAsync(default));
        Assert.Equal(1, searches);
    }

    [Theory]
    [InlineData("", RelocateOutcome.NotFound, "introuvable")]
    [InlineData("KICKR@1000", RelocateOutcome.SameAddress, "un autre appareil")]
    [InlineData("KICKR@2000,KICKR@3000", RelocateOutcome.Ambiguous, "Plusieurs trainers")]
    public async Task The_search_result_is_kept_and_logged_once(string seen, RelocateOutcome expected, string message)
    {
        var found = seen.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Split('@')).Select(p => T(p[0], port: int.Parse(p[1]))).ToList();
        var relocator = new DirConRelocator("10.0.0.2", 1000, "KICKR", null,
            (_, _, _) => Task.FromException<ITrainerLink>(new IOException("connexion refusée")),
            () => Task.FromResult(found), browseInterval: TimeSpan.Zero);
        var logs = new List<string>();
        relocator.Log += logs.Add;

        for (int i = 0; i < 3; i++) await Assert.ThrowsAsync<IOException>(() => relocator.ConnectAsync(default));

        Assert.Equal(expected, relocator.LastOutcome);
        Assert.Contains(message, Assert.Single(logs));
    }

    [Fact]
    public async Task A_connection_timeout_does_not_stop_the_reconnect_loop()
    {
        int attempt = 0;
        var links = new List<FakeLink>();
        await using var link = new ReconnectingTrainerLink(_ =>
        {
            if (Interlocked.Increment(ref attempt) == 2) throw new OperationCanceledException(); // délai de connexion dépassé
            var l = new FakeLink();
            lock (links) links.Add(l);
            return Task.FromResult<ITrainerLink>(l);
        }, initialDelay: TimeSpan.FromMilliseconds(10), maxDelay: TimeSpan.FromMilliseconds(20), silenceTimeout: TimeSpan.FromMinutes(5));
        await link.ConnectAsync();
        links[0].Drop();

        var end = Environment.TickCount64 + 4000;
        while (link.ReconnectCount == 0 && Environment.TickCount64 < end) await Task.Delay(10);
        Assert.Equal(1, link.ReconnectCount);
    }
}
