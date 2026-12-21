using ShiftBridge.Core.Input;
using ShiftBridge.Core.Zwift;
using ShiftBridge.Presentation;

namespace ShiftBridge.Core.Tests;

public class ZwiftButtonRowsTests
{
    private static PhysicalButton[] Shown(params ZwiftModel[] seen) =>
        [.. Enum.GetValues<PhysicalButton>().Where(b => MainViewModel.ZwiftButtonApplies(b, seen))];

    [Fact]
    public void ClickV2_ProposeToutesLesTouchesQuElleEmet()
    {
        PhysicalButton[] expected =
        [
            PhysicalButton.RightShiftUp, PhysicalButton.RightA, PhysicalButton.RightB, PhysicalButton.RightY, PhysicalButton.RightZ,
            PhysicalButton.LeftShiftUp, PhysicalButton.LeftUp, PhysicalButton.LeftDown, PhysicalButton.LeftLeft, PhysicalButton.LeftRight,
        ];
        Assert.Equal(expected.Order(), Shown(ZwiftModel.ClickV2).Order());
    }

    [Fact]
    public void Play_NAPasDeVitessesRide()
    {
        var shown = Shown(ZwiftModel.Play);
        Assert.Contains(PhysicalButton.LeftShiftDown, shown);
        Assert.DoesNotContain(PhysicalButton.LeftShiftUp, shown);
        Assert.DoesNotContain(PhysicalButton.RightShiftDown, shown);
    }

    [Fact]
    public void PowerUp_SeulementSurRide()
    {
        PhysicalButton[] powerUps = [PhysicalButton.LeftPowerUp, PhysicalButton.RightPowerUp];
        Assert.All(powerUps, b => Assert.DoesNotContain(b, Shown(ZwiftModel.Play)));
        Assert.All(powerUps, b => Assert.DoesNotContain(b, Shown(ZwiftModel.ClickV2)));
        Assert.All(powerUps, b => Assert.Contains(b, Shown(ZwiftModel.Ride)));
    }

    [Fact]
    public void Click_NeProposeQuePlusEtMoins() =>
        Assert.Equal([PhysicalButton.ClickPlus, PhysicalButton.ClickMinus], Shown(ZwiftModel.Click));

    [Fact]
    public void AucunModeleVu_ProposeTout() =>
        Assert.Equal(Enum.GetValues<PhysicalButton>(), Shown());
}
