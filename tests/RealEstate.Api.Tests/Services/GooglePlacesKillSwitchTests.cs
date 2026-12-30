using System.Security.Claims;
using Microsoft.AspNetCore.Http;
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

    // Records whether anything was bought, without calling Google.
    private sealed class Buys : IPersistentCacheService
    {
        public int Count;

        public Task<T> GetOrCreateAsync<T>(string key, TimeSpan duration, Func<Task<T>> factory, CancellationToken cancellationToken = default)
        {
            Count++;
            return Task.FromResult((T)(object)new List<DenueEstablishment>());
        }

        public Task<T?> TryGetAsync<T>(string key, CancellationToken cancellationToken = default) where T : class => Task.FromResult<T?>(null);
    }

    [Theory]
    [InlineData(false, false, 0)] // anonymous request
    [InlineData(false, true, 1)] // registered user
    [InlineData(true, false, 1)] // no request: a background job
    public async Task Only_registered_users_and_background_jobs_spend_calls(bool noRequest, bool signedIn, int expected)
    {
        var identity = signedIn ? new ClaimsIdentity("test") : new ClaimsIdentity();
        var accessor = new HttpContextAccessor { HttpContext = noRequest ? null : new DefaultHttpContext { User = new ClaimsPrincipal(identity) } };
        var cache = new Buys();
        var service = new GooglePlacesService(new HttpClient(), Options.Create(new GoogleMapsOptions { PlacesApiEnabled = true }), cache, accessor);

        await service.SearchNearbyAsync("farmacia", 19.0, -98.2, 500);

        Assert.Equal(expected, cache.Count);
    }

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
