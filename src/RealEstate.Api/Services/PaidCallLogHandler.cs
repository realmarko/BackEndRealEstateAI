using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using RealEstate.Api.Data;
using RealEstate.Api.Models.Entities;

namespace RealEstate.Api.Services;

// Records every request to a billed API, for the admin's usage page. Sits outside the retry
// handler, so one lookup is one row however many attempts it took.
public class PaidCallLogHandler : DelegatingHandler
{
    // Sent by the site with each API request: the route the visitor is on.
    public const string PageHeader = "X-Page";
    private const int MaxPageLength = 200;

    private readonly IDbContextFactory<ApplicationDbContext> _dbContextFactory;
    private readonly IHttpContextAccessor _httpContext;
    private readonly ILogger<PaidCallLogHandler> _logger;

    public PaidCallLogHandler(IDbContextFactory<ApplicationDbContext> dbContextFactory, IHttpContextAccessor httpContext, ILogger<PaidCallLogHandler> logger)
    {
        _dbContextFactory = dbContextFactory;
        _httpContext = httpContext;
        _logger = logger;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var service = ServiceOf(request);
        if (service is null) return await base.SendAsync(request, cancellationToken);

        var status = 0;
        try
        {
            var response = await base.SendAsync(request, cancellationToken);
            status = (int)response.StatusCode;
            return response;
        }
        finally
        {
            await RecordAsync(service, status);
        }
    }

    // Null for requests nobody bills.
    public static string? ServiceOf(HttpRequestMessage request)
    {
        if (request.RequestUri is not { } uri) return null;
        var path = uri.AbsolutePath;
        return uri.Host switch
        {
            "places.googleapis.com" when path.EndsWith(":searchText", StringComparison.Ordinal) => "places_text",
            // Asking for ratings bills at a higher rate; only the schools lookup does.
            "places.googleapis.com" when path.EndsWith(":searchNearby", StringComparison.Ordinal) =>
                request.Headers.TryGetValues("X-Goog-FieldMask", out var mask) && mask.Any(m => m.Contains("rating"))
                    ? "places_schools" : "places_nearby",
            "routes.googleapis.com" => "routes",
            "maps.googleapis.com" when path.Contains("/staticmap", StringComparison.Ordinal) => "static_map",
            "maps.googleapis.com" when path.Contains("/geocode/", StringComparison.Ordinal) => "geocoding",
            "api.anthropic.com" => "anthropic",
            _ => null
        };
    }

    private async Task RecordAsync(string service, int status)
    {
        try
        {
            var context = _httpContext.HttpContext;
            var page = context?.Request.Headers[PageHeader].ToString();
            if (string.IsNullOrWhiteSpace(page)) page = context?.Request.Path.Value ?? "proceso interno";

            await using var db = await _dbContextFactory.CreateDbContextAsync(CancellationToken.None);
            db.PaidApiCalls.Add(new PaidApiCall
            {
                CreatedAt = DateTime.UtcNow,
                UserId = Guid.TryParse(context?.User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) ? userId : null,
                Service = service,
                Page = page.Length > MaxPageLength ? page[..MaxPageLength] : page,
                StatusCode = status
            });
            await db.SaveChangesAsync(CancellationToken.None);
        }
        // Counting must never break the lookup it counts.
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not record a paid call to {Service}", service);
        }
    }
}
