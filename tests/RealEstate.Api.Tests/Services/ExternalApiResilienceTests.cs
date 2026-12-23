using System.Net;
using Microsoft.Extensions.DependencyInjection;
using RealEstate.Api.Services;

namespace RealEstate.Api.Tests.Services;

public class ExternalApiResilienceTests
{
    private sealed class AlwaysFails : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError));
    }

    private static HttpClient Client()
    {
        var services = new ServiceCollection();
        services.AddHttpClient("x").ConfigurePrimaryHttpMessageHandler(() => new AlwaysFails()).AddExternalApiResilience();
        return services.BuildServiceProvider().GetRequiredService<IHttpClientFactory>().CreateClient("x");
    }

    // POST so the retry strategy stays out of the way; ten failures are enough to open the breaker.
    private static async Task OpenBreaker(HttpClient client, string url)
    {
        for (var i = 0; i < 10; i++)
        {
            try { await client.PostAsync(url, null); }
            catch (HttpRequestException) { }
        }
    }

    [Fact]
    public async Task AnOpenBreakerFailsLikeAnyOtherHttpError()
    {
        var client = Client();
        await OpenBreaker(client, "https://down.example/");

        // Every caller of these clients catches HttpRequestException to degrade gracefully.
        await Assert.ThrowsAsync<HttpRequestException>(() => client.PostAsync("https://down.example/", null));
    }

    [Fact]
    public async Task OneHostBeingDownDoesNotCutOffAnother()
    {
        var client = Client();
        await OpenBreaker(client, "https://down.example/");

        var response = await client.PostAsync("https://mirror.example/", null);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
    }
}
