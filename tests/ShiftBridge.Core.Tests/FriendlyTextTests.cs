using System.Net.Sockets;
using ShiftBridge.Core.Localization;
using ShiftBridge.Core.Trainer;
using ShiftBridge.Platform.Ble;
using ShiftBridge.Platform.Trainer;
using ShiftBridge.Presentation;

namespace ShiftBridge.Core.Tests;

/// <summary>Textes destinés à l'utilisateur : erreurs traduites en consignes (D14), signal et capacités en clair (D15).</summary>
public class FriendlyTextTests
{
    [Fact]
    public void Socket_and_timeout_errors_become_instructions()
    {
        Assert.Equal(Strings.Err_TrainerUnreachable, FriendlyErrors.ForTrainer(new SocketException((int)SocketError.ConnectionRefused)));
        Assert.Equal(Strings.Err_TrainerUnreachable, FriendlyErrors.ForTrainer(new IOException("x", new SocketException((int)SocketError.HostUnreachable))));
        Assert.Equal(Strings.Err_TrainerTimeout, FriendlyErrors.ForTrainer(new AggregateException(new TimeoutException())));
        Assert.Equal(Strings.Err_HrTimeout, FriendlyErrors.ForHeartRate(new TimeoutException()));
        Assert.Equal(Strings.Err_BtPermission, FriendlyErrors.ForHeartRate(new UnauthorizedAccessException()));
    }

    [Fact]
    public void Messages_already_written_for_the_user_pass_through()
    {
        Assert.Equal(Strings.Err_TrainerNotFound, FriendlyErrors.ForTrainer(new IOException(Strings.Err_TrainerNotFound)));
    }

    [Theory]
    [InlineData(0, "")]
    [InlineData(-50, "fort")]
    [InlineData(-72, "moyen")]
    [InlineData(-90, "faible")]
    public void Bluetooth_trainers_show_a_plain_signal_level(short rssi, string expected)
    {
        var t = new DiscoveredBleTrainer(new BleDeviceId(1UL), "KICKR", rssi, TrainerProtocols.Ftms);
        if (expected.Length == 0) Assert.Equal("", t.RssiText);
        else Assert.Contains(expected, t.RssiText);
        Assert.DoesNotContain("FTMS", t.ProtocolText);
        Assert.DoesNotContain("dBm", t.ToString());
    }
}
