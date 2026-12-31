using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Mvc;
using Moq;
using RealEstate.Api.Controllers;
using RealEstate.Api.Models.DTOs;
using RealEstate.Api.Services;
using Xunit;

namespace RealEstate.Api.Tests.Controllers;

public class PlacesCountTests
{
    // Places turned off is a normal state, not an error, and must not read as "no competitors".
    [Fact]
    public async Task Answers_200_marked_as_not_asked_when_places_is_off()
    {
        var places = new Mock<IGooglePlacesService>();
        places.Setup(p => p.IsEnabled).Returns(false);
        places.Setup(p => p.SearchNearbyAsync(It.IsAny<string>(), It.IsAny<double>(), It.IsAny<double>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var controller = (GeomarketingController)RuntimeHelpers.GetUninitializedObject(typeof(GeomarketingController));
        typeof(GeomarketingController).GetField("_placesService", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(controller, places.Object);

        var response = await controller.PlacesCount("autozone", 18.874, -98.455, 2500, CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(response.Result);
        Assert.True(Assert.IsType<BusinessDensityDto>(ok.Value).NotAsked);
    }
}
