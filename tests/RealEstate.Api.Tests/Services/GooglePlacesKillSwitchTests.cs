using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using RealEstate.Api.Services;
using Xunit;

namespace RealEstate.Api.Tests.Services;

public class GooglePlacesKillSwitchTests
{
    // Holds what was "already paid for"; fails the test if anything tries to buy more.
    private sealed class StoredOnly(params PlaceRef[] stored) : IPersistentCacheService
    {
        public Task<T> GetOrCreateAsync<T>(string key, TimeSpan duration, Func<Task<T>> factory, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("A disabled Places API must not fetch or store anything.");

        public Task<T?> TryGetAsync<T>(string key, CancellationToken cancellationToken = default) where T : class =>
            Task.FromResult(key.StartsWith("places-ref:farmacia:") ? stored.ToList() as T : null);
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
            return Task.FromResult((T)(object)new List<PlaceRef>());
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
            new PlaceRef("cerca", 19.0001, -98.2),
            new PlaceRef("lejos", 19.05, -98.2)));

        var results = await service.SearchNearbyAsync("farmacia", 19.0, -98.2, 500);

        // Nothing but the ID and the point is stored, so the result is named after the query.
        var found = Assert.Single(results);
        Assert.Equal(("farmacia", 19.0001), (found.Name, found.Lat));
    }

    [Fact]
    public async Task Answers_empty_when_nothing_is_stored()
    {
        var service = Disabled(new StoredOnly());

        Assert.Empty(await service.SearchNearbyAsync("gasolinera", 19.0, -98.2, 500));
    }
}

public class GooglePlacesStoredAnswerTests
{
    private sealed class Stored(List<PlaceRef>? value) : IPersistentCacheService
    {
        public Task<T> GetOrCreateAsync<T>(string key, TimeSpan duration, Func<Task<T>> factory, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Reading a stored answer must never call Google.");

        public Task<T?> TryGetAsync<T>(string key, CancellationToken cancellationToken = default) where T : class => Task.FromResult(value as T);

        public Task<DateTime?> ExpiresAtAsync(string key, CancellationToken cancellationToken = default) =>
            Task.FromResult<DateTime?>(value is null ? null : new DateTime(2027, 1, 31, 18, 0, 0, DateTimeKind.Utc));
    }

    private static Task<StoredPlaces?> Ask(List<PlaceRef>? value) =>
        new GooglePlacesService(new HttpClient(), Options.Create(new GoogleMapsOptions { PlacesApiEnabled = true }), new Stored(value))
            .StoredNearbyAsync("oxxo", 19.0, -98.2, 500);

    [Fact]
    public async Task A_stored_none_is_an_answer_with_its_date()
    {
        var answer = await Ask([]);

        Assert.NotNull(answer);
        Assert.Empty(answer.Places);
        Assert.Equal(new DateOnly(2027, 1, 1), answer.CheckedOn);
    }

    [Fact]
    public async Task A_search_never_made_has_no_answer() => Assert.Null(await Ask(null));
}
