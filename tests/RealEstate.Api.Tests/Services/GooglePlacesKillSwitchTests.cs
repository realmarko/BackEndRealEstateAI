using Microsoft.Extensions.Options;
using RealEstate.Api.Services;
using Xunit;

namespace RealEstate.Api.Tests.Services;

public class GooglePlacesKillSwitchTests
{
    // Holds what was "already paid for"; fails the test if anything tries to buy more.
    private sealed class StoredOnly(params DenueEstablishment[] stored) : IPersistentCacheService
    {
        public Task<T> GetOrCreateAsync<T>(string key, TimeSpan duration, Func<Task<T>> factory, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("A disabled Places API must not fetch or store anything.");

        public Task<T?> TryGetAsync<T>(string key, CancellationToken cancellationToken = default) where T : class =>
            Task.FromResult(key.StartsWith("places:farmacia:") ? stored.ToList() as T : null);
    }

    private static GooglePlacesService Disabled(IPersistentCacheService cache) =>
        new(new HttpClient(), Options.Create(new GoogleMapsOptions { PlacesApiEnabled = false }), cache);

    [Fact]
    public async Task Serves_stored_results_within_the_requested_radius()
    {
        var service = Disabled(new StoredOnly(
            new DenueEstablishment("Cerca", null, null, 19.0001, -98.2),
            new DenueEstablishment("Lejos", null, null, 19.05, -98.2)));

        var results = await service.SearchNearbyAsync("farmacia", 19.0, -98.2, 500);

        Assert.Equal("Cerca", Assert.Single(results).Name);
    }

    [Fact]
    public async Task Answers_empty_when_nothing_is_stored()
    {
        var service = Disabled(new StoredOnly());

        Assert.Empty(await service.SearchNearbyAsync("gasolinera", 19.0, -98.2, 500));
    }
}
