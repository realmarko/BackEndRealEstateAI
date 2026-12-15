using RealEstate.Api.Models.DTOs;
using RealEstate.Api.Models.Entities;

namespace RealEstate.Api.Extensions;

public static class ListingExtensions
{
    // Shown instead of the owner's real email to anyone who hasn't signed in — never sent at all
    // in that case, not just hidden by the frontend's CSS blur. Mirrors AgentsController's
    // RedactedEmail; kept as its own copy since the two aren't allowed to share a project
    // reference in either direction.
    private const string RedactedOwnerEmail = "•••••••@•••••.com";

    // Same redaction rule, applied to the free-text owner-contact fields (ListingsController.
    // UpdateOwnerContact) for the same reason: an anonymous visitor must never receive the real
    // email/phone in the response body, not just have it hidden by the frontend's CSS blur.
    private const string RedactedOwnerContactPhone = "••• ••• ••••";

    /// <summary>Maps a Listing entity (with its Images, Owner, and Address loaded) to the API's
    /// ListingDto shape. Shared by ListingsController, AgentsController, FavoritesController, and
    /// FraccionamientosController so all four return listings in exactly the same shape.
    /// isAuthenticated must be passed explicitly by every caller (no default) so an anonymous
    /// endpoint can never forget to redact OwnerEmail by omission.</summary>
    public static ListingDto ToDto(this Listing l, bool isAuthenticated) => new()
    {
        Id = l.Id,
        Title = l.Title,
        Description = l.Description,
        ListingType = l.ListingType.ToString(),
        PropertyType = l.PropertyType.ToString(),
        Status = l.Status.ToString(),
        Price = l.Price,
        PriceOnRequest = l.PriceOnRequest,
        Currency = l.Currency,
        Street = l.Address?.Street ?? string.Empty,
        Colonia = l.Address?.Colonia ?? string.Empty,
        City = l.Address?.City ?? string.Empty,
        State = l.Address?.State ?? string.Empty,
        ZipCode = l.Address?.ZipCode ?? string.Empty,
        Country = l.Address?.Country ?? string.Empty,
        BrokerageId = l.BrokerageId,
        HideAgentContact = l.HideAgentContact,
        OwnerContactName = l.OwnerContactName,
        OwnerContactPhone = isAuthenticated || l.OwnerContactPhone is null ? l.OwnerContactPhone : RedactedOwnerContactPhone,
        OwnerContactEmail = isAuthenticated || l.OwnerContactEmail is null ? l.OwnerContactEmail : RedactedOwnerEmail,
        Latitude = l.Latitude,
        Longitude = l.Longitude,
        Bedrooms = l.Bedrooms,
        Bathrooms = l.Bathrooms,
        AreaSqFt = l.AreaSqFt,
        YearBuilt = l.YearBuilt,
        ParkingSpaces = l.ParkingSpaces,
        ParkingIsCovered = l.ParkingIsCovered,
        Floors = l.Floors,
        LotSizeSqm = l.LotSizeSqm,
        GardenSizeSqm = l.GardenSizeSqm,
        HasHeatingCooling = l.HasHeatingCooling,
        HasRoofGarden = l.HasRoofGarden,
        HoaFee = l.HoaFee,
        VideoTourUrl = l.VideoTourUrl,
        ConstructionCondition = l.ConstructionCondition?.ToString(),
        FacadeOrientation = l.FacadeOrientation?.ToString(),
        HasNaturalGas = l.HasNaturalGas,
        HasLpGas = l.HasLpGas,
        HasCistern = l.HasCistern,
        CisternCapacityLiters = l.CisternCapacityLiters,
        HasWell = l.HasWell,
        HasKitchen = l.HasKitchen,
        HasLivingRoom = l.HasLivingRoom,
        HasDiningRoom = l.HasDiningRoom,
        HasPool = l.HasPool,
        HasTerrace = l.HasTerrace,
        HasBalcony = l.HasBalcony,
        HasServiceRoom = l.HasServiceRoom,
        HasLaundryArea = l.HasLaundryArea,
        HasStorageRoom = l.HasStorageRoom,
        HasGym = l.HasGym,
        HasSecurity = l.HasSecurity,
        HasElevator = l.HasElevator,
        HasBbqArea = l.HasBbqArea,
        LandUseZoning = l.LandUseZoning,
        LandUseCategoryId = l.LandUseCategoryId,
        LandTenure = l.LandTenure?.ToString(),
        HasEjidalCertificate = l.HasEjidalCertificate,
        CosCoefficient = l.CosCoefficient,
        CusCoefficient = l.CusCoefficient,
        MaxHeightMeters = l.MaxHeightMeters,
        IsFreeOfLiens = l.IsFreeOfLiens,
        HasPropertyTaxDebt = l.HasPropertyTaxDebt,
        HasWaterDebt = l.HasWaterDebt,
        AcceptsCashPayment = l.AcceptsCashPayment,
        AcceptsBankFinancing = l.AcceptsBankFinancing,
        AcceptsInfonavitFovissste = l.AcceptsInfonavitFovissste,
        FrontageWidthMeters = l.FrontageWidthMeters,
        FrontageDepthMeters = l.FrontageDepthMeters,
        CommercialUnitCount = l.CommercialUnitCount,
        HasApartmentUnit = l.HasApartmentUnit,
        HasPotableWater = l.HasPotableWater,
        HasDrainage = l.HasDrainage,
        HasElectricity = l.HasElectricity,
        HasThreePhaseElectricity = l.HasThreePhaseElectricity,
        HasTelecomService = l.HasTelecomService,
        HasVehicleAccess = l.HasVehicleAccess,
        HasPavedStreet = l.HasPavedStreet,
        AccessPointLatitude = l.AccessPointLatitude,
        AccessPointLongitude = l.AccessPointLongitude,
        HasNearbyUTurn = l.HasNearbyUTurn,
        IsCornerLot = l.IsCornerLot,
        StreetFrontageCount = l.StreetFrontageCount,
        PrimaryVialidadType = l.PrimaryVialidadType?.ToString(),
        LotShape = l.LotShape?.ToString(),
        Topography = l.Topography?.ToString(),
        IsFloodRiskZone = l.IsFloodRiskZone,
        CadastralValue = l.CadastralValue,
        OwnerId = l.OwnerId,
        OwnerName = l.Owner is null ? string.Empty : $"{l.Owner.FirstName} {l.Owner.LastName}",
        OwnerEmail = isAuthenticated ? (l.Owner?.Email ?? string.Empty) : RedactedOwnerEmail,
        CreatedAt = l.CreatedAt,
        ImageUrls = l.Images.OrderBy(i => i.SortOrder).Select(i => i.Url).ToList(),
        ViewCount = l.ViewCount,
        // Every stored row already cleared the 80% threshold (see ListingViabilityMatch's own
        // comment) — nothing here needs a Score >= 80 check of its own.
        ViableForBusinessTypes = l.ViabilityMatches.Select(m => m.BusinessTypeKey).ToList()
    };
}
