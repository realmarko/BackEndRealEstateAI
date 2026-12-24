using RealEstate.Api.Services;
using Xunit;

namespace RealEstate.Api.Tests.Services;

public class RecomputeEstimateTests
{
    [Fact]
    public void Multiplies_items_by_calls_when_places_is_on()
    {
        Assert.Equal(240, RecomputeEstimate.For(24, 10, true, "propiedades").MaxPlacesCalls);
    }

    [Fact]
    public void Costs_nothing_when_places_is_off()
    {
        Assert.Equal(0, RecomputeEstimate.For(24, 10, false, "propiedades").MaxPlacesCalls);
    }
}
