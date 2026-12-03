using System.Net;
using System.Net.Sockets;
using ShiftBridge.Core.Trainer;
using ShiftBridge.Platform.Obc;
using ShiftBridge.Platform.Trainer;
using Xunit;

namespace ShiftBridge.Core.Tests;

/// <summary>Les serveurs doivent répondre en IPv4 comme en IPv6 : Bonjour (Mac) annonce les deux familles d'adresses.</summary>
public class DualStackTests
{
    private static async Task ConnectBothAsync(int port)
    {
        foreach (var address in new[] { IPAddress.Loopback, IPAddress.IPv6Loopback })
        {
            using var client = new TcpClient(address.AddressFamily);
            await client.ConnectAsync(address, port).WaitAsync(TimeSpan.FromSeconds(3));
            Assert.True(client.Connected, $"{address}:{port}");
        }
    }

    [Fact]
    public async Task Obc_tcp_server_accepts_ipv4_and_ipv6()
    {
        await using var server = new ObcTcpServer("ShiftBridgeDual");
        await server.StartAsync();
        await ConnectBothAsync(server.Port);
    }

    [Fact]
    public async Task Obc_dircon_server_accepts_ipv4_and_ipv6()
    {
        await using var server = new DirConServer();
        await server.StartAsync();
        await ConnectBothAsync(server.Port);
    }

    [Fact]
    public async Task Trainer_proxy_accepts_ipv4_and_ipv6()
    {
        await using var proxy = new DirConTrainerProxy(new FakeTacxLink(), new VirtualShiftingModel(), name: "DualTest");
        await proxy.StartAsync();
        await ConnectBothAsync(proxy.Port);
    }

    [Fact]
    public void A_port_already_taken_in_ipv4_is_refused()
    {
        var other = new TcpListener(IPAddress.Any, 0);
        other.Start();
        try { Assert.Throws<SocketException>(() => TcpAccept.Listen(((IPEndPoint)other.LocalEndpoint).Port)); }
        finally { other.Stop(); }
    }
}
