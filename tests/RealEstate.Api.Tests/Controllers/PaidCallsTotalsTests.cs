using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Moq;
using RealEstate.Api.Controllers;
using RealEstate.Api.Data;
using RealEstate.Api.Models.DTOs;
using RealEstate.Api.Models.Entities;
using RealEstate.Api.Services;
using Xunit;

namespace RealEstate.Api.Tests.Controllers;

public class PaidCallsTotalsTests
{
    // Thursday 31 December 2026, noon in Mexico City: the case where 30 days miss the 1st.
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Totals_cover_today_this_week_and_the_whole_month()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new ApplicationDbContext(options);
        void Add(int month, int day, int status) => db.PaidApiCalls.Add(new PaidApiCall
        {
            CreatedAt = new DateTime(2026, month, day, 18, 0, 0, DateTimeKind.Utc), Service = "routes", Page = "/", StatusCode = status
        });
        Add(12, 31, 200);
        Add(12, 29, 429);
        Add(12, 1, 200);
        Add(11, 30, 200);
        await db.SaveChangesAsync();

        var clock = new Mock<TimeProvider>();
        clock.Setup(c => c.GetUtcNow()).Returns(Now);
        var controller = new PaidCallsController(db, Options.Create(new GoogleMapsOptions()), clock.Object);

        var response = await controller.Get("day");

        var totals = Assert.IsType<PaidCallsDto>(Assert.IsType<OkObjectResult>(response.Result).Value).Totals;
        Assert.Equal(["today:1:0", "week:1:1", "month:2:1"], totals.Select(t => $"{t.Range}:{t.Accepted}:{t.Rejected}"));
    }
}
