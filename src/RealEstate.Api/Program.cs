using RealEstate.Api.Extensions;
using System.Text;
using Amazon.ElasticBeanstalk;
using Amazon.Extensions.NETCore.Setup;
using Amazon.S3;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using System.Threading.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using RealEstate.Api.Data;
using RealEstate.Api.Middleware;
using RealEstate.Api.Models.Entities;
using RealEstate.Api.Services;

QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

var builder = WebApplication.CreateBuilder(args);

// ---- Error tracking (Sentry) ----
// Dsn left empty (CHANGE_ME below) until a real Sentry project exists — the SDK no-ops silently
// with an empty Dsn instead of throwing, so this is safe to leave unconfigured. ErrorLogService
// (below) covers the in-app "what broke, for whom" view either way; Sentry adds full stack
// traces, breadcrumbs, and alerting on top once a real Dsn is set.
builder.WebHost.UseSentry(options =>
{
    options.Dsn = builder.Configuration["Sentry:Dsn"] ?? "";
    options.Environment = builder.Environment.EnvironmentName;
    options.TracesSampleRate = 0.1;
});

// Kestrel's own default (~28.6 MB) sits below what listing/agent/brokerage photo uploads
// promise (up to 20 photos x 5MB each, plus multipart overhead) — raised to match the nginx
// reverse-proxy limit set in .platform/nginx/conf.d/client_max_body_size.conf, so a multi-photo
// upload that now clears nginx doesn't just hit the same 413 one layer further in. Each photo's
// actual 5MB cap is still enforced by PhotoUploadService; this only stops the transport layer
// from rejecting the request before that check runs.
builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = 110 * 1024 * 1024;
});

// ---- Configuration ----
builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection("Jwt"));
var jwt = builder.Configuration.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();

// ---- AWS S3 (property image storage) ----
builder.Services.Configure<S3Options>(builder.Configuration.GetSection("AWS:S3"));
builder.Services.AddDefaultAWSOptions(builder.Configuration.GetAWSOptions());
builder.Services.AddAWSService<IAmazonS3>();
builder.Services.AddScoped<IS3UploadService, S3UploadService>();
builder.Services.AddScoped<IImageProcessingService, ImageProcessingService>();
builder.Services.AddScoped<IPhotoUploadService, PhotoUploadService>();

// ---- AWS Elastic Beanstalk (admin feature-flags page) ----
builder.Services.Configure<ElasticBeanstalkOptions>(builder.Configuration.GetSection("ElasticBeanstalk"));
builder.Services.AddAWSService<IAmazonElasticBeanstalk>();
builder.Services.AddScoped<IEbFeatureFlagsService, EbFeatureFlagsService>();

// Shared by ListingsController (batched) and InquiriesController (single-owner) — see
// OwnerAgentLookupService for why this isn't a per-controller query.
builder.Services.AddScoped<IOwnerAgentLookupService, OwnerAgentLookupService>();

// ---- Email (SMTP) ----
builder.Services.Configure<EmailOptions>(builder.Configuration.GetSection("Email"));
builder.Services.AddScoped<IEmailService, SmtpEmailService>();
builder.Services.AddScoped<IFactSheetPdfService, FactSheetPdfService>();
// Shared by InquiriesController (qualifying-lead emails) and ListingsController.ContactOwner
// (the real owner's contact email) — builds the actual PDF bytes; each caller still composes
// its own subject/body/recipient around it.
builder.Services.AddScoped<IFactSheetBuilderService, FactSheetBuilderService>();
// Used by FactSheetBuilderService to pull listing photos (S3 URLs) into the fact-sheet PDF —
// short timeout since it's a best-effort embellishment, not something the caller's own success
// should ever wait long on or fail over.
builder.Services.AddHttpClient("FactSheetPhotos", client => client.Timeout = TimeSpan.FromSeconds(5))
    .AddExternalApiResilience();

// ---- Leads (anonymous "sell your land" submissions — see LeadsController) ----
builder.Services.Configure<LeadsOptions>(builder.Configuration.GetSection("Leads"));

// ---- Frontend (for building links back into the app from server-sent emails) ----
builder.Services.Configure<FrontendOptions>(builder.Configuration.GetSection("Frontend"));

// ---- Google Sign-In (ID token audience check in AuthController.Google) ----
builder.Services.Configure<GoogleOptions>(builder.Configuration.GetSection("Google"));
builder.Services.AddScoped<IGoogleTokenValidator, GoogleTokenValidator>();

// ---- Facebook Login (access token verified against Graph API in AuthController.Facebook) ----
builder.Services.Configure<FacebookOptions>(builder.Configuration.GetSection("Facebook"));
builder.Services.AddHttpClient<IFacebookTokenValidator, FacebookTokenValidator>(
    client => client.Timeout = TimeSpan.FromSeconds(5))
    .AddExternalApiResilience();

// Backs DenueService/GooglePlacesService's own caches with Postgres, not just IMemoryCache — found
// 2026-12-09 that an in-memory-only cache in front of a billed API (Google Places) gets wiped by
// every app restart/deploy, so a cache meant to last 24h often lasted minutes in practice.
builder.Services.AddScoped<IPersistentCacheService, PersistentCacheService>();

builder.Services.AddHostedService<LegacyPlacesCacheCleanup>();

// ---- INEGI DENUE (business-density lookups for the map's opportunity-analysis tools) ----
builder.Services.Configure<DenueOptions>(builder.Configuration.GetSection("Inegi:Denue"));
// 5s, not the default 100s or the 10s first tried: the map fires this on every click with no
// debounce, and DENUE is best-effort (Places is the guaranteed fallback), so a slow/unreachable
// DENUE should not make every click feel stuck for long.
builder.Services.AddHttpClient<DenueService>(client => client.Timeout = TimeSpan.FromSeconds(5))
    .AddExternalApiResilience();
builder.Services.AddScoped<IDenueService>(services => new VerifiedStoreDenueService(
    services.GetRequiredService<DenueService>(),
    services.GetRequiredService<IDbContextFactory<ApplicationDbContext>>()));
builder.Services.AddScoped<IPopulationDensityService, PopulationDensityService>();
builder.Services.AddScoped<IEvaluacionCadenasService, EvaluacionCadenasService>();
builder.Services.AddScoped<IPoiProximityService, PoiProximityService>();
// OpenStreetMap Overpass API — free, keyless lookup of real mapped major roads (autopista/vía
// rápida/avenida principal) near a point, for the viability report's "nearby roads" check.
builder.Services.AddHttpClient<IRoadNetworkService, OverpassRoadNetworkService>(client => client.Timeout = TimeSpan.FromSeconds(10))
    .AddExternalApiResilience();
builder.Services.AddScoped<IViabilityAnalysisService, ViabilityAnalysisService>();
// /map's "potencial de plusvalía" layer — reuses IRoadNetworkService above, no extra HttpClient.
builder.Services.AddScoped<IAppreciationPotentialService, AppreciationPotentialService>();
// /map's "mapa de oportunidad" layer — reuses IDenueService and AgebNeighborhood above, no extra
// HttpClient. IOportunidadSignalCalculator holds the actual DENUE/Overpass/población lookups,
// shared between the live per-viewport path (IOportunidadService) and the region-wide
// precompute (IOportunidadRecomputeService) below.
builder.Services.AddScoped<IOportunidadSettingsProvider, OportunidadSettingsProvider>();
builder.Services.AddScoped<IOportunidadSignalCalculator, OportunidadSignalCalculator>();
builder.Services.AddScoped<IOportunidadService, OportunidadService>();
builder.Services.AddScoped<IOportunidadRecomputeService, OportunidadRecomputeService>();
builder.Services.AddScoped<IViabilityReportPdfService, ViabilityReportPdfService>();
// House/apartment counterpart to the viability analysis above — reuses the same
// IPopulationDensityService/IAppreciationPotentialService, no new HttpClient needed.
builder.Services.AddScoped<IResidentialAnalysisService, ResidentialAnalysisService>();
builder.Services.AddScoped<IResidentialAnalysisPdfService, ResidentialAnalysisPdfService>();

// A server-side Google Maps key (separate from the browser-exposed one) just for embedding a
// static map image in the viability-report PDF — see GoogleMapsOptions for why it has to be a
// different key than the frontend's.
builder.Services.Configure<GoogleMapsOptions>(builder.Configuration.GetSection("GoogleMaps"));
// Outermost handler of every billed client: see PaidCallLogHandler.
builder.Services.AddTransient<PaidCallLogHandler>();
builder.Services.AddHttpClient<IStaticMapService, StaticMapService>(client => client.Timeout = TimeSpan.FromSeconds(5))
    .AddHttpMessageHandler<PaidCallLogHandler>()
    .AddExternalApiResilience();
// Routes API with traffic awareness, for the viability analysis's road-congestion check — same
// GoogleMapsOptions section (RoutesApiKey), its own HttpClient/timeout since this is a separate,
// paid, per-request Google API.
builder.Services.AddHttpClient<IGoogleTrafficService, GoogleTrafficService>(client => client.Timeout = TimeSpan.FromSeconds(5))
    .AddHttpMessageHandler<PaidCallLogHandler>()
    .AddExternalApiResilience();
// Places API (New) Text Search — competitor-search fallback for when DENUE has nothing (see
// GoogleMapsOptions.PlacesApiKey and GooglePlacesService's own comments). Same GoogleMapsOptions
// section, its own HttpClient/timeout since this is a separate, paid, per-request Google API.
builder.Services.AddHttpContextAccessor();
builder.Services.AddHttpClient<IGooglePlacesService, GooglePlacesService>(client => client.Timeout = TimeSpan.FromSeconds(5))
    .AddHttpMessageHandler<PaidCallLogHandler>()
    .AddExternalApiResilience();

// ---- Anthropic (Claude) — parses a pasted classified-ad text into structured listing fields
// for /listings/new's autofill, see ListingDraftParsingService. 20s timeout: an LLM call is
// slower than this app's other external lookups (Overpass/DENUE/Google), and this one blocks an
// interactive "autofill" button click rather than a background best-effort fetch.
builder.Services.Configure<AnthropicOptions>(builder.Configuration.GetSection("Anthropic"));
builder.Services.AddHttpClient<IListingDraftParsingService, ListingDraftParsingService>(client => client.Timeout = TimeSpan.FromSeconds(20))
    .AddHttpMessageHandler<PaidCallLogHandler>()
    .AddExternalApiResilience();
// Same Anthropic call shape in the other direction — structured fields -> a drafted description,
// see ListingDescriptionGenerationService. Same timeout reasoning as the parse-draft client above.
builder.Services.AddHttpClient<IListingDescriptionGenerationService, ListingDescriptionGenerationService>(client => client.Timeout = TimeSpan.FromSeconds(20))
    .AddHttpMessageHandler<PaidCallLogHandler>()
    .AddExternalApiResilience();
// Natural-language map search (MapSearchParsingService) — same Anthropic call shape, but public/
// anonymous (anyone browsing /map, not just a logged-in Owner), so see the "map-search-parse"
// rate-limit policy below for the tighter per-IP budget that difference calls for.
builder.Services.AddHttpClient<IMapSearchParsingService, MapSearchParsingService>(client => client.Timeout = TimeSpan.FromSeconds(20))
    .AddHttpMessageHandler<PaidCallLogHandler>()
    .AddExternalApiResilience();
// Resolves a Google Maps link pasted in the same ad text into real coordinates (redirect
// follow + Geocoding API fallback) — same GoogleMapsOptions section (GeocodingApiKey), runs
// alongside the Anthropic call above in ListingsController.ParseDraft.
builder.Services.AddHttpClient<IGoogleMapsLinkResolverService, GoogleMapsLinkResolverService>(client => client.Timeout = TimeSpan.FromSeconds(10))
    .AddHttpMessageHandler<PaidCallLogHandler>()
    .AddExternalApiResilience();

// ---- Dev-only "Enviar a producción" admin button (ListingsController.SendToProd) — see
// ProdSyncOptions for why TargetApiUrl is only ever set in dev's secrets. 60s timeout: a listing
// with several photos means downloading and forwarding each one in the same request.
builder.Services.Configure<ProdSyncOptions>(builder.Configuration.GetSection("ProdSync"));
builder.Services.AddHttpClient<IProdSyncService, ProdSyncService>(client => client.Timeout = TimeSpan.FromSeconds(60));

// ---- In-process cache (single EB instance, no shared/distributed cache needed) — for static
// reference data that's expensive to refetch on every request but changes rarely, if ever:
// land-use categories, states, municipalities (see those controllers for cache keys/TTLs).
builder.Services.AddMemoryCache();

// ---- Error logging (in-app admin view, alongside Sentry above) ----
builder.Services.AddScoped<IErrorLogService, ErrorLogService>();

// ---- Sale pipeline (agent's per-client sell-a-house workflow board) ----
builder.Services.AddScoped<ISaleProcessService, SaleProcessService>();

// ---- Fraccionamientos detection (n8n pushes candidates in; admins review them) ----
builder.Services.Configure<FraccionamientoOptions>(builder.Configuration.GetSection("Fraccionamientos"));
builder.Services.AddScoped<IFraccionamientoIngestionService, FraccionamientoIngestionService>();

// ---- Database (PostgreSQL) ----
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
// RDS rejects a plaintext connection outright once the instance enforces SSL (pg_hba.conf then
// has no non-SSL entry at all — the server error is literally "no pg_hba.conf entry for host
// ..., no encryption"), and Npgsql's own default SslMode (Prefer) can still end up negotiating
// plaintext depending on the client/server TLS handshake, which is exactly what took prod and
// dev both down together (shared RDS instance) despite nothing in our own deploy changing.
// Forced here in code — not relying on "SSL Mode=Require" being present in whatever connection
// string is configured in each environment's secrets/env vars — so this can never silently
// regress again. Skipped for a loopback host: local development's docker-compose Postgres has no
// SSL configured at all, and Require would otherwise reject every local connection outright
// (Npgsql's default SslMode, Prefer, already negotiates plaintext there just fine — it's remote
// RDS specifically where Prefer silently fell back and caused the outage this guards against).
var connectionStringBuilder = new NpgsqlConnectionStringBuilder(connectionString);
var isLoopbackHost = connectionStringBuilder.Host is "localhost" or "127.0.0.1" or "::1";
if (!isLoopbackHost)
{
    connectionStringBuilder.SslMode = SslMode.Require;
}
// The NTS plugin must be registered on the NpgsqlDataSource itself — passing UseNetTopologySuite
// as a UseNpgsql(...) callback silently fails to wire it into Npgsql 8's type-info resolver
// pipeline, so a NetTopologySuite.Geometries.Point parameter throws InvalidCastException instead
// of mapping to the "geometry" column type PostGIS expects.
// Registered as a singleton (not just a local variable) so the container disposes its connection
// pool on shutdown, and shared by both contexts so the app opens one pool against Postgres
// instead of two — RealEstateDbContext has no geometry columns, but NTS support is additive and
// doesn't affect its plain entities.
var npgsqlDataSourceBuilder = new NpgsqlDataSourceBuilder(connectionStringBuilder.ConnectionString);
npgsqlDataSourceBuilder.UseNetTopologySuite();
builder.Services.AddSingleton(npgsqlDataSourceBuilder.Build());
// A factory (not just AddDbContext) because AppreciationPotentialService scores AGEBs in
// parallel (Task.WhenAll in GeomarketingController) and each needs its own short-lived context —
// EF Core's DbContext isn't safe for concurrent use from one instance. AddDbContextFactory also
// registers the plain scoped ApplicationDbContext every other consumer already injects, so this
// is additive, not a breaking change for them.
// EnableRetryOnFailure: a transient network drop or failover against RDS (the exact shape of the
// 2026-11-02 password-rotation outage) otherwise surfaces as an unhandled NpgsqlException/
// DbUpdateException on whatever request happened to be mid-query when it hit — this retries a
// handful of times with backoff before giving up, the same way the Npgsql docs recommend for any
// cloud-hosted Postgres. Safe to combine with explicit transactions: EF's retrying execution
// strategy re-runs the whole transaction, not just the last statement, so partial writes are not
// a risk here.
builder.Services.AddDbContextFactory<ApplicationDbContext>((sp, options) =>
    options.UseNpgsql(sp.GetRequiredService<NpgsqlDataSource>(), npgsql => npgsql.UseNetTopologySuite().EnableRetryOnFailure(3))
           .UseSnakeCaseNamingConvention());
builder.Services.AddDbContext<RealEstateDbContext>((sp, options) =>
    options.UseNpgsql(sp.GetRequiredService<NpgsqlDataSource>(), npgsql => npgsql.EnableRetryOnFailure(3))
           .UseSnakeCaseNamingConvention());

// ---- Identity ----
builder.Services
    .AddIdentityCore<ApplicationUser>(options =>
    {
        options.Password.RequiredLength = 8;
        options.User.RequireUniqueEmail = true;
    })
    .AddRoles<IdentityRole<Guid>>()
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders();

// ---- JWT Auth ----
builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey))
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddScoped<ITokenService, TokenService>();
builder.Services.AddScoped<IRefreshTokenService, RefreshTokenService>();

// ---- Rate limiting (anonymous public endpoints that trigger an external side effect) ----
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    // Per-IP: a site-wide window let 5 inquiries a minute block every other visitor's.
    options.AddPolicy("contact", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 5,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));
    // Per-IP: an anonymous write endpoint (POST /api/errors) is exactly the shape that gets
    // abused to flood a database/Sentry quota — a global window would let one bad actor block
    // every real visitor's own error reports too.
    options.AddPolicy("errors", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));
    // Per-IP: AuthController.Login calls UserManager.CheckPasswordAsync directly (not
    // SignInManager), so Identity's own Lockout never kicks in regardless of how it's configured —
    // without this, a wrong password is otherwise unthrottled, which is exactly the shape of a
    // credential-stuffing/brute-force attack. 10/15min per IP mirrors email-verification's budget:
    // generous enough for someone genuinely mistyping their password a few times, tight enough to
    // make guessing a real password impractical.
    options.AddPolicy("login", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10,
            Window = TimeSpan.FromMinutes(15),
            QueueLimit = 0
        }));
    // Per-IP: refresh fires automatically/silently from the frontend interceptor whenever the
    // access token expires, not from a user typing — generous budget is fine, this just bounds a
    // runaway client (e.g. a retry loop bug) from hammering the endpoint.
    options.AddPolicy("refresh-token", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 30,
            Window = TimeSpan.FromMinutes(5),
            QueueLimit = 0
        }));
    // Per-IP: forgot-password sends a real email per request and deliberately always returns
    // success (so it can't be used to enumerate which emails are registered) — a global window
    // would let one bad actor exhaust everyone else's reset attempts, and per-IP is the only way
    // left to bound the resulting email volume/cost.
    options.AddPolicy("forgot-password", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 3,
            Window = TimeSpan.FromMinutes(15),
            QueueLimit = 0
        }));
    // Same shape and budget as forgot-password: Register is anonymous and sends a real
    // verification-code email per call, so it's exactly the same email-bombing/account-spam
    // surface, just with a different trigger (a new email instead of an existing one).
    options.AddPolicy("register", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 3,
            Window = TimeSpan.FromMinutes(15),
            QueueLimit = 0
        }));
    // Per-IP: both listing and agent view-counters are anonymous, unauthenticated POSTs with no
    // other cost to calling them repeatedly — without a limit, a trivial loop can inflate a
    // listing's or agent's ViewCount arbitrarily. The frontend already debounces repeat calls per
    // browser via localStorage (see ListingsController.RecordView's comment), so a real visitor
    // browsing normally never gets close to this budget; it only bites a scripted hammer.
    options.AddPolicy("view-count", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 30,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));
    // Per-IP: fires on EVERY site navigation (the frontend's App root component, not just
    // listing/agent detail pages — see PageViewsController.Record), so a real visitor browsing
    // normally gets closer to this budget than "view-count" above; sized higher accordingly.
    options.AddPolicy("page-view", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 60,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));
    // Covers both verify-email (bounds code-guessing against one account) and
    // resend-verification-code (bounds email volume) — same per-IP shape as forgot-password, just
    // a slightly higher budget since a visitor legitimately mistyping a 6-digit code a couple of
    // times is normal, not abuse.
    options.AddPolicy("email-verification", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10,
            Window = TimeSpan.FromMinutes(15),
            QueueLimit = 0
        }));
    // Per-IP, not AddFixedWindowLimiter's single shared window: the map fires this on every
    // click with no debounce, so a global limit would let one visitor clicking around exhaust
    // the whole site's budget and silently 429 every other concurrent visitor's requests too.
    options.AddPolicy("geomarketing", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 20,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));
    // Separate budget from "geomarketing": that one exists to protect INEGI DENUE's external
    // quota, which population-density never touches — it's just an indexed query against our own
    // Postgres. Sharing the same bucket would mean the map's opportunity-analysis click now spends
    // 2 of that budget's 20/min instead of 1, silently halving how many DENUE lookups a visitor
    // gets before falling back to Places. This one exists only to bound load on our own DB.
    options.AddPolicy("population-density", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 60,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));
    // Per-IP: GetFactSheetPdf is anonymous and, unlike view-count, does real work per call —
    // rendering a PDF and concurrently downloading several S3 photos — so an unthrottled loop
    // against one known listing id would be a cheap way to drive up S3/CPU cost. Same budget as
    // "contact" since the cost shape (external downloads + rendering) is comparable.
    options.AddPolicy("fact-sheet", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 5,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));
    // Per-IP: the viability preview fans out to every BusinessTypeCriteria row (9 today), each
    // potentially a DENUE call plus one population-density lookup — several times the cost of a
    // single "geomarketing" request, so it gets its own, tighter budget rather than sharing that
    // one and silently eating a visitor's whole DENUE allowance in one listing-detail page view.
    options.AddPolicy("viability", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));
    // Per-IP: each call is a paid, per-request Anthropic API call (ListingDraftParsingService's
    // autofill, and ListingDescriptionGenerationService's description draft — same Owner-only
    // listing-form AI budget, shared rather than given two near-identical policies) — same
    // budget-conscious reasoning as "fact-sheet"/"viability" above, not that this is abuse-prone
    // (it's Owner-only), just that a buggy client retry loop shouldn't run up a bill.
    options.AddPolicy("listing-draft-parse", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 10,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));
    // Per-IP: unlike listing-draft-parse above, this endpoint (MapSearchParsingService, /map's
    // natural-language search) is anonymous — anyone browsing the public map can call it, not just
    // a logged-in Owner — so it's exactly the same abuse shape as "errors"/"view-count": a scripted
    // loop could otherwise run up real Anthropic cost with no auth barrier at all. Tighter than
    // listing-draft-parse's 10/min for that reason, while still generous for a real visitor trying
    // a few phrasings.
    options.AddPolicy("map-search-parse", httpContext => RateLimitPartition.GetFixedWindowLimiter(
        partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        factory: _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 8,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));
});

// ---- CORS (Angular dev server + configurable prod origin) ----
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
                      ?? new[] { "http://localhost:4200" };
builder.Services.AddCors(options =>
{
    options.AddPolicy("Default", policy =>
        policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod());
});

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "RealEstate API", Version = "v1" });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        In = ParameterLocation.Header,
        Description = "Paste a JWT as: Bearer {token}",
        Name = "Authorization",
        Type = SecuritySchemeType.ApiKey
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            Array.Empty<string>()
        }
    });
});

var app = builder.Build();

// ---- Auto-migrate on startup (CI/CD deploys) ----
// Off by default (local dev keeps using `dotnet ef database update` by hand). EB sets
// RunMigrationsOnStartup=true so a deploy pipeline never needs direct network access to RDS —
// the instance already has it via its own security group, so the app migrates itself on boot.
if (builder.Configuration.GetValue<bool>("RunMigrationsOnStartup"))
{
    using var migrationScope = app.Services.CreateScope();
    migrationScope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.Migrate();
    migrationScope.ServiceProvider.GetRequiredService<RealEstateDbContext>().Database.Migrate();
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();

    // Dev databases drift from the model whenever a migration lands and nobody remembers to run
    // `dotnet ef database update` — that mismatch surfaces as a confusing 500 ("column ... does
    // not exist") on whatever endpoint happens to touch the changed table next, not as a clear
    // migration error. Applying pending migrations here keeps a dev DB always caught up with the
    // code it's running. Never done outside Development — a real deployment should apply
    // migrations as an explicit, reviewed release step, not implicitly on every process start.
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.MigrateAsync();
    await scope.ServiceProvider.GetRequiredService<RealEstateDbContext>().Database.MigrateAsync();
}

// First, so logging and rate limiting see the visitor's address.
if (!app.Environment.IsDevelopment())
{
    app.UseForwardedHeaders(CloudFrontForwardedHeaders.Options(await CloudFrontForwardedHeaders.LoadRangesAsync(app.Logger)));
}

app.UseMiddleware<GlobalExceptionMiddleware>();

// Basic security headers every response should carry — none of this existed before 2026-12-15.
// Skipped in Development so a local `ng serve`/Swagger session over plain http isn't fighting HSTS
// (which browsers cache per-origin and don't easily let you undo).
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.Use(async (context, next) =>
{
    context.Response.Headers.Append("X-Content-Type-Options", "nosniff");
    context.Response.Headers.Append("X-Frame-Options", "DENY");
    context.Response.Headers.Append("Referrer-Policy", "strict-origin-when-cross-origin");
    await next();
});

app.UseHttpsRedirection();
app.UseCors("Default");
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.MapControllers();

// Unauthenticated. Found 2026-12-15: a migration that conflicted with a table already present in
// prod (created out-of-band, outside EF's own history) crash-looped the app on every boot, but the
// deploy workflow's own "Verify health" step read EB's health metric seconds after rollout —
// before EB's health aggregation had sampled enough failed requests to flip from Green — and
// reported success on a prod instance that was already down. Hitting this endpoint directly, with
// retries over a longer window (see deploy-dev.yml/deploy-prod.yml), is what actually proves the
// new version is serving requests, not just that EB's rollout finished. Also pings the DB
// (CanConnectAsync, not a real query — no table/model dependency, so it can't itself fail on a
// migration mismatch) since "process is up" and "process can reach RDS" are the two ways this app
// has actually gone down before (today's migration conflict; a rotated/wrong DB credential would be
// the same failure mode as today but silent, since the process itself stays up).
app.MapGet("/health", async (ApplicationDbContext db) =>
    await db.Database.CanConnectAsync() ? Results.Ok("healthy") : Results.StatusCode(StatusCodes.Status503ServiceUnavailable));

app.Run();
