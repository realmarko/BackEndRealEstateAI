using RealEstate.Api.Services;
using Xunit;

namespace RealEstate.Api.Tests.Services;

public class StreetAccessTests
{
    private const double Lat = 19.0, Lng = -98.0;

    // Offsets in meters from the lot.
    private static (double, double) At(double east, double north) =>
        (Lat + north / 111_320.0, Lng + east / (111_320.0 * Math.Cos(Lat * Math.PI / 180)));

    private static Street Road(params (double, double)[] points) => new("residential", null, points);

    // A through avenue 100 m south, running far past the exit radius on both sides.
    private static readonly Street Avenue = Road(At(-500, -100), At(0, -100), At(500, -100));

    [Fact]
    public void DeadEnd_IsDetected()
    {
        var culDeSac = Road(At(0, -100), At(0, 10));
        Assert.True(StreetAccess.IsDeadEnd(new[] { Avenue, culDeSac }, Lat, Lng));
    }

    [Fact]
    public void TurningLoopAtTheEnd_IsStillADeadEnd()
    {
        var neck = Road(At(0, -100), At(0, -5), At(0, 20));
        var loop = Road(At(0, 20), At(20, 40), At(-20, 40), At(0, 20));
        Assert.True(StreetAccess.IsDeadEnd(new[] { Avenue, neck, loop }, Lat, Lng));
    }

    [Fact]
    public void StreetConnectedAtBothEnds_IsOpen()
    {
        var through = Road(At(0, -100), At(0, 10), At(0, 500));
        Assert.False(StreetAccess.IsDeadEnd(new[] { Avenue, through }, Lat, Lng));
    }

    [Fact]
    public void PrivateStreetAtTheFarEnd_IsNoWayOut()
    {
        var street = Road(At(0, -100), At(0, 10));
        var gated = new Street("residential", "private", new[] { At(0, 10), At(0, 500) });
        Assert.True(StreetAccess.IsDeadEnd(new[] { Avenue, street, gated }, Lat, Lng));
    }

    [Fact]
    public void NoStreetNearby_IsUnknown() => Assert.Null(StreetAccess.IsDeadEnd(new[] { Avenue }, Lat, Lng));
}
