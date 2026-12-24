using NetTopologySuite.Geometries;
using RealEstate.Api.Extensions;
using RealEstate.Api.Services;
using Xunit;

namespace RealEstate.Api.Tests.Services;

public class PopulationByRadiusTests
{
    private const double Lat = 19.0;
    private const double Lng = -98.2;

    private static AgebShare Square(double west, double east, int population, double? score = null) => new(
        GeoFactory.Instance.CreatePolygon([
            new Coordinate(Lng + west, Lat - 0.001), new Coordinate(Lng + east, Lat - 0.001),
            new Coordinate(Lng + east, Lat + 0.001), new Coordinate(Lng + west, Lat + 0.001),
            new Coordinate(Lng + west, Lat - 0.001)]),
        population, score, null, 1, 2020);

    [Fact]
    public void Counts_each_zone_by_the_share_of_its_area_inside_the_circle()
    {
        var circle = PopulationDensityService.Circle(Lat, Lng, 1000);

        var result = PopulationDensityService.Aggregate(circle, [
            Square(-0.001, 0.001, 100, 40),
            // Straddles the circle's eastern edge (about 0.0095 degrees) half in, half out.
            Square(0.0085, 0.0105, 1000, 80),
            Square(0.05, 0.052, 5000, 10)]);

        Assert.InRange(result!.Population, 580, 620);
        Assert.InRange(result.SocioeconomicScore!.Value, 72, 75);
    }

    [Theory]
    [InlineData(10000, 10000, 0.5, 0.5)]
    [InlineData(40000, 10000, 0.5, 0.875)]
    [InlineData(0, 0, 0.5, 1.0)]
    public void Discounts_only_the_walkable_population(int population, int walkPopulation, double walkFraction, double expected)
    {
        Assert.Equal(expected, ViabilityAnalysisService.ReachableShare(population, walkPopulation, walkFraction), 3);
    }

    [Fact]
    public void Returns_null_when_no_zone_is_inside()
    {
        var circle = PopulationDensityService.Circle(Lat, Lng, 1000);

        Assert.Null(PopulationDensityService.Aggregate(circle, [Square(0.05, 0.052, 5000)]));
    }
}
