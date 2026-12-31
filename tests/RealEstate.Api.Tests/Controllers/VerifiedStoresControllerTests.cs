using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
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

    [Fact]
    public async Task A_saved_store_shows_up_in_DENUE_lookups_and_cannot_be_saved_twice()
    {
        await using var db = new ApplicationDbContext(_options);
        db.BusinessTypeCriteria.Add(new BusinessTypeCriteria { Key = "supermarket_bodega_aurrera", DisplayName = "Bodega Aurrera", DenueSearchTerm = "bodega aurrera" });
        await db.SaveChangesAsync();
        var controller = new VerifiedStoresController(db, TimeProvider.System);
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
