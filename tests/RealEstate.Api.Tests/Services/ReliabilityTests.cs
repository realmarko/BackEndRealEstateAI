using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using RealEstate.Api.Controllers;
using RealEstate.Api.Data;
using RealEstate.Api.Models.DTOs;
using RealEstate.Api.Models.Entities;
using RealEstate.Api.Services;

namespace RealEstate.Api.Tests.Services;

// Covers the four reliability scenarios from the .NET reliability audit (dependency outage,
// HTTP 429/503, duplicate retries under the same Idempotency-Key, and mid-request cancellation).
//
// No WebApplicationFactory host here on purpose: ApplicationDbContext is wired to a real
// NpgsqlDataSource with PostGIS/NetTopologySuite type mapping (Program.cs), which the in-memory/
// SQLite providers a WebApplicationFactory would swap in can't satisfy — spinning one up would
// need a real (or Testcontainers) Postgres, out of scope for this pass. These tests instead hit
// the same seams a WebApplicationFactory test would (the real resilience pipeline via DI, a real
// EF Core provider, the real controller), just without the ASP.NET hosting layer around them.
public class ReliabilityTests
{
    // --- 1) External dependency outage / HTTP 429 & 503: the shared Polly pipeline retries ---

    [Fact]
    public async Task ExternalApiResilience_RetriesTransient503ThenSucceeds()
    {
        var handler = new SequencedHandler(
            () => new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable),
            () => new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable),
            () => new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent("ok") });

        var services = new ServiceCollection();
        services.AddHttpClient("under-test")
            .AddExternalApiResilience()
            .ConfigurePrimaryHttpMessageHandler(() => handler);
        await using var provider = services.BuildServiceProvider();

        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("under-test");
        var response = await client.GetAsync("https://example.invalid/denue");

        response.IsSuccessStatusCode.Should().BeTrue();
        handler.CallCount.Should().Be(3, "two 503s should be retried before the pipeline gives up");
    }

    [Fact]
    public async Task ExternalApiResilience_RetriesTooManyRequestsThenSucceeds()
    {
        var handler = new SequencedHandler(
            () => new HttpResponseMessage(System.Net.HttpStatusCode.TooManyRequests),
            () => new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent("ok") });

        var services = new ServiceCollection();
        services.AddHttpClient("under-test")
            .AddExternalApiResilience()
            .ConfigurePrimaryHttpMessageHandler(() => handler);
        await using var provider = services.BuildServiceProvider();

        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("under-test");
        var response = await client.GetAsync("https://example.invalid/places");

        response.StatusCode.Should().Be(System.Net.HttpStatusCode.OK);
        handler.CallCount.Should().Be(2);
    }

    [Fact]
    public async Task ExternalApiResilience_ExhaustedRetries_SurfacesLastFailureInsteadOfHanging()
    {
        var handler = new SequencedHandler(
            () => new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable),
            () => new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable),
            () => new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable),
            () => new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable));

        var services = new ServiceCollection();
        services.AddHttpClient("under-test")
            .AddExternalApiResilience()
            .ConfigurePrimaryHttpMessageHandler(() => handler);
        await using var provider = services.BuildServiceProvider();

        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("under-test");
        var response = await client.GetAsync("https://example.invalid/denue");

        // 1 initial attempt + 3 retries = 4, then the pipeline gives up and returns the last
        // (failed) response rather than retrying forever — a dependency that's truly down must
        // not turn into an unbounded hang for the caller.
        response.StatusCode.Should().Be(System.Net.HttpStatusCode.ServiceUnavailable);
        handler.CallCount.Should().Be(4);
    }

    [Fact]
    public async Task ExternalApiResilience_NeverRetriesANonIdempotentPost()
    {
        // GooglePlacesService/ListingDraftParsingService/etc. all POST (search queries, billed LLM
        // prompts) — retrying one of those on a transient 503 would silently duplicate a real,
        // possibly billed, side effect. Only GET/HEAD/OPTIONS/TRACE may be retried.
        var handler = new SequencedHandler(
            () => new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable),
            () => new HttpResponseMessage(System.Net.HttpStatusCode.OK));

        var services = new ServiceCollection();
        services.AddHttpClient("under-test")
            .AddExternalApiResilience()
            .ConfigurePrimaryHttpMessageHandler(() => handler);
        await using var provider = services.BuildServiceProvider();

        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("under-test");
        var response = await client.PostAsync("https://example.invalid/anthropic", new StringContent("{}"));

        response.StatusCode.Should().Be(System.Net.HttpStatusCode.ServiceUnavailable, "a failed POST must surface immediately, not be silently replayed");
        handler.CallCount.Should().Be(1);
    }

    // --- 2) Cancellation mid-request: a client-aborted request must not keep running/retrying ---

    [Fact]
    public async Task ExternalApiResilience_HonorsCancellationInsteadOfRetrying()
    {
        var handler = new SequencedHandler(
            () => new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable));

        var services = new ServiceCollection();
        services.AddHttpClient("under-test")
            .AddExternalApiResilience()
            .ConfigurePrimaryHttpMessageHandler(() => handler);
        await using var provider = services.BuildServiceProvider();

        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("under-test");
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var act = async () => await client.GetAsync("https://example.invalid/denue", cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        handler.CallCount.Should().Be(0, "an already-cancelled request must not even attempt the call, let alone retry it");
    }

    // --- 3) Duplicate retries with the same Idempotency-Key must not create a duplicate side effect ---

    [Fact]
    public async Task InquiriesController_Create_SameIdempotencyKeyTwice_InsertsOnlyOneInquiryAndSendsOneEmail()
    {
        await using var db = MakeDb();
        var listing = SeedListing(db);

        var emailService = new Mock<IEmailService>();
        var factSheetBuilder = new Mock<IFactSheetBuilderService>();
        factSheetBuilder.Setup(f => f.BuildAsync(It.IsAny<Listing>())).ReturnsAsync([1, 2, 3]);
        var controller = MakeAnonymousController(db, emailService.Object, factSheetBuilder.Object);

        var dto = new InquiryCreateDto
        {
            ListingId = listing.Id,
            SenderName = "Juan Pérez",
            SenderEmail = "juan@example.com",
            Message = "Me interesa esta propiedad",
            Timeline = PurchaseTimeline.ReadyNow
        };
        const string idempotencyKey = "client-generated-key-123";

        var first = await controller.Create(dto, idempotencyKey);
        // Simulates the client retrying after a timeout/dropped connection on a request that had
        // actually already succeeded server-side.
        var retry = await controller.Create(dto, idempotencyKey);

        first.Should().BeOfType<NoContentResult>();
        retry.Should().BeOfType<NoContentResult>();
        db.Inquiries.Count().Should().Be(1);
        emailService.Verify(
            e => e.SendAsync(dto.SenderEmail, dto.SenderName, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<EmailAttachment>()),
            Times.Once);
    }

    [Fact]
    public async Task InquiriesController_Create_DifferentIdempotencyKeys_InsertsBoth()
    {
        await using var db = MakeDb();
        var listing = SeedListing(db);
        var controller = MakeAnonymousController(db, new Mock<IEmailService>().Object, new Mock<IFactSheetBuilderService>().Object);

        var dto = new InquiryCreateDto { ListingId = listing.Id, SenderName = "A", SenderEmail = "a@example.com", Message = "hola" };

        await controller.Create(dto, "key-1");
        await controller.Create(dto, "key-2");

        db.Inquiries.Count().Should().Be(2, "two genuinely different submissions must not be deduplicated against each other");
    }

    [Fact]
    public async Task InquiriesController_Create_NoIdempotencyKey_StillInsertsNormally()
    {
        await using var db = MakeDb();
        var listing = SeedListing(db);
        var controller = MakeAnonymousController(db, new Mock<IEmailService>().Object, new Mock<IFactSheetBuilderService>().Object);

        var dto = new InquiryCreateDto { ListingId = listing.Id, SenderName = "A", SenderEmail = "a@example.com", Message = "hola" };

        var result = await controller.Create(dto, idempotencyKey: null);

        result.Should().BeOfType<NoContentResult>();
        db.Inquiries.Count().Should().Be(1);
    }

    // --- 4) Refresh-token rotation stays atomic: no step can leave a half-applied result ---
    //
    // ApplicationDbContext's model carries several Postgres-specific geometry column types
    // (GENERATED ALWAYS, geometry(Point,4326) store types for PostGIS) that neither the InMemory
    // provider (no ExecuteUpdateAsync support — RefreshTokenService.TryClaimAsync/RotateAsync both
    // depend on it) nor Sqlite (no PostGIS store-type strings) can stand in for, so RotateAsync's
    // own DB-level atomicity isn't exercised here — that needs a real Postgres (e.g.
    // Testcontainers) integration test, out of scope for this pass. What IS verified at this
    // level: AuthController.Refresh calls the new atomic RotateAsync exactly once instead of the
    // old CreateAsync-then-LinkReplacementAsync pair it used to call as two separate, independently
    // failable round trips.
    [Fact]
    public async Task AuthController_Refresh_UsesAtomicRotateInsteadOfTwoSeparateWrites()
    {
        var user = new ApplicationUser { Id = Guid.NewGuid(), Email = "user@example.com", UserName = "user@example.com", EmailConfirmed = true, FirstName = "Juan", LastName = "Pérez" };
        var existingToken = new RefreshToken { Id = Guid.NewGuid(), UserId = user.Id, TokenHash = "hash", ExpiresAt = DateTime.UtcNow.AddDays(1) };

        var refreshTokenService = new Mock<IRefreshTokenService>();
        refreshTokenService.Setup(s => s.FindAnyAsync("raw-token")).ReturnsAsync(existingToken);
        refreshTokenService.Setup(s => s.TryRotateAsync(existingToken.Id, user.Id, It.IsAny<string?>()))
            .ReturnsAsync((("new-raw-token", new RefreshToken { Id = Guid.NewGuid(), UserId = user.Id, TokenHash = "new-hash", ExpiresAt = DateTime.UtcNow.AddDays(60) }) as (string, RefreshToken)?));

        var userManager = MockUserManager();
        userManager.Setup(m => m.FindByIdAsync(user.Id.ToString())).ReturnsAsync(user);
        userManager.Setup(m => m.GetRolesAsync(user)).ReturnsAsync(["Buyer"]);
        var tokenService = new Mock<ITokenService>();
        tokenService.Setup(t => t.CreateToken(user, It.IsAny<IList<string>>())).Returns(("jwt", DateTime.UtcNow.AddHours(1)));

        var controller = MakeController(userManager, tokenService: tokenService, refreshTokenService: refreshTokenService);

        var result = await controller.Refresh(new RefreshRequestDto { RefreshToken = "raw-token" });

        result.Result.Should().BeNull("a successful refresh returns the DTO directly, not a wrapped ActionResult");
        refreshTokenService.Verify(s => s.TryRotateAsync(existingToken.Id, user.Id, It.IsAny<string?>()), Times.Once);
        refreshTokenService.Verify(s => s.CreateAsync(It.IsAny<Guid>(), It.IsAny<string?>()), Times.Never,
            "rotation must go through the atomic TryRotateAsync, not a separate claim-then-create sequence");
    }

    [Fact]
    public async Task AuthController_Refresh_LostRace_ReturnsUnauthorizedWithoutMintingANewToken()
    {
        var user = new ApplicationUser { Id = Guid.NewGuid(), Email = "user@example.com", UserName = "user@example.com", EmailConfirmed = true, FirstName = "Juan", LastName = "Pérez" };
        var existingToken = new RefreshToken { Id = Guid.NewGuid(), UserId = user.Id, TokenHash = "hash", ExpiresAt = DateTime.UtcNow.AddDays(1) };

        var refreshTokenService = new Mock<IRefreshTokenService>();
        refreshTokenService.Setup(s => s.FindAnyAsync("raw-token")).ReturnsAsync(existingToken);
        // A concurrent request already claimed/revoked this exact token a moment earlier.
        refreshTokenService.Setup(s => s.TryRotateAsync(existingToken.Id, user.Id, It.IsAny<string?>()))
            .ReturnsAsync(((string, RefreshToken)?)null);

        var userManager = MockUserManager();
        userManager.Setup(m => m.FindByIdAsync(user.Id.ToString())).ReturnsAsync(user);
        var controller = MakeController(userManager, refreshTokenService: refreshTokenService);

        var result = await controller.Refresh(new RefreshRequestDto { RefreshToken = "raw-token" });

        result.Result.Should().BeOfType<UnauthorizedResult>();
    }

    // --- Shared fixtures ---

    private static ApplicationDbContext MakeDb()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new ApplicationDbContext(options);
    }

    private static Listing SeedListing(ApplicationDbContext db)
    {
        var listing = new Listing
        {
            Id = Guid.NewGuid(),
            OwnerId = Guid.NewGuid(),
            Title = "Terreno comercial en venta",
            Price = 1_500_000m,
            Address = new ListingAddress { Street = "Av. Siempre Viva 123", Colonia = "Centro", City = "Puebla" }
        };
        db.Listings.Add(listing);
        db.SaveChanges();
        return listing;
    }

    // --- AuthController fixtures (trimmed copy of AuthControllerTests' helpers — only what
    // AuthController_Refresh_UsesAtomicRotateInsteadOfTwoSeparateWrites needs) ---

    private static Mock<UserManager<ApplicationUser>> MockUserManager()
    {
        var store = new Mock<IUserStore<ApplicationUser>>();
        return new Mock<UserManager<ApplicationUser>>(store.Object, null!, null!, null!, null!, null!, null!, null!, null!);
    }

    private static AuthController MakeController(
        Mock<UserManager<ApplicationUser>> userManager,
        Mock<ITokenService>? tokenService = null,
        Mock<IRefreshTokenService>? refreshTokenService = null)
    {
        var roleStore = new Mock<IRoleStore<IdentityRole<Guid>>>();
        var roleManager = new Mock<RoleManager<IdentityRole<Guid>>>(roleStore.Object, null!, null!, null!, null!);
        var ownersDbOptions = new DbContextOptionsBuilder<RealEstateDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;

        return new AuthController(
            userManager.Object,
            roleManager.Object,
            new RealEstateDbContext(ownersDbOptions),
            (tokenService ?? new Mock<ITokenService>()).Object,
            (refreshTokenService ?? new Mock<IRefreshTokenService>()).Object,
            new Mock<IEmailService>().Object,
            NullLogger<AuthController>.Instance,
            new Mock<IGoogleTokenValidator>().Object,
            new Mock<IFacebookTokenValidator>().Object,
            Options.Create(new FrontendOptions { BaseUrl = "https://dev.espacial.com.mx" }),
            Options.Create(new GoogleOptions { ClientId = "test-google-client-id" }),
            Options.Create(new FacebookOptions { AppId = "test-fb-app-id", AppSecret = "test-fb-app-secret" }));
    }

    // InquiriesController.Create reads User.TryGetUserId() unconditionally (anonymous endpoint,
    // optionally linking the inquiry to a signed-in sender) — needs a non-null, just-unauthenticated
    // ClaimsPrincipal, same as a real anonymous request would carry.
    private static InquiriesController MakeAnonymousController(ApplicationDbContext db, IEmailService emailService, IFactSheetBuilderService factSheetBuilder) =>
        new(db, emailService, factSheetBuilder, NullLogger<InquiriesController>.Instance)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity()) }
            }
        };

    // A fake HttpMessageHandler that returns one response per call from a fixed sequence (and
    // throws if called more times than the sequence has entries, so an unexpected extra retry
    // fails the test loudly instead of silently returning null).
    private sealed class SequencedHandler : HttpMessageHandler
    {
        private readonly Queue<Func<HttpResponseMessage>> _responses;
        public int CallCount { get; private set; }

        public SequencedHandler(params Func<HttpResponseMessage>[] responses) => _responses = new Queue<Func<HttpResponseMessage>>(responses);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CallCount++;
            if (_responses.Count == 0)
                throw new InvalidOperationException("SequencedHandler ran out of canned responses — the pipeline retried more times than expected.");
            return Task.FromResult(_responses.Dequeue()());
        }
    }
}
