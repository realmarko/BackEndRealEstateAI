using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Moq;
using RealEstate.Api.Controllers;
using RealEstate.Api.Data;
using RealEstate.Api.Models.DTOs;
using RealEstate.Api.Models.Entities;
using RealEstate.Api.Services;

namespace RealEstate.Api.Tests.Controllers;

public class VerifiedStoresControllerTests
{
    private readonly DbContextOptions<ApplicationDbContext> _options = new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString())
        .Options;

    private sealed class Factory(DbContextOptions<ApplicationDbContext> options) : IDbContextFactory<ApplicationDbContext>
    {
        public ApplicationDbContext CreateDbContext() => new(options);
    }

    private const string Secret = "test-shared-secret";

    private static VerifiedStoresController Controller(ApplicationDbContext db, IProdSyncService? prod = null, string? header = null)
    {
        var controller = new VerifiedStoresController(db, TimeProvider.System, prod ?? Mock.Of<IProdSyncService>(),
            Options.Create(new ProdSyncOptions { SharedSecret = Secret }))
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        if (header is not null) controller.Request.Headers["X-Prod-Sync-Secret"] = header;
        return controller;
    }

    [Fact]
    public async Task Import_needs_the_shared_secret_and_does_not_duplicate()
    {
        await using var db = new ApplicationDbContext(_options);
        db.BusinessTypeCriteria.Add(new BusinessTypeCriteria { Key = "oxxo", DisplayName = "Oxxo", DenueSearchTerm = "oxxo" });
        await db.SaveChangesAsync();
        var dto = new SaveVerifiedStoreDto("oxxo", null, 19.0, -98.2, "Visita", new DateOnly(2026, 12, 1));

        Assert.IsType<UnauthorizedResult>((await Controller(db).ProdSyncImport(dto, CancellationToken.None)).Result);
        Assert.IsType<UnauthorizedResult>((await Controller(db, header: "wrong").ProdSyncImport(dto, CancellationToken.None)).Result);
        Assert.IsType<OkObjectResult>((await Controller(db, header: Secret).ProdSyncImport(dto, CancellationToken.None)).Result);
        Assert.IsType<ConflictObjectResult>((await Controller(db, header: Secret).ProdSyncImport(dto, CancellationToken.None)).Result);
        Assert.Equal(1, await db.VerifiedStores.CountAsync());
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(false, false, false)]
    public async Task A_store_is_marked_sent_only_when_production_has_it(bool success, bool alreadyExists, bool marked)
    {
        await using var db = new ApplicationDbContext(_options);
        var store = new VerifiedStore { ChainTerm = "oxxo", Latitude = 19, Longitude = -98.2, Source = "Visita" };
        db.VerifiedStores.Add(store);
        await db.SaveChangesAsync();
        var prod = new Mock<IProdSyncService>();
        prod.Setup(p => p.SendStoreToProdAsync(It.IsAny<VerifiedStore>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ProdSyncResult(success, alreadyExists, null));

        await Controller(db, prod.Object).SendToProd(store.Id, CancellationToken.None);

        Assert.Equal(marked, store.SentToProdAt is not null);
    }

    [Fact]
    public async Task A_saved_store_shows_up_in_DENUE_lookups_and_cannot_be_saved_twice()
    {
        await using var db = new ApplicationDbContext(_options);
        db.BusinessTypeCriteria.Add(new BusinessTypeCriteria { Key = "supermarket_bodega_aurrera", DisplayName = "Bodega Aurrera", DenueSearchTerm = "bodega aurrera" });
        await db.SaveChangesAsync();
        var controller = Controller(db);
        var dto = new SaveVerifiedStoreDto("bodega aurrera", null, 19.0, -98.2, "Visita en campo", new DateOnly(2026, 12, 1));

        Assert.IsType<OkObjectResult>((await controller.Create(dto, CancellationToken.None)).Result);
        Assert.IsType<ConflictObjectResult>((await controller.Create(dto, CancellationToken.None)).Result);

        var denue = new Mock<IDenueService>();
        denue.Setup(d => d.ListNearbyAsync(It.IsAny<string>(), It.IsAny<double>(), It.IsAny<double>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        var lookups = new VerifiedStoreDenueService(denue.Object, new Factory(_options));

        Assert.Equal(1, await lookups.CountNearbyAsync("bodega aurrera", 19.001, -98.2, 500));
        Assert.Equal(0, await lookups.CountNearbyAsync("bodega aurrera", 19.02, -98.2, 500));
        Assert.Equal(0, await lookups.CountNearbyAsync("oxxo", 19.001, -98.2, 500));
    }
}
