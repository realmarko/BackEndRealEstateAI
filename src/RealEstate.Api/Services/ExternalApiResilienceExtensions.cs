using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Polly;
using Polly.CircuitBreaker;

namespace RealEstate.Api.Services;

// Shared Polly v8 pipeline for this app's outbound calls to third-party APIs (DENUE, Google
// Places/Traffic/Maps, Overpass, Anthropic, Facebook Graph) — every one of them is a best-effort
// or interactive lookup that can legitimately 429/503/time out without the caller's own request
// having failed, and none of them had any retry/circuit-breaking before this: a transient blip
// turned straight into a user-facing error.
//
// Not applied to IProdSyncService's HttpClient: that call forwards a full non-idempotent POST
// (listing + binary photos) to another environment — retrying it automatically risks creating
// duplicate listings on the receiving side, and it already has a generous 60s timeout plus a
// human watching the admin button that triggered it.
public static class ExternalApiResilienceExtensions
{
    public static IHttpClientBuilder AddExternalApiResilience(this IHttpClientBuilder builder)
    {
        // Added first so it wraps the pipeline below.
        builder.AddHttpMessageHandler(() => new BrokenCircuitAsHttpError());

        var resilience = builder.AddResilienceHandler("external-api", pipelineBuilder =>
        {
            // Retry — gated on the request method, not just the failure shape: GooglePlacesService,
            // ListingDraftParsingService and others in this list issue POST (search queries, LLM
            // prompts), and silently replaying a POST on a 503 would mean a duplicate billed LLM
            // call or a duplicate Places lookup. Only GET/HEAD/OPTIONS/TRACE — requests nothing
            // here ever repeats as a side effect — are retried; a failing POST surfaces immediately
            // instead. Exponential backoff with jitter so a burst of requests that all hit the same
            // transient failure (e.g. a DENUE blip at the top of the hour) don't all retry in
            // lockstep and hammer the dependency a second time.
            pipelineBuilder.AddRetry(new HttpRetryStrategyOptions
            {
                MaxRetryAttempts = 3,
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                Delay = TimeSpan.FromMilliseconds(200),
                ShouldHandle = args => ValueTask.FromResult(
                    IsIdempotentMethod(args.Context.GetRequestMessage()?.Method) &&
                    ((args.Outcome.Result is { } response &&
                      (response.StatusCode == HttpStatusCode.TooManyRequests ||
                       response.StatusCode == HttpStatusCode.ServiceUnavailable ||
                       (int)response.StatusCode >= 500))
                     || args.Outcome.Exception is HttpRequestException or TaskCanceledException))
            });

            // Circuit breaker — stops hammering a dependency that's genuinely down (not just one
            // slow request) instead of every concurrent caller individually burning its own 3
            // retries against it; opens after a third of calls fail within the sampling window.
            pipelineBuilder.AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
            {
                FailureRatio = 0.5,
                MinimumThroughput = 6,
                SamplingDuration = TimeSpan.FromSeconds(30),
                BreakDuration = TimeSpan.FromSeconds(15)
            });
        });

        // One breaker per host: Overpass has several mirrors behind the same client.
        resilience.SelectPipelineByAuthority();
        return builder;
    }

    // Callers degrade on HttpRequestException; Polly's own exception would slip past all of those
    // catches and turn a best-effort lookup into a 500.
    private sealed class BrokenCircuitAsHttpError : DelegatingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            try
            {
                return await base.SendAsync(request, cancellationToken);
            }
            catch (BrokenCircuitException ex)
            {
                throw new HttpRequestException("External API temporarily unavailable.", ex);
            }
        }
    }

    private static bool IsIdempotentMethod(HttpMethod? method) =>
        method == HttpMethod.Get || method == HttpMethod.Head ||
        method == HttpMethod.Options || method == HttpMethod.Trace;
}
