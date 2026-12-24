namespace RealEstate.Api.Models.Entities;

// Site-selection criteria for one kind of business (gasolinera, farmacia, OXXO, ...), used by
// ViabilityAnalysisService to score how well a Land listing fits each business type and explain
// why. Seeded with an initial, defensible-but-provisional set of numbers (see
// AddBusinessTypeCriteriaCatalog migration) — unlike LandUseCategory this IS admin-editable at
// runtime (BusinessTypeCriteriaController PUT), since the user expects these thresholds to be
// tuned over time as real outcomes come in, not fixed at launch.
public class BusinessTypeCriteria
{
    public int Id { get; set; }

    // Stable slug used to match a DENUE/Places search term and as the API/frontend key —
    // "gas_station", "pharmacy", "convenience_store", etc. Never shown to a user directly.
    public string Key { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    // DENUE "Buscar" search term for this category (e.g. "gasolinera", "farmacia") — see
    // DenueService.CountNearbyAsync.
    public string DenueSearchTerm { get; set; } = string.Empty;

    // Google Places "type" fallback when DENUE is unavailable/fails — see the opportunity-circle
    // tool's existing Places fallback pattern in map-view.component.ts.
    public string? GooglePlacesType { get; set; }

    public double MinFrontageMeters { get; set; }
    public double MinLotSizeSqm { get; set; }

    // Above this, extra lot size stops being an asset and starts meaning most of the predio would
    // sit unused by this giro (a 2,578 m² lot is not a better fit for a Consultorio than a 150 m²
    // one — it's the same consultorio, just on land that doesn't help it). Null for a giro that
    // scales with its lot (Gasolinera, Bodega/nave industrial, Supermercado, Fraccionamiento
    // Residencial, Edificio de Departamentos — already governed by MinCusRatio, Escuela privada,
    // Casa Unifamiliar, Plaza Comercial) — bigger is never a downside for those. Unlike
    // MinLotSizeSqm/MinFrontageMeters, exceeding this is NOT a hard disqualifier (ScoreBusinessAsync
    // keeps it inside the normal "Superficie del terreno" check, so it lowers the ratio like any
    // other failed check) — too much land is inefficient, not infeasible.
    public double? MaxLotSizeSqm { get; set; }

    // null = no preference either way; true = prefers a corner lot; false = actively avoids one
    // (e.g. a school prefers a quieter, non-corner, non-primary-road frontage).
    public bool? PrefersCornerLot { get; set; }

    public bool PrefersPrimaryRoadAccess { get; set; }

    // true only for the handful of chains whose operating model genuinely can't function on an
    // unpaved street regardless of how dense the population is: OXXO/convenience, farmacia chains,
    // gasolinera — frequent heavy delivery trucks (CEDIS/cervecera/Bimbo) that need to actually
    // get in, turn around and not get stuck in mud, plus a business model built on vehicular
    // pass-by traffic rather than destination shopping. Distinct from PrefersPrimaryRoadAccess
    // (a preference that lowers the score some) — this is a hard operational blocker (2026-12-15,
    // user-specified after a real listing's río-adjacent terracería access case). See
    // ViabilityAnalysisService's SevereHardBlockerScoreCap for the score cap this triggers.
    public bool RequiresPavedStreetAccess { get; set; }

    // true for a giro that lives off people passing by (OXXO, farmacia, restaurante): a closed
    // street caps its score. See StreetAccess.
    public bool RequiresThroughTraffic { get; set; }

    // null = no stated preference (most of the catalog); true = benefits from a busy road
    // (more exposure/walk-in traffic, e.g. a gas station or convenience store); false = actively
    // wants a quiet road (e.g. a school or residential development, where heavy traffic is a
    // safety/noise problem, not an asset). Scored against the real-time congestion level Google
    // Routes API reports for the nearest major road — see ViabilityAnalysisService's traffic check.
    public bool? PrefersHighTraffic { get; set; }

    // Comma-separated LandUseCategory.Name values this business type can legally operate on
    // (e.g. "Urbano,Comercial") — checked against the listing's own LandUseCategory, not an
    // external lookup, so (unlike the DENUE/population checks) a missing value is never a
    // transient/external failure — it just means ScoreBusinessAsync reports this check as
    // unevaluated instead of skipping it silently (see its own "No se pudo evaluar" messages).
    public string AcceptableLandUseCategories { get; set; } = string.Empty;

    // Catchment used for the population-density check — null means this business type weighs
    // traffic/access over population (e.g. a convenience store or gas station).
    public double? PopulationRadiusKm { get; set; }
    public int? MinPopulationInRadius { get; set; }

    // How close an existing same-category competitor can be before it meaningfully hurts
    // viability — null means this business type isn't modeled as competitor-sensitive here.
    public int? CompetitorExclusionRadiusMeters { get; set; }

    // Minimum CUS (coeficiente de utilización de suelo) this business type needs to pencil out —
    // null means density isn't a factor for this type (most of the catalog: a single-story
    // storefront doesn't care how many floors zoning allows). Set for density-driven types like
    // "Edificio de Departamentos", where buildable area (LotSizeSqm × CUS) is the real constraint,
    // not just raw lot size.
    public double? MinCusRatio { get; set; }

    // True for a business type whose own customers are the people living nearby (retail, food,
    // personal-care, healthcare, education, banking) — a new housing development going up close
    // by is a leading signal of exactly the resident base this type depends on, so
    // ViabilityAnalysisService adds a bonus check when one's found nearby (see its own "Nuevo
    // desarrollo residencial cercano" check). False for a housing-supply type itself
    // (Fraccionamiento Residencial, Casa Unifamiliar, Casa de Interés Social, Edificio de
    // Departamentos — a nearby development is a competing supply, not a demand signal for
    // building another one) and for types this catalog already models as traffic/corridor-driven
    // rather than resident-driven (Gasolinera, Bodega/nave industrial, Oficina — see each row's
    // own Notes for why).
    public bool BenefitsFromNearbyResidentialGrowth { get; set; }

    // null = no minimum (most of the catalog — a single-story storefront doesn't care how tall
    // zoning allows building). Checked against the LOT's own MaxHeightMeters (the zoning-allowed
    // maximum for that land-use category), not an as-built structure height — there's no "current
    // building height" field anywhere in Listing, but whether the zoning permits building tall
    // enough is the real constraint for a giro like CEDIS Tiendas 3B (needs a 9 m clear height).
    public double? MinBuildingHeightMeters { get; set; }

    // null = no stated minimum. Checked against Listing.ParkingSpaces. Unlike MinLotSizeSqm/
    // MinFrontageMeters, a missing/too-low value here is an ordinary failed check, not a
    // disqualifier — a listing's parking count is rarely filled in yet for raw land, and most
    // commercial giros could still add parking during build-out.
    public int? MinParkingSpaces { get; set; }

    // null = no preference; true = needs a regular (rectangular/square) lot, same as
    // PrefersCornerLot's null/true/false shape. Checked against Listing.LotShape. No giro in this
    // catalog actively prefers an irregular lot, so false is never used here, but the type stays
    // a nullable bool (not a plain bool) for the same "not applicable vs. unevaluated" reasoning
    // as every other optional preference on this entity.
    public bool? RequiresRegularShape { get; set; }

    // Comma-separated PoiProximityService.Categorias keys (e.g. "mercado,escuela,iglesia") this
    // giro's own foot traffic depends on — null means this business type doesn't compete on nearby
    // walkable anchors (a gas station or warehouse cares about road access/zoning, not whether
    // there's a mercado next door). String, not List<string> — HasData + a collection-type column
    // triggers a persistent PendingModelChangesWarning (hit this exact bug with CadenaCriterio.
    // ValorTexto earlier this same session), so comma-separated text is the deliberate choice here.
    public string? AnchorCategoryKeys { get; set; }

    // Minimum combined DENUE-registered establishments across AnchorCategoryKeys within 500 m for
    // ScoreBusinessAsync's "Generadores de tráfico cercanos" check to pass — null falls back to
    // "any count above zero" when AnchorCategoryKeys is set. Only meaningful when
    // AnchorCategoryKeys is non-null. Provisional like every other numeric threshold in this
    // catalog (see this class's own doc comment) — tune via BusinessTypeCriteriaController's PUT
    // as real outcomes come in, not a number validated with any chain yet.
    public int? MinAnchorsNearby { get; set; }

    // Huff (1964) gravity-model distance decay exponent for THIS giro specifically — null means
    // "use OportunidadSettings.HuffDistanceDecayExponent" (the shared, giro-agnostic default).
    // Set via the standard retail-geography convenience/shopping/specialty classification (see the
    // AddHuffDistanceDecayExponentOverride migration for the full per-giro reasoning):
    //   - Convenience goods (farmacia, Oxxo, tiendas 3B/Neto/Bara, cafetería, pizzería...): frequent,
    //     low-effort purchase, people go to the nearest one — HIGH exponent (demand drops off fast).
    //   - Shopping goods (supermercado, restaurante, boutique, gasolinera...): people compare/tolerate
    //     a detour for price, selection or brand — MEDIUM-LOW exponent.
    //   - Specialty/destination (escuela privada, spa, consultorio, gimnasio, plaza comercial...):
    //     chosen for a specific reason, distance barely matters — LOW exponent.
    // Left null (global default) for every giro that either doesn't fit this consumer-choice-among-
    // competitors shape at all (bodega/nave industrial, fraccionamiento, edificio de departamentos,
    // oficina, vivienda, CEDIS — not retail demand-capture) or where the dominant driver is
    // something other than distance (sucursal bancaria: existing account relationship, per this
    // entity's own Notes; local_comercial: too generic a catch-all to classify). Provisional/
    // unmeasured like every other numeric threshold in this catalog — no local sales/footfall data
    // to calibrate against yet (see OportunidadSettings' own doc comment).
    public double? HuffDistanceDecayExponentOverride { get; set; }

    // Comma-separated DENUE/Places establishment-name fragments (matched case-insensitively,
    // substring — e.g. "OXXO" matches "OXXO GAS") that identify THIS giro's own chain among the
    // nearby competitors OportunidadSignalCalculator already fetches for Huff/OfertaVecindad — so
    // a new-site recommendation can flag "N of these are your own stores" (cannibalization) instead
    // of implying every nearby competitor is lost market share to someone else. Null means this
    // giro isn't tied to one specific chain (most of the catalog is a generic category — "farmacia"
    // covers Guadalajara/del Ahorro/Similares/San Pablo, "gasolinera" covers Pemex/Shell/BP/G500 —
    // there's no single brand to flag without guessing which client this analysis is for); only set
    // for the handful of giros that ARE already one specific chain by definition (Oxxo, Tiendas 3B,
    // Neto, Bara, Waldo's — see each row's own DisplayName). Doesn't feed Puntaje/Confianza/Huff —
    // informational only, same reasoning as OfertaEnPoligono.
    public string? OwnBrandNames { get; set; }

    public string Notes { get; set; } = string.Empty;

    // Whether this giro may call Google Places (billed) when DENUE (free) finds nothing.
    public bool UsesGooglePlaces { get; set; } = true;

    // /mapa's "Saturación de competencia" traffic light: at most Good is green, at most Moderate
    // is yellow, above it red. Null uses the map's own default.
    public int? SaturationGoodMax { get; set; }
    public int? SaturationModerateMax { get; set; }
}
