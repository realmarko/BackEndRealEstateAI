using RealEstate.Api.Extensions;
using RealEstate.Api.Models.DTOs;
using RealEstate.Api.Models.Entities;

namespace RealEstate.Api.Tests.Services;

public class ListingSearchExtensionsTests
{
    private static Listing Make(string title, bool? corner = null, bool? cash = null, string colonia = "Centro") => new()
    {
        Id = Guid.NewGuid(),
        Title = title,
        IsCornerLot = corner,
        AcceptsCashPayment = cash,
        Address = new() { Colonia = colonia }
    };

    private static List<string> Titles(ListingSearchQuery q, params Listing[] listings) =>
        listings.AsQueryable().ApplyFilters(q).Select(l => l.Title).ToList();

    [Fact]
    public void CornerLotFalse_ExcludesUnknown()
    {
        var result = Titles(new() { CornerLot = false }, Make("a", corner: true), Make("b", corner: false), Make("c"));

        Assert.Equal(["b"], result);
    }

    [Theory]
    [InlineData(PavedStreetFilter.Paved, "paved")]
    [InlineData(PavedStreetFilter.Unpaved, "unpaved")]
    [InlineData(PavedStreetFilter.Unspecified, "unknown")]
    public void PavedStreet_SeparatesTheThreeAnswers(PavedStreetFilter filter, string expected)
    {
        var paved = Make("paved");
        paved.HasPavedStreet = true;
        var unpaved = Make("unpaved");
        unpaved.HasPavedStreet = false;

        var result = Titles(new() { PavedStreet = filter }, paved, unpaved, Make("unknown"));

        Assert.Equal([expected], result);
    }

    [Fact]
    public void Search_MatchesTitleOrAddressIgnoringCase()
    {
        var result = Titles(
            new() { Search = "  ANGEL " },
            Make("Casa Angelópolis"),
            Make("Terreno", colonia: "San Angel"),
            Make("Local"));

        Assert.Equal(["Casa Angelópolis", "Terreno"], result);
    }

    [Fact]
    public void Search_MatchesAcrossAddressParts()
    {
        var result = Titles(new() { Search = "san angel, " }, Make("a", colonia: "San Angel"), Make("b"));

        Assert.Equal(["a"], result);
    }

    [Fact]
    public void Filters_Combine()
    {
        var result = Titles(
            new() { CornerLot = true, AcceptsCashPayment = true },
            Make("a", corner: true, cash: true),
            Make("b", corner: true, cash: false),
            Make("c", corner: false, cash: true));

        Assert.Equal(["a"], result);
    }
}
