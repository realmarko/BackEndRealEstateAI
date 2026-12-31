using System.Reflection;
using System.Runtime.CompilerServices;
using Moq;
using RealEstate.Api.Models.Entities;
using RealEstate.Api.Services;
using Xunit;

namespace RealEstate.Api.Tests.Services;

// A hand-verified store adds to the competitors; it never keeps Google from being asked.
public class VerifiedStoreCompetitorTests
{
    private const string Chain = "bodega aurrera";

    private static DenueEstablishment Verified(double lat) =>
        VerifiedStores.AsEstablishment(new VerifiedStore { ChainTerm = Chain, Latitude = lat, Longitude = -98.2 });

    private static DenueEstablishment Google(double lat) => new(Chain, "", null, lat, -98.2);

    private static async Task<(List<DenueEstablishment> Found, string? NotEvaluated)> LookupAsync(
        PlacesScope scope, IEnumerable<DenueEstablishment> registered, Mock<IGooglePlacesService> places)
    {
        var denue = new Mock<IDenueService>();
        denue.Setup(d => d.ListNearbyAsync(It.IsAny<string>(), It.IsAny<double>(), It.IsAny<double>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => registered.ToList());

        // Only the two collaborators this lookup touches.
        var service = (ViabilityAnalysisService)RuntimeHelpers.GetUninitializedObject(typeof(ViabilityAnalysisService));
        void Set(string field, object value) => typeof(ViabilityAnalysisService)
            .GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(service, value);
        Set("_denueService", denue.Object);
        Set("_placesService", places.Object);

        var criterion = new BusinessTypeCriteria { Key = "aurrera", DenueSearchTerm = Chain, CompetitorExclusionRadiusMeters = 1000, UsesGooglePlaces = true };
        var lookup = typeof(ViabilityAnalysisService).GetMethod("LookupCompetitorsAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var result = await (Task<(List<DenueEstablishment>, string?, string?, DateOnly?)>)lookup.Invoke(
            service, [criterion, 19.0, -98.2, scope, new PlacesCallBudget(1), CancellationToken.None])!;
        return (result.Item1, result.Item3);
    }

    private static Mock<IGooglePlacesService> Places(params DenueEstablishment[] found)
    {
        var places = new Mock<IGooglePlacesService>();
        places.Setup(p => p.IsEnabled).Returns(true);
        places.Setup(p => p.SearchNearbyAsync(Chain, 19.0, -98.2, 1000, It.IsAny<CancellationToken>())).ReturnsAsync(found.ToList());
        return places;
    }

    [Fact]
    public async Task Google_is_still_asked_and_the_verified_store_is_not_counted_twice()
    {
        var places = Places(Google(19.0002), Google(19.005));

        var (found, notEvaluated) = await LookupAsync(PlacesScope.Only("aurrera"), [Verified(19.0)], places);

        Assert.Equal(2, found.Count);
        Assert.Null(notEvaluated);
    }

    [Fact]
    public async Task A_verified_store_google_misses_still_counts()
    {
        var (found, _) = await LookupAsync(PlacesScope.Only("aurrera"), [Verified(19.0)], Places(Google(19.005)));

        Assert.Equal(2, found.Count);
    }

    [Fact]
    public async Task Without_a_request_the_verified_store_is_reported_and_nothing_is_bought()
    {
        var places = Places(Google(19.005));

        var (found, notEvaluated) = await LookupAsync(PlacesScope.None, [Verified(19.0)], places);

        Assert.Single(found);
        Assert.Null(notEvaluated);
        places.Verify(p => p.SearchNearbyAsync(It.IsAny<string>(), It.IsAny<double>(), It.IsAny<double>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
