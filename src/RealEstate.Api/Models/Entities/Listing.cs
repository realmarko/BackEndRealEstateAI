using NetTopologySuite.Geometries;

namespace RealEstate.Api.Models.Entities;

public class Listing
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OwnerId { get; set; }
    public ApplicationUser? Owner { get; set; }

    // Which of the owning agent's brokerages this listing is published under — null for an
    // independent agent, or an agent who hasn't picked one. No EF-enforced FK: Brokerage lives in
    // RealEstateDbContext, Listing lives here (ApplicationDbContext), same cross-context
    // limitation as OwnerId's relationship to Agent. Validated against the caller's own
    // AgentBrokerages in ListingsController.Create/Update instead.
    public int? BrokerageId { get; set; }

    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;

    public ListingType ListingType { get; set; }
    public PropertyType PropertyType { get; set; }
    public ListingStatus Status { get; set; } = ListingStatus.Active;

    public decimal Price { get; set; }
    public string Currency { get; set; } = "MXN";
    // Lets an owner explicitly publish without a number (commercial/land listings especially
    // often go this route) instead of leaving Price at 0 — ListingsController.Create/Update
    // reject Price <= 0 unless this is set, and the frontend shows "Price on request" instead of
    // a misleading "$0" whenever it's true.
    public bool PriceOnRequest { get; set; }

    // Admin-only override (ListingsController.UpdateOwnerContact) for when the account that
    // actually owns this listing row is an agent representing the real property owner — lets an
    // admin swap the listing-detail contact card from that agent's info to the real owner's own,
    // free-text contact instead (the owner often has no account here at all, which is why this
    // is plain text rather than a link to an Owner/Agent profile). HideAgentContact alone, not a
    // derived "has owner contact info" check, controls which card the frontend shows — an admin
    // can fill these in ahead of time without immediately switching the public-facing card.
    public bool HideAgentContact { get; set; }
    public string? OwnerContactName { get; set; }
    public string? OwnerContactPhone { get; set; }
    public string? OwnerContactEmail { get; set; }

    public ListingAddress? Address { get; set; }

    // Incremented by POST /api/listings/{id}/view (ListingsController) — same convention as
    // Agent.ViewCount: raw per-load counter, deduplicated client-side via localStorage rather
    // than server-side.
    public int ViewCount { get; set; }

    // Used for Google Maps pins
    public double Latitude { get; set; }
    public double Longitude { get; set; }

    // DB-computed (GENERATED ALWAYS AS ... STORED from Latitude/Longitude — see
    // ApplicationDbContext.OnModelCreating) and GIST-indexed, matching AgebPopulation.Boundary /
    // MunicipalBoundary.Boundary's convention. Never set from app code — Latitude/Longitude stay
    // the source of truth; this exists only so the map's bounding-box search
    // (ListingsController.Search) can use ST_Intersects with a real spatial index instead of a
    // plain B-tree on (Latitude, Longitude), which can't efficiently satisfy a 2D range query.
    public Point? Location { get; set; }

    public int Bedrooms { get; set; }
    public decimal Bathrooms { get; set; }
    public int AreaSqFt { get; set; }
    public int? YearBuilt { get; set; }
    public int? ParkingSpaces { get; set; }
    // Only meaningful when ParkingSpaces is set — whether those spaces are a roofed garage/
    // carport vs. an open-air pad.
    public bool? ParkingIsCovered { get; set; }
    public int? Floors { get; set; }
    public decimal? LotSizeSqm { get; set; }
    public decimal? GardenSizeSqm { get; set; }
    public bool HasHeatingCooling { get; set; }
    public bool HasRoofGarden { get; set; }
    public decimal? HoaFee { get; set; }
    public string? VideoTourUrl { get; set; }
    // Nueva/Usada/Remodelada/EnObra — not meaningful for raw land, same as YearBuilt above.
    public ConstructionConditionType? ConstructionCondition { get; set; }
    public CardinalOrientationType? FacadeOrientation { get; set; }
    public bool? HasNaturalGas { get; set; }
    // "Gas estacionario" in Mexican listings — an LP tank, as opposed to piped natural gas above.
    public bool? HasLpGas { get; set; }
    // A rooftop/underground water storage tank — common even in apartment buildings in Mexico
    // given irregular municipal water pressure/schedules, so (unlike HasWell below) this applies
    // to any property type.
    public bool? HasCistern { get; set; }
    // Only meaningful when HasCistern is true — frontend only shows/submits this when the
    // cistern checkbox is checked, but left nullable/unconstrained here at the entity level,
    // same as every other optional detail field on this model (nothing stops a stale value from
    // sitting here if HasCistern later gets unchecked; not worth a DB constraint for that).
    public decimal? CisternCapacityLiters { get; set; }
    // An on-site well — frontend-gated to hide/disable this for PropertyType.Apartment (not
    // something a single apartment unit would have its own well for), but left ungated here at
    // the entity/DB level, same as every other optional boolean on this model.
    public bool? HasWell { get; set; }

    // Room checkboxes + amenities — frontend-gated to House/CondoHouse/Apartment (see
    // ListingFormComponent.isHouseOrApartment()), same ungated-at-the-entity-level treatment as
    // every other optional boolean above.
    public bool? HasKitchen { get; set; }
    public bool? HasLivingRoom { get; set; }
    public bool? HasDiningRoom { get; set; }
    public bool? HasPool { get; set; }
    public bool? HasTerrace { get; set; }
    public bool? HasBalcony { get; set; }
    public bool? HasServiceRoom { get; set; }
    public bool? HasLaundryArea { get; set; }
    public bool? HasStorageRoom { get; set; }
    public bool? HasGym { get; set; }
    public bool? HasSecurity { get; set; }
    public bool? HasElevator { get; set; }
    public bool? HasBbqArea { get; set; }

    // Land/commercial characteristics — only meaningful when PropertyType is Land, Commercial,
    // ResidentialLand, CommercialLand, or IndustrialLand (see ListingFormComponent's
    // propertyType-gated section). All nullable: never populated for residential/other property
    // types, same treatment as LotSizeSqm/GardenSizeSqm above.

    // Zoning / tenure / buildability
    public string? LandUseZoning { get; set; }              // free-text, jurisdiction-specific zoning code (e.g. "H30-A"), not an enum
    // General land-use classification (Urbano, Urbanizable, No urbanizable, Industrial,
    // Residencial, Comercial, Agrícola) — a fixed catalog (LandUseCategory), distinct from the
    // free-text zoning code above. Only meaningful/settable when PropertyType is Land.
    public int? LandUseCategoryId { get; set; }
    public LandUseCategory? LandUseCategory { get; set; }
    public LandTenureType? LandTenure { get; set; }
    // Whether the seller actually holds the constancia ejidal (the agrarian-registry document
    // proving ejido land rights) — distinct from LandTenure's classification above: a lot can be
    // tenure type Ejidal without the seller having this specific certificate in hand yet.
    public bool? HasEjidalCertificate { get; set; }
    public decimal? CosCoefficient { get; set; }             // Coeficiente de Ocupacion del Suelo
    public decimal? CusCoefficient { get; set; }             // Coeficiente de Utilizacion del Suelo
    public decimal? MaxHeightMeters { get; set; }

    // Liens / debts
    public bool? IsFreeOfLiens { get; set; }
    public bool? HasPropertyTaxDebt { get; set; }            // predial
    public bool? HasWaterDebt { get; set; }

    // Financing the seller/agent is open to for this listing — only meaningful for
    // ListingType.Sale (frontend-gated: ListingFormComponent shows this section only when
    // form.value.type === 'sale'), mirrors the 3 real options already collected from the buyer's
    // side on Inquiry.FundingMethod (Cash/BankLoan/InfonavitFovissste — that enum's NotSure value
    // doesn't apply here, which is why this isn't just FundingMethod[] on the listing). All three
    // independent, not mutually exclusive — a seller can accept more than one.
    public bool? AcceptsCashPayment { get; set; }
    public bool? AcceptsBankFinancing { get; set; }
    public bool? AcceptsInfonavitFovissste { get; set; }

    // Dimensions
    public decimal? FrontageWidthMeters { get; set; }
    public decimal? FrontageDepthMeters { get; set; }

    // Only meaningful for PropertyType.ShoppingPlaza (frontend-gated, same convention as every
    // other optional field above) — how many independently rentable commercial units the
    // building has (e.g. "8 locales comerciales"), not a derived count of anything else on this
    // model.
    public int? CommercialUnitCount { get; set; }

    // Whether a shopping plaza also includes a residential unit (common in this market — see
    // CommercialUnitCount's reference listing) — when true, this listing's own Bedrooms/
    // Bathrooms describe that included apartment rather than being left at their usual
    // commercial-listing default of 0 (frontend-gated: ListingFormComponent reveals those two
    // inputs for ShoppingPlaza only when this is checked, instead of adding a separate set of
    // apartment-specific fields for what both patterns already represent).
    public bool? HasApartmentUnit { get; set; }

    // Utilities
    public bool? HasPotableWater { get; set; }
    public bool? HasDrainage { get; set; }
    public bool? HasElectricity { get; set; }
    public bool? HasThreePhaseElectricity { get; set; }      // three-phase/high-tension — essential for most commercial/industrial uses
    public bool? HasTelecomService { get; set; }

    // Access / lot geometry
    public bool? HasVehicleAccess { get; set; }
    public bool? HasPavedStreet { get; set; }
    // Null = not stated, so the viability analysis checks OpenStreetMap instead.
    public bool? IsDeadEndStreet { get; set; }
    // Optional, separate from Latitude/Longitude above: where the lot actually meets the street
    // (its vehicle entrance/cochera), not wherever the main pin happened to land when the listing
    // was created. Null falls back to Latitude/Longitude everywhere that needs an origin point —
    // see ViabilityAnalysisService's own comment on why this matters specifically for the Google
    // Routes connectivity check (a pin dropped mid-lot or on the building can measure a
    // meaningfully different, sometimes shorter/easier, route than the real street-facing exit).
    public double? AccessPointLatitude { get; set; }
    public double? AccessPointLongitude { get; set; }
    public bool? HasNearbyUTurn { get; set; }
    public bool? IsCornerLot { get; set; }
    public int? StreetFrontageCount { get; set; }
    public VialidadType? PrimaryVialidadType { get; set; }   // simplified single "main road type" classifier
    public LotShapeType? LotShape { get; set; }
    public TopographyType? Topography { get; set; }
    public bool? IsFloodRiskZone { get; set; }

    // Valuation
    public decimal? CadastralValue { get; set; }             // valor catastral

    // Set when this listing is a lot/house inside a published (or still-under-review)
    // Fraccionamiento — see Fraccionamiento.cs for why units aren't a separate entity.
    public Guid? FraccionamientoId { get; set; }
    public Fraccionamiento? Fraccionamiento { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<ListingImage> Images { get; set; } = new List<ListingImage>();
    public ICollection<Favorite> Favorites { get; set; } = new List<Favorite>();
    public ICollection<Inquiry> Inquiries { get; set; } = new List<Inquiry>();
    public ICollection<ListingPriceHistory> PriceHistory { get; set; } = new List<ListingPriceHistory>();
    public ICollection<ListingViabilityMatch> ViabilityMatches { get; set; } = new List<ListingViabilityMatch>();

    // Property types the "Reporte de Viabilidad Comercial" applies to — mirrors the frontend's
    // own isCommercialViabilityEligiblePropertyType (listing.model.ts) exactly, so eligibility
    // can't drift between the page deciding whether to show the section and the endpoint
    // deciding whether to serve it. House/Condo were added 2026-12-13 (explicit user request): a
    // house on a corner lot / busy avenue can have real commercial potential too, with no
    // characteristic gate — same as land, the analysis itself scores low when it doesn't. Public:
    // ListingsController.BackfillViabilityMatches also filters on this set directly inside an EF
    // query (translated to SQL), where it can't call an instance method.
    public static readonly HashSet<PropertyType> ViabilityEligiblePropertyTypes = new()
    {
        PropertyType.Land,
        PropertyType.Commercial,
        PropertyType.ResidentialLand,
        PropertyType.CommercialLand,
        PropertyType.IndustrialLand,
        PropertyType.Office,
        PropertyType.RetailSpace,
        PropertyType.Building,
        PropertyType.CommercialStorage,
        PropertyType.IndustrialStorage,
        PropertyType.IndustrialWarehouse,
        PropertyType.ShoppingPlaza,
        PropertyType.House,
        PropertyType.Condo
    };

    // Subset of ViabilityEligiblePropertyTypes the "mentions fraccionamiento" exclusion below
    // applies to — explicit user request, 2026-12-20: land keeps being eligible even when its own
    // listing says "fraccionamiento" (e.g. a lot sold out of one), this only narrows the
    // house/condo branch added 2026-12-13. Public for the same EF-query reason as
    // ViabilityEligiblePropertyTypes above.
    public static readonly HashSet<PropertyType> CommercialViabilityHousePropertyTypes = new()
    {
        PropertyType.House,
        PropertyType.Condo
    };

    // A house/condo on less land than this (or with none recorded) is too small to host a business
    // (explicit user request, 2026-12-23). Land and commercial types have no minimum.
    public const int MinHouseLotSizeSqm = 200;

    // Property types the "Reporte de Análisis Residencial" applies to — mirrors the frontend's
    // own HOUSE_OR_APARTMENT_PROPERTY_TYPES (listing.model.ts) exactly, same reasoning as
    // ViabilityEligiblePropertyTypes above.
    private static readonly HashSet<PropertyType> ResidentialEligiblePropertyTypes = new()
    {
        PropertyType.House,
        PropertyType.Apartment,
        PropertyType.Condo
    };

    // A house/condo whose own title or description says "fraccionamiento" sits inside a private
    // gated development, with none of the street-frontage commercial potential the corner-lot/
    // busy-avenue house case (2026-12-13) was meant for — the commercial-viability report must
    // never be computed or shown for it. Mirrors the frontend's own
    // isCommercialViabilityEligiblePropertyType (listing.model.ts) exactly — same reasoning as
    // ViabilityEligiblePropertyTypes above.
    public bool IsCommercialViabilityEligible()
    {
        if (!ViabilityEligiblePropertyTypes.Contains(PropertyType)) return false;
        if (!CommercialViabilityHousePropertyTypes.Contains(PropertyType)) return true;
        if (LotSizeSqm is not >= MinHouseLotSizeSqm) return false;
        return !MentionsFraccionamiento(Title) && !MentionsFraccionamiento(Description);
    }

    public bool IsResidentialAnalysisEligible() => ResidentialEligiblePropertyTypes.Contains(PropertyType);

    private static bool MentionsFraccionamiento(string text) =>
        !string.IsNullOrEmpty(text) && text.Contains("fraccionamiento", StringComparison.OrdinalIgnoreCase);
}
