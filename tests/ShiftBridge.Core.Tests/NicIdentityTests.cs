using ShiftBridge.Platform.Obc;

namespace ShiftBridge.Core.Tests;

public class NicIdentityTests
{
    [Fact]
    public void NicIdentity_donne_toujours_six_octets_et_distingue_le_proxy()
    {
        var server = DirConServer.NicIdentity();
        var proxy = DirConServer.NicIdentity(variant: 1);

        Assert.Equal(12, server.Serial.Length);
        Assert.Equal(17, server.Mac.Length);
        Assert.NotEqual(server.Serial, proxy.Serial);
    }
}
