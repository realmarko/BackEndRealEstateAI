using RealEstate.Api.Services;
using Xunit;

namespace RealEstate.Api.Tests.Services;

public class PaidCallLogHandlerTests
{
    [Theory]
    [InlineData("https://places.googleapis.com/v1/places:searchText", null, "places_text")]
    [InlineData("https://places.googleapis.com/v1/places:searchNearby", "places.id", "places_nearby")]
    [InlineData("https://places.googleapis.com/v1/places:searchNearby", "places.id,places.rating", "places_schools")]
    [InlineData("https://routes.googleapis.com/directions/v2:computeRoutes", null, "routes")]
    [InlineData("https://maps.googleapis.com/maps/api/staticmap?key=x", null, "static_map")]
    [InlineData("https://maps.googleapis.com/maps/api/geocode/json?key=x", null, "geocoding")]
    [InlineData("https://api.anthropic.com/v1/messages", null, "anthropic")]
    [InlineData("https://maps.app.goo.gl/abc", null, null)]
    public void Names_only_the_billed_requests(string url, string? fieldMask, string? expected)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (fieldMask is not null) request.Headers.Add("X-Goog-FieldMask", fieldMask);

        Assert.Equal(expected, PaidCallLogHandler.ServiceOf(request));
    }
}
