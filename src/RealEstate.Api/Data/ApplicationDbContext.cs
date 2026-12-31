using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using RealEstate.Api.Models.Entities;

namespace RealEstate.Api.Data;

public class ApplicationDbContext : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options) { }

    public DbSet<Listing> Listings => Set<Listing>();
    public DbSet<ListingAddress> ListingAddresses => Set<ListingAddress>();
    public DbSet<ListingImage> ListingImages => Set<ListingImage>();
    public DbSet<Favorite> Favorites => Set<Favorite>();
    public DbSet<Inquiry> Inquiries => Set<Inquiry>();
    public DbSet<ListingPriceHistory> ListingPriceHistories => Set<ListingPriceHistory>();
    public DbSet<ListingViabilityMatch> ListingViabilityMatches => Set<ListingViabilityMatch>();
    public DbSet<SavedSearch> SavedSearches => Set<SavedSearch>();
    public DbSet<PaidApiCall> PaidApiCalls => Set<PaidApiCall>();
    public DbSet<VerifiedStore> VerifiedStores => Set<VerifiedStore>();
    public DbSet<AgebPopulation> AgebPopulations => Set<AgebPopulation>();
    public DbSet<RoadNetworkSegment> RoadNetworkSegments => Set<RoadNetworkSegment>();
    public DbSet<WaterFeature> WaterFeatures => Set<WaterFeature>();
    public DbSet<WaterBody> WaterBodies => Set<WaterBody>();
    public DbSet<RailwaySegment> RailwaySegments => Set<RailwaySegment>();
    public DbSet<MunicipalBoundary> MunicipalBoundaries => Set<MunicipalBoundary>();
    public DbSet<MexicanState> MexicanStates => Set<MexicanState>();
    public DbSet<ErrorLog> ErrorLogs => Set<ErrorLog>();
    public DbSet<PageView> PageViews => Set<PageView>();
    public DbSet<Fraccionamiento> Fraccionamientos => Set<Fraccionamiento>();
    public DbSet<FraccionamientoSource> FraccionamientoSources => Set<FraccionamientoSource>();
    public DbSet<InfrastructureProject> InfrastructureProjects => Set<InfrastructureProject>();
    public DbSet<TrafficCountStation> TrafficCountStations => Set<TrafficCountStation>();
    public DbSet<LandUseCategory> LandUseCategories => Set<LandUseCategory>();
    public DbSet<BusinessTypeCriteria> BusinessTypeCriteria => Set<BusinessTypeCriteria>();
    public DbSet<BusinessSynergyRule> BusinessSynergyRules => Set<BusinessSynergyRule>();
    public DbSet<PipelineStage> PipelineStages => Set<PipelineStage>();
    public DbSet<PipelineStageDocumentTemplate> PipelineStageDocumentTemplates => Set<PipelineStageDocumentTemplate>();
    public DbSet<SaleProcess> SaleProcesses => Set<SaleProcess>();
    public DbSet<SaleProcessDocument> SaleProcessDocuments => Set<SaleProcessDocument>();
    public DbSet<SaleProcessTask> SaleProcessTasks => Set<SaleProcessTask>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Lead> Leads => Set<Lead>();
    public DbSet<Cadena> Cadenas => Set<Cadena>();
    public DbSet<CadenaPerfil> CadenaPerfiles => Set<CadenaPerfil>();
    public DbSet<CadenaCriterio> CadenaCriterios => Set<CadenaCriterio>();
    public DbSet<OportunidadScore> OportunidadScores => Set<OportunidadScore>();
    public DbSet<OportunidadRecomputeRun> OportunidadRecomputeRuns => Set<OportunidadRecomputeRun>();
    public DbSet<OportunidadSettings> OportunidadSettings => Set<OportunidadSettings>();
    public DbSet<ExternalApiCacheEntry> ExternalApiCacheEntries => Set<ExternalApiCacheEntry>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<Listing>(entity =>
        {
            entity.Property(l => l.Price).HasColumnType("numeric(14,2)");
            entity.Property(l => l.Currency).HasMaxLength(3).IsRequired().HasDefaultValue("MXN");
            entity.Property(l => l.Bathrooms).HasColumnType("numeric(4,1)");

            // Backs the public search/browse endpoint's actual filters (status, listing_type,
            // property_type) plus its default sort (created_at) — before this, none of those had
            // index support, so every search did a full table scan. Partial on status <> Removed
            // (3) since the search endpoint always excludes removed listings; indexing those rows
            // would only waste space. A plain (non-DESC) CreatedAt still backs ORDER BY ...
            // DESC — B-tree indexes scan efficiently in either direction.
            entity.HasIndex(l => new { l.Status, l.ListingType, l.PropertyType, l.CreatedAt })
                  .HasFilter("status <> 3");
            entity.HasIndex(l => l.Price);

            // GENERATED ALWAYS ... STORED from Latitude/Longitude, kept in sync by Postgres
            // itself — see Listing.Location's own comment for why this exists.
            entity.Property(l => l.Location)
                  .HasColumnType("geometry(Point,4326)")
                  .HasComputedColumnSql("ST_SetSRID(ST_MakePoint(longitude, latitude), 4326)", stored: true);
            entity.HasIndex(l => l.Location).HasMethod("GIST");

            entity.HasOne(l => l.Owner)
                  .WithMany(u => u.Listings)
                  .HasForeignKey(l => l.OwnerId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(l => l.Address)
                  .WithOne(a => a.Listing)
                  .HasForeignKey<ListingAddress>(a => a.ListingId)
                  .IsRequired()
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasMany(l => l.Images)
                  .WithOne(i => i.Listing)
                  .HasForeignKey(i => i.ListingId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasMany(l => l.PriceHistory)
                  .WithOne(h => h.Listing)
                  .HasForeignKey(h => h.ListingId)
                  .OnDelete(DeleteBehavior.Cascade);

            // SetNull, not Cascade: deleting (or un-publishing away) a Fraccionamiento record must
            // never take real, independently-owned listings down with it — the lot/house just
            // stops being associated with a development.
            entity.HasOne(l => l.Fraccionamiento)
                  .WithMany(f => f.Listings)
                  .HasForeignKey(l => l.FraccionamientoId)
                  .OnDelete(DeleteBehavior.SetNull);

            // SetNull, not Cascade/Restrict: the catalog is a fixed, admin-only lookup list, not
            // something a listing should be able to block from ever changing.
            entity.HasOne(l => l.LandUseCategory)
                  .WithMany()
                  .HasForeignKey(l => l.LandUseCategoryId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<LandUseCategory>(entity =>
        {
            entity.Property(c => c.Name).HasMaxLength(50).IsRequired();

            // Seeded once, in order, so the migration's inserted Ids are stable and match the
            // fixed set of options the "Uso de suelo" dropdown offers (see
            // AddLandUseCategoryCatalog migration) — never user-editable at runtime.
            entity.HasData(
                new LandUseCategory { Id = 1, Name = "Urbano" },
                new LandUseCategory { Id = 2, Name = "Urbanizable" },
                new LandUseCategory { Id = 3, Name = "No urbanizable" },
                new LandUseCategory { Id = 4, Name = "Industrial" },
                new LandUseCategory { Id = 5, Name = "Residencial" },
                new LandUseCategory { Id = 6, Name = "Comercial" },
                new LandUseCategory { Id = 7, Name = "Agrícola" }
            );
        });

        builder.Entity<BusinessTypeCriteria>(entity =>
        {
            entity.Property(c => c.Key).HasMaxLength(50).IsRequired();
            entity.HasIndex(c => c.Key).IsUnique();
            entity.Property(c => c.DisplayName).HasMaxLength(80).IsRequired();
            entity.Property(c => c.DenueSearchTerm).HasMaxLength(80).IsRequired();
            entity.Property(c => c.GooglePlacesType).HasMaxLength(50);
            entity.Property(c => c.Notes).HasMaxLength(500).IsRequired();
            entity.Property(c => c.AcceptableLandUseCategories).HasMaxLength(200).IsRequired();

            // Initial values — sourced where a real standard exists (gas stations: typical
            // Mexican municipal zoning ordinances), otherwise a defensible commercial-real-estate
            // estimate, noted per row. Unlike LandUseCategory, these ARE meant to be tuned later
            // via BusinessTypeCriteriaController's admin PUT — this seed only sets a starting
            // point, not a fixed catalog. AcceptableLandUseCategories values must match
            // LandUseCategory.Name exactly (seeded just above: Urbano/Urbanizable/No urbanizable/
            // Industrial/Residencial/Comercial/Agrícola).
            entity.HasData(
                new BusinessTypeCriteria { Id = 1, SaturationGoodMax = 1, SaturationModerateMax = 3, Key = "gas_station", DisplayName = "Gasolinera", DenueSearchTerm = "gasolinera", GooglePlacesType = "gas_station", MinFrontageMeters = 20, MinLotSizeSqm = 400, PrefersCornerLot = true, PrefersPrimaryRoadAccess = true, RequiresPavedStreetAccess = true, PrefersHighTraffic = true, CompetitorExclusionRadiusMeters = 1500, AcceptableLandUseCategories = "Urbano,Comercial", HuffDistanceDecayExponentOverride = 1.5, Notes = "Basado en reglamentación municipal típica en México (p.ej. Zapopan): 400 m²/20 m de frente en esquina, 800 m²/30 m fuera de esquina — aquí se usa el mínimo de esquina. Verificar siempre con el reglamento del municipio específico." },
                new BusinessTypeCriteria { Id = 2, SaturationGoodMax = 2, SaturationModerateMax = 5, Key = "pharmacy", BenefitsFromNearbyResidentialGrowth = true, DisplayName = "Farmacia", DenueSearchTerm = "farmacia", GooglePlacesType = "pharmacy", MinFrontageMeters = 10, MinLotSizeSqm = 250, MaxLotSizeSqm = 2000, PrefersCornerLot = true, PrefersPrimaryRoadAccess = true, RequiresPavedStreetAccess = true, PopulationRadiusKm = 1.5, MinPopulationInRadius = 8000, CompetitorExclusionRadiusMeters = 400, AcceptableLandUseCategories = "Urbano,Comercial", AnchorCategoryKeys = "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", HuffDistanceDecayExponentOverride = 2.3, Notes = "Estimación: sin cifra oficial pública de cadenas; 250 m² coincide con una nota de prensa sobre Farmacias Guadalajara, el resto es inferencia de bienes raíces comercial." },
                new BusinessTypeCriteria { Id = 3, SaturationGoodMax = 1, SaturationModerateMax = 3, Key = "convenience_store", BenefitsFromNearbyResidentialGrowth = true, DisplayName = "Tienda de conveniencia", DenueSearchTerm = "tienda de conveniencia", GooglePlacesType = "convenience_store", MinFrontageMeters = 8, MinLotSizeSqm = 180, MaxLotSizeSqm = 2000, PrefersCornerLot = true, PrefersPrimaryRoadAccess = true, RequiresPavedStreetAccess = true, PrefersHighTraffic = true, CompetitorExclusionRadiusMeters = 500, AcceptableLandUseCategories = "Urbano,Comercial", AnchorCategoryKeys = "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", HuffDistanceDecayExponentOverride = 2.5, OwnBrandNames = "OXXO", Notes = "Estimación. Prioriza tráfico vehicular/peatonal y visibilidad por encima de densidad poblacional. Radio de competencia (500 m, antes 300 m) indicado directamente por el usuario (2026-12-18)." },
                new BusinessTypeCriteria { Id = 4, SaturationGoodMax = 2, SaturationModerateMax = 4, UsesGooglePlaces = false, Key = "gym", BenefitsFromNearbyResidentialGrowth = true, DisplayName = "Gimnasio", DenueSearchTerm = "gimnasio", GooglePlacesType = "gym", MinFrontageMeters = 15, MinLotSizeSqm = 500, PrefersPrimaryRoadAccess = false, PopulationRadiusKm = 2, MinPopulationInRadius = 15000, CompetitorExclusionRadiusMeters = 800, AcceptableLandUseCategories = "Urbano,Comercial", AnchorCategoryKeys = "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", HuffDistanceDecayExponentOverride = 1.2, Notes = "Estimación." },
                new BusinessTypeCriteria { Id = 5, Key = "restaurant", BenefitsFromNearbyResidentialGrowth = true, DisplayName = "Restaurante", DenueSearchTerm = "restaurante", GooglePlacesType = "restaurant", MinFrontageMeters = 12, MinLotSizeSqm = 350, MaxLotSizeSqm = 2000, PrefersCornerLot = true, PrefersPrimaryRoadAccess = true, PopulationRadiusKm = 1.5, AcceptableLandUseCategories = "Urbano,Comercial", AnchorCategoryKeys = "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", HuffDistanceDecayExponentOverride = 1.6, Notes = "Estimación." },
                new BusinessTypeCriteria { Id = 6, Key = "supermarket", BenefitsFromNearbyResidentialGrowth = true, DisplayName = "Supermercado", DenueSearchTerm = "supermercado", GooglePlacesType = "supermarket", MinFrontageMeters = 40, MinLotSizeSqm = 3000, PrefersPrimaryRoadAccess = true, PopulationRadiusKm = 3, MinPopulationInRadius = 25000, CompetitorExclusionRadiusMeters = 1500, AcceptableLandUseCategories = "Urbano,Comercial", HuffDistanceDecayExponentOverride = 1.3, Notes = "Estimación." },
                new BusinessTypeCriteria { Id = 7, Key = "bank_branch", BenefitsFromNearbyResidentialGrowth = true, DisplayName = "Sucursal bancaria", DenueSearchTerm = "banco", GooglePlacesType = "bank", MinFrontageMeters = 10, MinLotSizeSqm = 250, MaxLotSizeSqm = 1000, PrefersCornerLot = true, PrefersPrimaryRoadAccess = false, RequiresPavedStreetAccess = true, PopulationRadiusKm = 1.5, CompetitorExclusionRadiusMeters = 2500, AcceptableLandUseCategories = "Urbano,Comercial", AnchorCategoryKeys = "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", Notes = "Estimación; en la práctica prioriza nivel socioeconómico medio-alto más que población total (nivel socioeconómico aún no se pondera en el score). Radio de competencia (2.5 km) indicado directamente por el usuario (2026-12-18)." },
                new BusinessTypeCriteria { Id = 8, Key = "private_school", BenefitsFromNearbyResidentialGrowth = true, DisplayName = "Escuela privada", DenueSearchTerm = "colegio", GooglePlacesType = "school", MinFrontageMeters = 20, MinLotSizeSqm = 1000, PrefersCornerLot = false, PrefersPrimaryRoadAccess = false, PrefersHighTraffic = false, PopulationRadiusKm = 2, AcceptableLandUseCategories = "Urbano,Comercial,Residencial", HuffDistanceDecayExponentOverride = 0.9, Notes = "Estimación; a diferencia de los demás tipos, evita vialidades primarias de alto tráfico por seguridad y ruido." },
                new BusinessTypeCriteria { Id = 9, Key = "warehouse", DisplayName = "Bodega / nave industrial", DenueSearchTerm = "bodega", GooglePlacesType = null, MinFrontageMeters = 30, MinLotSizeSqm = 3000, PrefersPrimaryRoadAccess = true, AcceptableLandUseCategories = "Industrial,Urbano", Notes = "Estimación; prioriza acceso a vialidad primaria/carretera y uso de suelo industrial, no densidad poblacional." },
                // Unlike the rows above (one storefront/branch), these two evaluate the land for a
                // whole development — no CompetitorExclusionRadiusMeters for the residential one
                // (a subdivision isn't "crowded out" by a nearby one the way a single pharmacy is
                // by another pharmacy), and no PopulationRadiusKm for either (both CREATE the
                // population/demand they'd serve, rather than depending on population already
                // there).
                // DisplayName renamed from the original "Desarrollo Inmobiliario Residencial" (see
                // RenameResidentialDevelopmentToFraccionamiento migration) once "Edificio de
                // Departamentos" below existed too — both are "residential development" in the
                // abstract, but one is horizontal (many individual house lots) and the other
                // vertical (density-driven, see MinCusRatio), so the generic name stopped being
                // specific enough to tell them apart at a glance.
                new BusinessTypeCriteria { Id = 10, Key = "residential_development", DisplayName = "Fraccionamiento Residencial", DenueSearchTerm = "fraccionadora", GooglePlacesType = null, MinFrontageMeters = 30, MinLotSizeSqm = 5000, PrefersPrimaryRoadAccess = true, PrefersHighTraffic = false, AcceptableLandUseCategories = "Residencial,Urbano,Urbanizable", Notes = "Estimación; sin cifra oficial por municipio — superficie/frente mínimos típicos para un fraccionamiento residencial de escala pequeña (lotificación horizontal, no un edificio). No evalúa densidad poblacional ni competencia directa, ya que un desarrollo genera su propia demanda en vez de depender de la existente." },
                new BusinessTypeCriteria { Id = 11, Key = "shopping_plaza", BenefitsFromNearbyResidentialGrowth = true, DisplayName = "Plaza Comercial", DenueSearchTerm = "centro comercial", GooglePlacesType = "shopping_mall", MinFrontageMeters = 40, MinLotSizeSqm = 5000, PrefersCornerLot = true, PrefersPrimaryRoadAccess = true, PrefersHighTraffic = true, PopulationRadiusKm = 3, MinPopulationInRadius = 20000, CompetitorExclusionRadiusMeters = 2000, AcceptableLandUseCategories = "Urbano,Comercial", HuffDistanceDecayExponentOverride = 1.0, Notes = "Estimación; prioriza alta visibilidad/acceso vehicular y evita otra plaza o centro comercial cercano que compita por el mismo catchment." },
                // Vertical counterpart to "Fraccionamiento Residencial" above — buildable area
                // (LotSizeSqm × CUS) is the real constraint for a multi-story building, not just
                // raw lot size, so this is the one criterion in the catalog with MinCusRatio set.
                // No population/competitor checks, same reasoning as the other two development
                // types: it creates its own resident base rather than depending on who's already
                // nearby.
                new BusinessTypeCriteria { Id = 12, Key = "apartment_building", DisplayName = "Edificio de Departamentos", DenueSearchTerm = "edificio de departamentos", GooglePlacesType = null, MinFrontageMeters = 15, MinLotSizeSqm = 500, PrefersPrimaryRoadAccess = true, PrefersHighTraffic = false, MinCusRatio = 2.0, AcceptableLandUseCategories = "Urbano,Comercial,Residencial", Notes = "Estimación; depende fuertemente del CUS (coeficiente de utilización de suelo) registrado para el predio — sin ese dato no se puede estimar cuántos m² de construcción (y por tanto cuántas unidades) permite el terreno." },
                // No CompetitorExclusionRadiusMeters, unlike the single-storefront retail rows
                // above — unlike a pharmacy or gas station, a nearby office doesn't crowd out this
                // one's catchment (office tenants don't pick a building because the next block has
                // no other offices). MinPopulationInRadius is likewise omitted: demand comes from
                // the regional business/professional market, not from residents living nearby.
                new BusinessTypeCriteria { Id = 13, Key = "office", DisplayName = "Oficina", DenueSearchTerm = "oficina", GooglePlacesType = null, MinFrontageMeters = 12, MinLotSizeSqm = 300, MaxLotSizeSqm = 3000, PrefersCornerLot = false, PrefersPrimaryRoadAccess = true, PopulationRadiusKm = 2, AcceptableLandUseCategories = "Urbano,Comercial", Notes = "Estimación; prioriza accesibilidad vehicular y visibilidad desde vialidad primaria (clientes y empleados) por encima de densidad poblacional residencial cercana." },
                // A single small lot for ONE house, unlike "Fraccionamiento Residencial" above
                // (a much larger parcel meant to be subdivided into many lots) — this evaluates
                // whether the listed lot itself is viable to build one vivienda de interés social
                // on, the way an individual buyer or small developer would ask. No official
                // federal CONAVI minimum lot size/frontage exists (confirmed via research,
                // 2026-10-26) — Mexico's Código de Edificación de Vivienda and INFONAVIT/CONAVI
                // classify "interés social" by price/income thresholds, not lot dimensions, and
                // actual lot sizes vary by municipality/developer (commonly cited range ~67-120
                // m², frontage ~5-7 m for real existing developments) — 50 m²/6 m here (set per
                // explicit user direction) sit at the compact end of that range, not an official
                // figure — verify against the specific municipality's reglamento de construcción.
                // PopulationRadiusKm/MinPopulationInRadius approximate CONAVI's "Perímetros de
                // Contención Urbana" policy (since ~2013, subsidized interés social housing is
                // restricted to lots within/near the existing urban footprint — close to
                // jobs/schools/transit — specifically to avoid repeating the 2000s pattern of
                // housing built far from everything) — a loose proxy, not the real PCU boundary
                // data, which this app doesn't have.
                new BusinessTypeCriteria { Id = 14, Key = "social_interest_house", DisplayName = "Casa de Interés Social", DenueSearchTerm = "fraccionadora", GooglePlacesType = null, MinFrontageMeters = 6, MinLotSizeSqm = 50, MaxLotSizeSqm = 180, PrefersPrimaryRoadAccess = true, PrefersHighTraffic = false, PopulationRadiusKm = 1.5, MinPopulationInRadius = 5000, AcceptableLandUseCategories = "Residencial,Urbano,Urbanizable", Notes = "Estimación; no hay mínimo federal oficial de m² de terreno/frente (CONAVI clasifica \"interés social\" por precio/ingreso, no por dimensiones) — 50 m²/6 m de frente, ajustado por el usuario hacia el extremo compacto del rango observado (~67-120 m² es lo típico). Verificar contra el reglamento municipal. El radio de población aproxima la política de Perímetros de Contención Urbana (vivienda cerca de empleo/transporte), no es el polígono oficial." },
                // Regular single-family house (not income/price-restricted like the row above) —
                // same "one lot, one house" evaluation, just with typical market-rate dimensions
                // instead of the compact interés social range.
                new BusinessTypeCriteria { Id = 15, Key = "single_family_house", DisplayName = "Casa Unifamiliar", DenueSearchTerm = "fraccionadora", GooglePlacesType = null, MinFrontageMeters = 7, MinLotSizeSqm = 40, PrefersPrimaryRoadAccess = true, PrefersHighTraffic = false, AcceptableLandUseCategories = "Residencial,Urbano,Urbanizable", Notes = "40 m² por indicación directa del usuario (2026-12-01), reemplazando la estimación anterior de 120 m²." },
                // Deliberately generic — unlike the specialized retail rows elsewhere in this
                // catalog (pharmacy, gas station, etc.), this is "any small commercial storefront"
                // with no assumed giro, so no DENUE competitor check (there's no single search
                // term that would mean anything) or population catchment.
                new BusinessTypeCriteria { Id = 16, Key = "local_comercial", BenefitsFromNearbyResidentialGrowth = true, DisplayName = "Local Comercial", DenueSearchTerm = "local comercial", GooglePlacesType = "store", MinFrontageMeters = 5, MinLotSizeSqm = 60, MaxLotSizeSqm = 500, PrefersPrimaryRoadAccess = true, PrefersHighTraffic = true, AcceptableLandUseCategories = "Urbano,Comercial", AnchorCategoryKeys = "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", Notes = "Estimación; categoría genérica para un local comercial pequeño sin giro específico (60 m²/5 m de frente, por indicación directa del usuario) — para un giro particular, usa la fila específica del catálogo (farmacia, cafetería, etc.) si existe." },
                new BusinessTypeCriteria { Id = 17, Key = "cafeteria", BenefitsFromNearbyResidentialGrowth = true, DisplayName = "Cafetería", DenueSearchTerm = "cafetería", GooglePlacesType = "cafe", MinFrontageMeters = 6, MinLotSizeSqm = 80, MaxLotSizeSqm = 400, PrefersPrimaryRoadAccess = true, PrefersHighTraffic = true, PopulationRadiusKm = 1, MinPopulationInRadius = 5000, CompetitorExclusionRadiusMeters = 250, AcceptableLandUseCategories = "Urbano,Comercial", AnchorCategoryKeys = "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", HuffDistanceDecayExponentOverride = 2.2, Notes = "Estimación; depende de tráfico peatonal/vehicular y visibilidad, similar a una tienda de conveniencia." },
                // Prioriza accesibilidad y discreción sobre tráfico peatonal — los pacientes llegan
                // por cita, no por visibilidad de escaparate (a diferencia de cafetería/estética).
                new BusinessTypeCriteria { Id = 18, Key = "consultorio", BenefitsFromNearbyResidentialGrowth = true, DisplayName = "Consultorio", DenueSearchTerm = "consultorio médico", GooglePlacesType = "doctor", MinFrontageMeters = 5, MinLotSizeSqm = 70, MaxLotSizeSqm = 400, PrefersPrimaryRoadAccess = true, PrefersHighTraffic = false, PopulationRadiusKm = 1.5, MinPopulationInRadius = 6000, AcceptableLandUseCategories = "Urbano,Comercial", HuffDistanceDecayExponentOverride = 0.9, Notes = "Estimación; sin radio de exclusión de competencia — la especialidad médica varía demasiado para que un conteo genérico de \"consultorios\" cercanos sea significativo." },
                new BusinessTypeCriteria { Id = 19, Key = "estetica", BenefitsFromNearbyResidentialGrowth = true, DisplayName = "Estética", DenueSearchTerm = "salón de belleza", GooglePlacesType = "beauty_salon", MinFrontageMeters = 6, MinLotSizeSqm = 70, MaxLotSizeSqm = 350, PrefersPrimaryRoadAccess = true, PrefersHighTraffic = true, PopulationRadiusKm = 1, MinPopulationInRadius = 4000, CompetitorExclusionRadiusMeters = 250, AcceptableLandUseCategories = "Urbano,Comercial", AnchorCategoryKeys = "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", HuffDistanceDecayExponentOverride = 1.4, Notes = "Estimación; depende de clientela de paso/visibilidad, similar a una boutique." },
                // A diferencia de estética (visibilidad/tráfico peatonal), un spa prioriza
                // ambiente tranquilo — clientela por cita, no por escaparate.
                new BusinessTypeCriteria { Id = 20, Key = "spa", BenefitsFromNearbyResidentialGrowth = true, DisplayName = "Spa", DenueSearchTerm = "spa", GooglePlacesType = "spa", MinFrontageMeters = 7, MinLotSizeSqm = 100, MaxLotSizeSqm = 1000, PrefersPrimaryRoadAccess = true, PrefersHighTraffic = false, PopulationRadiusKm = 2, MinPopulationInRadius = 8000, CompetitorExclusionRadiusMeters = 500, AcceptableLandUseCategories = "Urbano,Comercial", HuffDistanceDecayExponentOverride = 1.0, Notes = "Estimación; cliente llega por cita, prioriza ambiente tranquilo sobre tráfico/visibilidad de escaparate." },
                // Formato más compacto que "Tienda de conveniencia" (Id 3, 180 m²/8 m) — un
                // mini-OXXO/mini-super de esquina, no el formato de tienda más grande.
                new BusinessTypeCriteria { Id = 21, Key = "small_convenience_store", BenefitsFromNearbyResidentialGrowth = true, DisplayName = "Tienda de Conveniencia Pequeña", DenueSearchTerm = "tienda de conveniencia", GooglePlacesType = "convenience_store", MinFrontageMeters = 5, MinLotSizeSqm = 60, MaxLotSizeSqm = 300, PrefersCornerLot = true, PrefersPrimaryRoadAccess = true, RequiresPavedStreetAccess = true, PrefersHighTraffic = true, CompetitorExclusionRadiusMeters = 200, AcceptableLandUseCategories = "Urbano,Comercial", AnchorCategoryKeys = "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", HuffDistanceDecayExponentOverride = 2.5, Notes = "Estimación; formato compacto distinto de \"Tienda de conveniencia\" (más grande) ya en el catálogo — radio de exclusión más chico porque este formato tolera mayor densidad." },
                new BusinessTypeCriteria { Id = 22, Key = "boutique", BenefitsFromNearbyResidentialGrowth = true, DisplayName = "Boutique", DenueSearchTerm = "boutique", GooglePlacesType = "clothing_store", MinFrontageMeters = 5, MinLotSizeSqm = 60, MaxLotSizeSqm = 400, PrefersPrimaryRoadAccess = true, PrefersHighTraffic = true, CompetitorExclusionRadiusMeters = 200, AcceptableLandUseCategories = "Urbano,Comercial", AnchorCategoryKeys = "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", HuffDistanceDecayExponentOverride = 1.4, Notes = "Estimación; depende de tráfico peatonal/visibilidad, típicamente en plaza comercial o corredor comercial." },
                // Split out of the generic "Farmacia" (id 2) giro, 2026-12-08, explicitly to make
                // cannibalization (OwnBrandNames) meaningful: "farmacia" alone covers 4+ competing
                // chains, so a single OwnBrandNames value on that generic row couldn't say which
                // chain's own stores vs. real competition. Each row here instead searches DENUE/Places
                // for that specific chain's own name, not the generic "farmacia" category — same site
                // criteria as id 2 (copied as-is: this is about which CHAIN, not a different kind of
                // site), different DenueSearchTerm/OwnBrandNames per chain.
                new BusinessTypeCriteria { Id = 29, Key = "pharmacy_guadalajara", BenefitsFromNearbyResidentialGrowth = true, DisplayName = "Farmacias Guadalajara", DenueSearchTerm = "farmacias guadalajara", GooglePlacesType = "pharmacy", MinFrontageMeters = 10, MinLotSizeSqm = 250, MaxLotSizeSqm = 2000, PrefersCornerLot = true, PrefersPrimaryRoadAccess = true, RequiresPavedStreetAccess = true, PopulationRadiusKm = 1.5, MinPopulationInRadius = 8000, CompetitorExclusionRadiusMeters = 400, AcceptableLandUseCategories = "Urbano,Comercial", AnchorCategoryKeys = "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", HuffDistanceDecayExponentOverride = 2.3, OwnBrandNames = "FARMACIAS GUADALAJARA", Notes = "Mismos criterios de sitio que 'Farmacia' genérica (id 2) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places." },
                new BusinessTypeCriteria { Id = 30, Key = "pharmacy_ahorro", BenefitsFromNearbyResidentialGrowth = true, DisplayName = "Farmacias del Ahorro", DenueSearchTerm = "farmacias del ahorro", GooglePlacesType = "pharmacy", MinFrontageMeters = 10, MinLotSizeSqm = 250, MaxLotSizeSqm = 2000, PrefersCornerLot = true, PrefersPrimaryRoadAccess = true, RequiresPavedStreetAccess = true, PopulationRadiusKm = 1.5, MinPopulationInRadius = 8000, CompetitorExclusionRadiusMeters = 400, AcceptableLandUseCategories = "Urbano,Comercial", AnchorCategoryKeys = "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", HuffDistanceDecayExponentOverride = 2.3, OwnBrandNames = "FARMACIAS DEL AHORRO", Notes = "Mismos criterios de sitio que 'Farmacia' genérica (id 2) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places." },
                new BusinessTypeCriteria { Id = 31, Key = "pharmacy_similares", BenefitsFromNearbyResidentialGrowth = true, DisplayName = "Farmacias Similares", DenueSearchTerm = "farmacias similares", GooglePlacesType = "pharmacy", MinFrontageMeters = 10, MinLotSizeSqm = 250, MaxLotSizeSqm = 2000, PrefersCornerLot = true, PrefersPrimaryRoadAccess = true, RequiresPavedStreetAccess = true, PopulationRadiusKm = 1.5, MinPopulationInRadius = 8000, CompetitorExclusionRadiusMeters = 400, AcceptableLandUseCategories = "Urbano,Comercial", AnchorCategoryKeys = "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", HuffDistanceDecayExponentOverride = 2.3, OwnBrandNames = "FARMACIAS SIMILARES", Notes = "Mismos criterios de sitio que 'Farmacia' genérica (id 2) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places." },
                new BusinessTypeCriteria { Id = 32, Key = "pharmacy_sanpablo", BenefitsFromNearbyResidentialGrowth = true, DisplayName = "Farmacia San Pablo", DenueSearchTerm = "farmacia san pablo", GooglePlacesType = "pharmacy", MinFrontageMeters = 10, MinLotSizeSqm = 250, MaxLotSizeSqm = 2000, PrefersCornerLot = true, PrefersPrimaryRoadAccess = true, RequiresPavedStreetAccess = true, PopulationRadiusKm = 1.5, MinPopulationInRadius = 8000, CompetitorExclusionRadiusMeters = 400, AcceptableLandUseCategories = "Urbano,Comercial", AnchorCategoryKeys = "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", HuffDistanceDecayExponentOverride = 2.3, OwnBrandNames = "FARMACIA SAN PABLO", Notes = "Mismos criterios que 'Farmacia' (id 2) — fila separada para canibalización por cadena. Verificar con el primer recompute. Riesgo: \"San Pablo\" es también colonia real en Puebla — una farmacia independiente nombrada así se contaría como canibalización por error." },
                // Same split as the Farmacia chains above (2026-12-08), same reason — "pizzeria"
                // (id 23) deliberately covers Little Caesars/Domino's/Pizza Hut/independents alike
                // (see its own Notes), so a single OwnBrandNames there couldn't say which chain.
                // Site criteria copied verbatim from id 23; only DenueSearchTerm/OwnBrandNames/Key/
                // DisplayName differ per chain. Pizza Hut and independents still only exist under
                // the generic "pizzeria" row — add a third chain row the same way if that's ever
                // needed too.
                new BusinessTypeCriteria { Id = 33, Key = "pizzeria_littlecaesars", BenefitsFromNearbyResidentialGrowth = true, DisplayName = "Little Caesars", DenueSearchTerm = "little caesars", GooglePlacesType = "meal_takeaway", MinFrontageMeters = 6, MinLotSizeSqm = 80, MaxLotSizeSqm = 600, PrefersPrimaryRoadAccess = true, PrefersHighTraffic = true, PopulationRadiusKm = 1.5, MinPopulationInRadius = 6000, CompetitorExclusionRadiusMeters = 800, AcceptableLandUseCategories = "Urbano,Comercial", AnchorCategoryKeys = "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", HuffDistanceDecayExponentOverride = 2.1, OwnBrandNames = "LITTLE CAESARS", Notes = "Mismos criterios de sitio que 'Pizzería' genérica (id 23) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places." },
                new BusinessTypeCriteria { Id = 34, Key = "pizzeria_dominos", BenefitsFromNearbyResidentialGrowth = true, DisplayName = "Domino's Pizza", DenueSearchTerm = "domino's pizza", GooglePlacesType = "meal_takeaway", MinFrontageMeters = 6, MinLotSizeSqm = 80, MaxLotSizeSqm = 600, PrefersPrimaryRoadAccess = true, PrefersHighTraffic = true, PopulationRadiusKm = 1.5, MinPopulationInRadius = 6000, CompetitorExclusionRadiusMeters = 800, AcceptableLandUseCategories = "Urbano,Comercial", AnchorCategoryKeys = "mercado,escuela,iglesia,centroComercial,panaderia,carniceria,verduleria,tortilleria,estetica", HuffDistanceDecayExponentOverride = 2.1, OwnBrandNames = "DOMINO'S PIZZA", Notes = "Mismos criterios de sitio que 'Pizzería' genérica (id 23) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places." },
                // Same split again (2026-12-08), same reason — "supermarket" (id 6) covers every
                // chain generically. Walmart and Bodega Aurrera get separate rows despite sharing a
                // parent company (Walmart de México y Centroamérica): cannibalization is about the
                // storefront brand a shopper actually recognizes, not the corporate owner, and
                // they're genuinely different formats/target segments. Same reasoning splits La
                // Comer's own three banners (La Comer, Fresko, City Market) instead of one combined
                // row. Site criteria copied verbatim from id 6.
                new BusinessTypeCriteria { Id = 35, Key = "supermarket_walmart", BenefitsFromNearbyResidentialGrowth = true, DisplayName = "Walmart", DenueSearchTerm = "walmart", GooglePlacesType = "supermarket", MinFrontageMeters = 40, MinLotSizeSqm = 3000, PrefersPrimaryRoadAccess = true, PopulationRadiusKm = 3, MinPopulationInRadius = 25000, CompetitorExclusionRadiusMeters = 1000, AcceptableLandUseCategories = "Urbano,Comercial", HuffDistanceDecayExponentOverride = 1.3, OwnBrandNames = "WALMART", Notes = "Mismos criterios de sitio que 'Supermercado' genérica (id 6) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places. Radio de competencia (1 km, antes 1.5 km) indicado directamente por el usuario (2026-12-18)." },
                new BusinessTypeCriteria { Id = 36, Key = "supermarket_bodega_aurrera", BenefitsFromNearbyResidentialGrowth = true, DisplayName = "Bodega Aurrera", DenueSearchTerm = "bodega aurrera", GooglePlacesType = "supermarket", MinFrontageMeters = 40, MinLotSizeSqm = 3000, PrefersPrimaryRoadAccess = true, PopulationRadiusKm = 3, MinPopulationInRadius = 25000, CompetitorExclusionRadiusMeters = 1000, AcceptableLandUseCategories = "Urbano,Comercial", HuffDistanceDecayExponentOverride = 1.3, OwnBrandNames = "BODEGA AURRERA", Notes = "Mismos criterios de sitio que 'Supermercado' genérica (id 6) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places. Radio de competencia (1 km, antes 1.5 km) indicado directamente por el usuario (2026-12-18)." },
                new BusinessTypeCriteria { Id = 37, Key = "supermarket_soriana", BenefitsFromNearbyResidentialGrowth = true, DisplayName = "Soriana", DenueSearchTerm = "soriana", GooglePlacesType = "supermarket", MinFrontageMeters = 40, MinLotSizeSqm = 3000, PrefersPrimaryRoadAccess = true, PopulationRadiusKm = 3, MinPopulationInRadius = 25000, CompetitorExclusionRadiusMeters = 1000, AcceptableLandUseCategories = "Urbano,Comercial", HuffDistanceDecayExponentOverride = 1.3, OwnBrandNames = "SORIANA", Notes = "Mismos criterios de sitio que 'Supermercado' genérica (id 6) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places. Radio de competencia (1 km, antes 1.5 km) indicado directamente por el usuario (2026-12-18)." },
                new BusinessTypeCriteria { Id = 38, Key = "supermarket_chedraui", BenefitsFromNearbyResidentialGrowth = true, DisplayName = "Chedraui", DenueSearchTerm = "chedraui", GooglePlacesType = "supermarket", MinFrontageMeters = 40, MinLotSizeSqm = 3000, PrefersPrimaryRoadAccess = true, PopulationRadiusKm = 3, MinPopulationInRadius = 25000, CompetitorExclusionRadiusMeters = 1000, AcceptableLandUseCategories = "Urbano,Comercial", HuffDistanceDecayExponentOverride = 1.3, OwnBrandNames = "CHEDRAUI", Notes = "Mismos criterios de sitio que 'Supermercado' genérica (id 6) — fila separada solo para que la canibalización se calcule contra esta cadena específica. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places. Radio de competencia (1 km, antes 1.5 km) indicado directamente por el usuario (2026-12-18)." },
                new BusinessTypeCriteria { Id = 39, Key = "supermarket_lacomer", BenefitsFromNearbyResidentialGrowth = true, DisplayName = "La Comer", DenueSearchTerm = "la comer", GooglePlacesType = "supermarket", MinFrontageMeters = 40, MinLotSizeSqm = 3000, PrefersPrimaryRoadAccess = true, PopulationRadiusKm = 3, MinPopulationInRadius = 25000, CompetitorExclusionRadiusMeters = 1500, AcceptableLandUseCategories = "Urbano,Comercial", HuffDistanceDecayExponentOverride = 1.3, OwnBrandNames = "LA COMER", Notes = "Mismos criterios que 'Supermercado' (id 6) — fila separada para canibalización por cadena. Riesgo: el término de búsqueda \"la comer\" podría traer oferta no relacionada cuyo nombre solo contenga \"comer\" (ej. una lonchería), si DENUE/Places no buscan frase exacta. Verificar con el primer recompute." },
                new BusinessTypeCriteria { Id = 40, Key = "supermarket_fresko", BenefitsFromNearbyResidentialGrowth = true, DisplayName = "Fresko", DenueSearchTerm = "fresko", GooglePlacesType = "supermarket", MinFrontageMeters = 40, MinLotSizeSqm = 3000, PrefersPrimaryRoadAccess = true, PopulationRadiusKm = 3, MinPopulationInRadius = 25000, CompetitorExclusionRadiusMeters = 1500, AcceptableLandUseCategories = "Urbano,Comercial", HuffDistanceDecayExponentOverride = 1.3, OwnBrandNames = "FRESKO", Notes = "Mismos criterios de sitio que 'Supermercado' genérica (id 6) — fila separada solo para que la canibalización se calcule contra esta cadena específica (banner de La Comer). Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places." },
                new BusinessTypeCriteria { Id = 41, Key = "supermarket_citymarket", BenefitsFromNearbyResidentialGrowth = true, DisplayName = "City Market", DenueSearchTerm = "city market", GooglePlacesType = "supermarket", MinFrontageMeters = 40, MinLotSizeSqm = 3000, PrefersPrimaryRoadAccess = true, PopulationRadiusKm = 3, MinPopulationInRadius = 25000, CompetitorExclusionRadiusMeters = 1500, AcceptableLandUseCategories = "Urbano,Comercial", HuffDistanceDecayExponentOverride = 1.3, OwnBrandNames = "CITY MARKET", Notes = "Mismos criterios de sitio que 'Supermercado' genérica (id 6) — fila separada solo para que la canibalización se calcule contra esta cadena específica (banner de La Comer). Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de esta cadena en DENUE/Google Places." },
                // Formato "Express" de Femsa/Walmart: tienda de proximidad, no el hipermercado de
                // id 36 — dimensiones propias (más chicas) en vez de copiar las de "Supermercado"
                // genérica. Fila separada para que la canibalización de marca (OwnBrandNames) se
                // calcule contra este formato específico, no contra la Bodega Aurrera grande.
                new BusinessTypeCriteria { Id = 42, Key = "aurrera_express", BenefitsFromNearbyResidentialGrowth = true, DisplayName = "Bodega Aurrera Express", DenueSearchTerm = "bodega aurrera express", GooglePlacesType = "supermarket", MinFrontageMeters = 20, MinLotSizeSqm = 800, MaxLotSizeSqm = 1500, PrefersCornerLot = true, PrefersPrimaryRoadAccess = true, PrefersHighTraffic = true, PopulationRadiusKm = 1.5, MinPopulationInRadius = 12000, CompetitorExclusionRadiusMeters = 1000, AcceptableLandUseCategories = "Urbano,Comercial", HuffDistanceDecayExponentOverride = 2.0, OwnBrandNames = "BODEGA AURRERA EXPRESS", Notes = "Estimación propia (formato de proximidad, no el hipermercado de 'Bodega Aurrera' id 36) — no validada con la cadena. Verificar con el primer recompute que el término de búsqueda realmente devuelva resultados de este formato (y no de la Bodega Aurrera grande) en DENUE/Google Places. Radio de competencia (1 km, antes 700 m) indicado directamente por el usuario (2026-12-18)." }
            );
        });

        builder.Entity<BusinessSynergyRule>(entity =>
        {
            entity.Property(r => r.EvaluatedGiroKey).HasMaxLength(50).IsRequired();
            entity.HasIndex(r => r.EvaluatedGiroKey);
            entity.Property(r => r.NearbyGiroLabel).HasMaxLength(80).IsRequired();
            entity.Property(r => r.NearbyGiroKeywords).HasMaxLength(200).IsRequired();
            entity.Property(r => r.Notes).HasMaxLength(500).IsRequired();

            // Sembrado solo con los pares ancla+satélite que la Fase 0 (ver
            // database/data-imports/cotenancy-coverage-check/) confirmó con cobertura real de
            // DENUE/Places detectable en Puebla/Tlaxcala/Querétaro (2026-12-17: 66.3% de 918
            // combinaciones evaluadas). "Lavandería" se dejó fuera a propósito — fue el peor
            // cubierto (44.7%), probablemente porque DENUE/Places lo catalogan distinto (ver si
            // "tintoreria" mejora el match antes de sembrarlo). ScoreDelta es un punto de partida
            // razonado (mismo patrón "provisional, no calibrado" que BusinessTypeCriteria), no un
            // número medido contra resultados reales — ajustar vía admin conforme se calibre.
            // Pendiente de diseño (no resuelto aquí): si una regla sembrada contra el Key genérico
            // ("pharmacy", "convenience_store", "supermarket") debe aplicar también a sus variantes
            // de cadena (pharmacy_guadalajara, supermarket_walmart, etc.) — eso depende de cómo
            // Fase 2 implemente el matching, no de este esquema.
            entity.HasData(
                new BusinessSynergyRule { Id = 1, EvaluatedGiroKey = "convenience_store", NearbyGiroLabel = "Taquería/antojitos", NearbyGiroKeywords = "taqueria,antojitos,tacos", EffectType = SynergyEffectType.Synergy, ScoreDelta = 10, RadiusMeters = 200, Notes = "Fase 0: 61.7% de cobertura real (DENUE+Places) en la muestra de 11 municipios. Sección 8 del documento de referencia (OXXO: comida rápida al paso)." },
                new BusinessSynergyRule { Id = 2, EvaluatedGiroKey = "convenience_store", NearbyGiroLabel = "Estética/barbería", NearbyGiroKeywords = "estetica,barberia,salon de belleza", EffectType = SynergyEffectType.Synergy, ScoreDelta = 8, RadiusMeters = 200, Notes = "Fase 0: 80.9% de cobertura real — el giro satélite mejor cubierto de la muestra." },
                new BusinessSynergyRule { Id = 3, EvaluatedGiroKey = "convenience_store", NearbyGiroLabel = "Ferretería/tlapalería", NearbyGiroKeywords = "ferreteria,tlapaleria", EffectType = SynergyEffectType.Synergy, ScoreDelta = 5, RadiusMeters = 200, Notes = "Fase 0: 53.2% de cobertura real." },
                new BusinessSynergyRule { Id = 4, EvaluatedGiroKey = "pharmacy", NearbyGiroLabel = "Laboratorio clínico", NearbyGiroKeywords = "laboratorio clinico,laboratorio de analisis,analisis clinicos", EffectType = SynergyEffectType.Synergy, ScoreDelta = 10, RadiusMeters = 200, Notes = "Fase 0: 57.4% de cobertura real. Sección 8 (Farmacia: laboratorios de análisis clínicos)." },
                new BusinessSynergyRule { Id = 5, EvaluatedGiroKey = "pharmacy", NearbyGiroLabel = "Consultorio médico/dental", NearbyGiroKeywords = "consultorio medico,consultorio dental,clinica dental", EffectType = SynergyEffectType.Synergy, ScoreDelta = 8, RadiusMeters = 200, Notes = "No medido directamente en Fase 0 (se probó 'laboratorio clinico', no 'consultorio') — estimación por analogía, verificar cobertura real antes de confiar en el número." },
                new BusinessSynergyRule { Id = 6, EvaluatedGiroKey = "supermarket", NearbyGiroLabel = "Tortillería/panadería", NearbyGiroKeywords = "tortilleria,panaderia", EffectType = SynergyEffectType.Synergy, ScoreDelta = 6, RadiusMeters = 200, Notes = "Fase 0: 51.1% de cobertura real para 'tortilleria'. Sección 8 (Supermercado/descuento: tortillerías y panaderías tradicionales)." },
                // tiendas_3b (no "convenience_store"): misma lógica de negocio que OXXO (formato de
                // conveniencia, compra por cercanía/impulso), pero NO hereda automáticamente las
                // reglas de convenience_store — el match de EvaluatedGiroKey es exacto, no por
                // familia de giro (ver comentario de arriba). Se replican aquí sus mismos 3 pares
                // y deltas en vez de inventar números nuevos, porque la muestra propia de 3B en
                // Fase 0 es demasiado chica para calibrar (solo 3 tiendas 3B reales detectadas por
                // DENUE en los 11 municipios — 18 combinaciones, no las ~282-918 de OXXO/farmacia/
                // súper), aunque la dirección coincide: estética y ferretería salieron 100% (3/3)
                // cubiertas, taquería 67% (2/3) — consistente con lo medido para convenience_store,
                // no contradictorio. cedis_tiendas_3b (el centro de distribución) se deja fuera a
                // propósito: no es una tienda de piso que le importe tener un satélite cerca.
                new BusinessSynergyRule { Id = 7, EvaluatedGiroKey = "tiendas_3b", NearbyGiroLabel = "Taquería/antojitos", NearbyGiroKeywords = "taqueria,antojitos,tacos", EffectType = SynergyEffectType.Synergy, ScoreDelta = 10, RadiusMeters = 200, Notes = "Mismo delta que convenience_store (id 1) — 3B es el mismo formato de conveniencia que OXXO. Muestra propia de 3B en Fase 0: 67% (2/3), consistente pero insuficiente para calibrar un número distinto." },
                new BusinessSynergyRule { Id = 8, EvaluatedGiroKey = "tiendas_3b", NearbyGiroLabel = "Estética/barbería", NearbyGiroKeywords = "estetica,barberia,salon de belleza", EffectType = SynergyEffectType.Synergy, ScoreDelta = 8, RadiusMeters = 200, Notes = "Mismo delta que convenience_store (id 2). Muestra propia de 3B en Fase 0: 100% (3/3)." },
                new BusinessSynergyRule { Id = 9, EvaluatedGiroKey = "tiendas_3b", NearbyGiroLabel = "Ferretería/tlapalería", NearbyGiroKeywords = "ferreteria,tlapaleria", EffectType = SynergyEffectType.Synergy, ScoreDelta = 5, RadiusMeters = 200, Notes = "Mismo delta que convenience_store (id 3). Muestra propia de 3B en Fase 0: 100% (3/3)." },
                // Variantes de cadena de pharmacy/supermarket cuyo propio desglose en Fase 0 (no solo
                // el agregado genérico) ya tenía suficiente muestra (10-21 combinaciones) para decidir
                // por cadena, en vez de copiar ciegamente la regla del giro genérico — por eso NO están
                // todas las cadenas aquí: Farmacia San Pablo (40%, n=10) y Walmart (0%, n=4) se dejaron
                // fuera a propósito porque su propio dato real no sostiene la sinergia, no por falta de
                // dato. Las demás cadenas de pharmacy/supermarket (Soriana, La Comer, Fresko, City
                // Market, Neto, Bara, Waldo's) no tienen ningún dato de Fase 0 — no se sembraron porque
                // no hay evidencia, ni a favor ni en contra.
                new BusinessSynergyRule { Id = 10, EvaluatedGiroKey = "pharmacy_guadalajara", NearbyGiroLabel = "Laboratorio clínico", NearbyGiroKeywords = "laboratorio clinico,laboratorio de analisis,analisis clinicos", EffectType = SynergyEffectType.Synergy, ScoreDelta = 10, RadiusMeters = 200, Notes = "Mismo delta que pharmacy (id 4). Desglose propio de Fase 0 para esta cadena: 76.9% (10/13)." },
                new BusinessSynergyRule { Id = 11, EvaluatedGiroKey = "pharmacy_ahorro", NearbyGiroLabel = "Laboratorio clínico", NearbyGiroKeywords = "laboratorio clinico,laboratorio de analisis,analisis clinicos", EffectType = SynergyEffectType.Synergy, ScoreDelta = 10, RadiusMeters = 200, Notes = "Mismo delta que pharmacy (id 4). Desglose propio de Fase 0 para esta cadena: 85.7% (18/21)." },
                new BusinessSynergyRule { Id = 12, EvaluatedGiroKey = "pharmacy_similares", NearbyGiroLabel = "Laboratorio clínico", NearbyGiroKeywords = "laboratorio clinico,laboratorio de analisis,analisis clinicos", EffectType = SynergyEffectType.Synergy, ScoreDelta = 10, RadiusMeters = 200, Notes = "Mismo delta que pharmacy (id 4). Desglose propio de Fase 0 para esta cadena: 73.7% (14/19)." },
                new BusinessSynergyRule { Id = 13, EvaluatedGiroKey = "supermarket_bodega_aurrera", NearbyGiroLabel = "Tortillería/panadería", NearbyGiroKeywords = "tortilleria,panaderia", EffectType = SynergyEffectType.Synergy, ScoreDelta = 6, RadiusMeters = 200, Notes = "Mismo delta que supermarket (id 6). Desglose propio de Fase 0 para esta cadena: 57.1% (8/14)." },
                new BusinessSynergyRule { Id = 14, EvaluatedGiroKey = "aurrera_express", NearbyGiroLabel = "Tortillería/panadería", NearbyGiroKeywords = "tortilleria,panaderia", EffectType = SynergyEffectType.Synergy, ScoreDelta = 6, RadiusMeters = 200, Notes = "Mismo delta que supermarket (id 6). Desglose propio de Fase 0 para esta cadena: 60% (6/10)." },
                new BusinessSynergyRule { Id = 15, EvaluatedGiroKey = "supermarket_chedraui", NearbyGiroLabel = "Tortillería/panadería", NearbyGiroKeywords = "tortilleria,panaderia", EffectType = SynergyEffectType.Synergy, ScoreDelta = 6, RadiusMeters = 200, Notes = "Mismo delta que supermarket (id 6). Desglose propio de Fase 0 para esta cadena: 53.3% (8/15)." }
            );
        });

        builder.Entity<ListingAddress>(entity =>
        {
            entity.HasKey(a => a.ListingId);
            entity.Property(a => a.Street).HasMaxLength(300).IsRequired();
            entity.Property(a => a.Colonia).HasMaxLength(150).IsRequired();
            entity.Property(a => a.City).HasMaxLength(100).IsRequired();
            entity.Property(a => a.State).HasMaxLength(100).IsRequired();
            entity.Property(a => a.ZipCode).HasMaxLength(20).IsRequired();
            entity.Property(a => a.Country).HasMaxLength(100).IsRequired();

            // Replaces a plain index on City: every city filter in ListingsController compares
            // case-insensitively, which a plain B-tree on City can't serve (Postgres can't match
            // an index to a column wrapped in lower(...) at query time) — see ListingAddress.
            // CityLower's own comment.
            entity.Property(a => a.CityLower)
                  .HasMaxLength(100)
                  .HasComputedColumnSql("lower(city)", stored: true);
            entity.HasIndex(a => a.CityLower);
        });

        builder.Entity<ListingPriceHistory>(entity =>
        {
            entity.Property(h => h.Price).HasColumnType("numeric(14,2)");
            entity.Property(h => h.Currency).HasMaxLength(3).IsRequired().HasDefaultValue("MXN");
            entity.HasIndex(h => new { h.ListingId, h.RecordedAt });
        });

        builder.Entity<ListingViabilityMatch>(entity =>
        {
            entity.Property(m => m.BusinessTypeKey).HasMaxLength(50).IsRequired();
            // One row per (listing, giro) — recomputing on edit upserts into this instead of ever
            // accumulating duplicate rows for the same pair.
            entity.HasIndex(m => new { m.ListingId, m.BusinessTypeKey }).IsUnique();
            // Backs the map/list filter ("terrenos viables para Tiendas 3B") — a straight lookup
            // by key, Score needs no index of its own since every stored row is already >= 80.
            entity.HasIndex(m => m.BusinessTypeKey);
        });

        builder.Entity<Favorite>(entity =>
        {
            entity.HasIndex(f => new { f.UserId, f.ListingId }).IsUnique();

            entity.HasOne(f => f.User)
                  .WithMany(u => u.Favorites)
                  .HasForeignKey(f => f.UserId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(f => f.Listing)
                  .WithMany(l => l.Favorites)
                  .HasForeignKey(f => f.ListingId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Inquiry>(entity =>
        {
            entity.HasOne(i => i.Listing)
                  .WithMany(l => l.Inquiries)
                  .HasForeignKey(i => i.ListingId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(i => i.Sender)
                  .WithMany()
                  .HasForeignKey(i => i.SenderId)
                  .OnDelete(DeleteBehavior.SetNull);

            // Partial unique index (only rows where a key was actually sent) — makes a retried
            // POST with the same Idempotency-Key fail at the database with a unique-violation
            // instead of silently inserting a second Inquiry row; see InquiriesController.Create.
            entity.HasIndex(i => i.IdempotencyKey)
                  .IsUnique()
                  .HasFilter("idempotency_key IS NOT NULL");
        });

        builder.Entity<SavedSearch>(entity =>
        {
            entity.Property(s => s.MinPrice).HasColumnType("numeric(14,2)");
            entity.Property(s => s.MaxPrice).HasColumnType("numeric(14,2)");
            entity.HasIndex(s => s.UserId);

            entity.HasOne(s => s.User)
                  .WithMany(u => u.SavedSearches)
                  .HasForeignKey(s => s.UserId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<PaidApiCall>(entity =>
        {
            entity.Property(c => c.Service).HasMaxLength(40);
            entity.Property(c => c.Page).HasMaxLength(200);
            entity.HasIndex(c => c.CreatedAt);
        });

        builder.Entity<VerifiedStore>(entity =>
        {
            entity.Property(s => s.ChainTerm).HasMaxLength(100);
            entity.Property(s => s.Name).HasMaxLength(150);
            entity.Property(s => s.Source).HasMaxLength(200);
            entity.HasIndex(s => new { s.Latitude, s.Longitude });
        });

        builder.Entity<AgebPopulation>(entity =>
        {
            entity.HasKey(a => a.Cvegeo);
            entity.Property(a => a.Cvegeo).HasMaxLength(13);
            // GIST, not the default B-tree — required for PostGIS's ST_Contains to use an index
            // instead of scanning every AGEB polygon on every opportunity-analysis map click.
            entity.HasIndex(a => a.Boundary).HasMethod("GIST");
        });

        builder.Entity<RoadNetworkSegment>(entity =>
        {
            entity.Property(r => r.Classification).HasMaxLength(40);
            // Same reasoning as AgebPopulation.Boundary above — GIST so the /roads viewport query
            // (ST_Intersects against a bbox) can use the index instead of scanning every segment.
            entity.HasIndex(r => r.Path).HasMethod("GIST");
        });

        builder.Entity<WaterFeature>(entity =>
        {
            // OsmId is the import's own natural key (see the entity's own comment) — not an
            // auto-increment Id, so EF must be told explicitly which property is the key.
            entity.HasKey(w => w.OsmId);
            entity.Property(w => w.OsmId).ValueGeneratedNever();
            entity.Property(w => w.Fclass).HasMaxLength(20);
            // Same reasoning as RoadNetworkSegment.Path above — GIST so a future ST_DWithin
            // buffer check (CONAGUA zona federal) can use the index.
            entity.HasIndex(w => w.Path).HasMethod("GIST");
        });

        builder.Entity<WaterBody>(entity =>
        {
            entity.HasKey(w => w.OsmId);
            entity.Property(w => w.OsmId).ValueGeneratedNever();
            entity.Property(w => w.Fclass).HasMaxLength(20);
            entity.HasIndex(w => w.Boundary).HasMethod("GIST");
        });

        builder.Entity<RailwaySegment>(entity =>
        {
            entity.HasKey(r => r.OsmId);
            entity.Property(r => r.OsmId).ValueGeneratedNever();
            entity.Property(r => r.Fclass).HasMaxLength(20);
            entity.HasIndex(r => r.Path).HasMethod("GIST");
        });

        builder.Entity<OportunidadScore>(entity =>
        {
            entity.HasKey(s => new { s.Cvegeo, s.GiroKey });
            entity.Property(s => s.Cvegeo).HasMaxLength(13);
            entity.Property(s => s.GiroKey).HasMaxLength(100);
            // Looked up by GiroKey alone in GetOportunidad (filtered further by the AGEBs in
            // view) and by GiroKey alone in the recompute's own delete-then-insert.
            entity.HasIndex(s => s.GiroKey);
            // (GiroKey, RecomputeRunId) — the batched/resumable recompute's own access pattern
            // (StartOrResumeRunAsync's alreadyDone lookup, FinishRunAsync's ranking/cleanup), which
            // the GiroKey-only index above doesn't serve well once a giro has many thousands of
            // rows across its history.
            entity.HasIndex(s => new { s.GiroKey, s.RecomputeRunId });
        });

        builder.Entity<OportunidadRecomputeRun>(entity =>
        {
            entity.HasKey(r => r.GiroKey);
            entity.Property(r => r.GiroKey).HasMaxLength(100);
        });

        builder.Entity<ExternalApiCacheEntry>(entity =>
        {
            entity.HasKey(e => e.Key);
            // search-term + rounded-coordinate + radius keys (see DenueService/GooglePlacesService's
            // own cache-key building) comfortably fit well under this; generous headroom over a
            // tight fit costs nothing here.
            entity.Property(e => e.Key).HasMaxLength(300);
            entity.Property(e => e.ValueJson).HasColumnType("text");
            // Read on every lookup via ExpiresAt; nothing currently deletes expired rows, but an
            // index here costs little and pays for itself the moment a cleanup job does exist.
            entity.HasIndex(e => e.ExpiresAt);
        });

        builder.Entity<OportunidadSettings>(entity =>
        {
            // Single row (Id always 1) — seeded here so a fresh database (or this migration,
            // applied to an existing one) always has exactly one row for
            // OportunidadSettingsProvider.GetAsync's SingleAsync to find, same pattern as any
            // other seed-data HasData call in this file.
            entity.HasData(new OportunidadSettings
            {
                Id = 1,
                VialidadWeight = 0.25, // matches OportunidadScoring.DefaultVialidadWeight
                HuffDistanceDecayExponent = 2.0,
                HuffMinDistanceMeters = 150.0,
                UpdatedAt = new DateTime(2026, 12, 7, 0, 0, 0, DateTimeKind.Utc)
            });
        });

        builder.Entity<MunicipalBoundary>(entity =>
        {
            entity.HasKey(m => m.Cvegeo);
            entity.Property(m => m.Cvegeo).HasMaxLength(5);
            entity.Property(m => m.Name).HasMaxLength(100);
            entity.Property(m => m.StateName).HasMaxLength(100);
            entity.HasIndex(m => m.Boundary).HasMethod("GIST");
        });

        builder.Entity<MexicanState>(entity =>
        {
            entity.HasKey(s => s.Code);
            entity.Property(s => s.Code).HasMaxLength(2);
            entity.Property(s => s.Name).HasMaxLength(100);
        });

        builder.Entity<ErrorLog>(entity =>
        {
            // No FK to ApplicationUser on purpose: an error log is an audit trail, not a live
            // relationship — it should survive (with UserEmail as the readable trace) even if the
            // account is later deleted, rather than being cascade-deleted or blocking the delete.
            entity.HasIndex(e => e.OccurredAt);
            entity.HasIndex(e => e.Resolved);
            // Backs ErrorsController's grouping GROUP BY, its four per-group "latest occurrence"
            // subqueries, and ResolveGroup's bulk WHERE — all filtered on this signature. Message
            // is deliberately left out of the index itself (Postgres's B-tree row-size limit is
            // ~2.7KB, and Message can run up to 2000 chars/~8KB worst case per ErrorsController's
            // own MaxMessageLength) — Source/Severity/Section already narrows to a small handful
            // of rows in practice, and Postgres filters the rest by Message with a plain scan over
            // that narrowed set instead of needing it in the index too.
            entity.HasIndex(e => new { e.Source, e.Severity, e.Section });
        });

        builder.Entity<PageView>(entity =>
        {
            // Backs PageViewsController.Stats' "WHERE viewed_at >= cutoff" filter (the last N
            // weeks) before grouping, and the GROUP BY date_trunc('week', viewed_at), PathPattern
            // that follows it.
            entity.HasIndex(e => e.ViewedAt);
            entity.HasIndex(e => new { e.PathPattern, e.ViewedAt });
        });

        builder.Entity<Fraccionamiento>(entity =>
        {
            // Backs both the admin queue's status filter and the ingestion endpoint's
            // dedup lookup (status + a proximity search over lat/lng).
            entity.HasIndex(f => f.Status);
            entity.HasIndex(f => new { f.Latitude, f.Longitude });
            entity.Property(f => f.GoogleRating).HasColumnType("numeric(2,1)");

            entity.HasMany(f => f.Sources)
                  .WithOne(s => s.Fraccionamiento)
                  .HasForeignKey(s => s.FraccionamientoId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<InfrastructureProject>(entity =>
        {
            // Backs InfrastructureProjectProximity's bbox prefilter — same shape as
            // Fraccionamiento's own lat/lng index above.
            entity.HasIndex(p => new { p.Latitude, p.Longitude });
        });

        builder.Entity<TrafficCountStation>(entity =>
        {
            // Backs TrafficCountStationProximity's bbox prefilter — same shape as
            // InfrastructureProject's own lat/lng index above.
            entity.HasIndex(s => new { s.Latitude, s.Longitude });
        });

        builder.Entity<PipelineStage>(entity =>
        {
            entity.Property(s => s.Name).HasMaxLength(100).IsRequired();
            entity.Property(s => s.Description).HasMaxLength(300).IsRequired();
            entity.HasIndex(s => s.SortOrder).IsUnique();

            entity.HasMany(s => s.DocumentTemplates)
                  .WithOne(t => t.Stage)
                  .HasForeignKey(t => t.StageId)
                  .OnDelete(DeleteBehavior.Cascade);

            // The sale pipeline's fixed set of steps, in order. Ids 4 and 7 are the two
            // contract-review checkpoints (exclusivity contract, then compraventa/notaría) that
            // the frontend flags for legal sign-off before the agent moves the deal onward.
            entity.HasData(
                new PipelineStage { Id = 1, Name = "Prospección", Description = "Captación del cliente", SortOrder = 1, RequiresLegalReview = false },
                new PipelineStage { Id = 2, Name = "Revisión documental", Description = "Legal / propiedad", SortOrder = 2, RequiresLegalReview = false },
                new PipelineStage { Id = 3, Name = "Contrato de exclusividad", Description = "Firma con el vendedor", SortOrder = 3, RequiresLegalReview = false },
                new PipelineStage { Id = 4, Name = "Revisión de contrato (1)", Description = "Validación legal exclusividad", SortOrder = 4, RequiresLegalReview = true },
                new PipelineStage { Id = 5, Name = "Promoción y visitas", Description = "Marketing activo", SortOrder = 5, RequiresLegalReview = false },
                new PipelineStage { Id = 6, Name = "Negociación y oferta", Description = "Oferta del comprador", SortOrder = 6, RequiresLegalReview = false },
                new PipelineStage { Id = 7, Name = "Revisión de contrato (2)", Description = "Compraventa / notaría", SortOrder = 7, RequiresLegalReview = true },
                new PipelineStage { Id = 8, Name = "Cierre y escrituración", Description = "Firma final", SortOrder = 8, RequiresLegalReview = false },
                new PipelineStage { Id = 9, Name = "Post-venta", Description = "Entrega y seguimiento", SortOrder = 9, RequiresLegalReview = false }
            );
        });

        builder.Entity<PipelineStageDocumentTemplate>(entity =>
        {
            entity.Property(t => t.Name).HasMaxLength(200).IsRequired();
            entity.HasIndex(t => new { t.StageId, t.Name }).IsUnique();

            // Default checklist per stage — mirrors the pipeline prototype's STAGE_DOCS. Copied
            // (unverified) into SaleProcessDocument by SaleProcessService the first time a
            // SaleProcess reaches that stage.
            entity.HasData(
                new PipelineStageDocumentTemplate { Id = 1, StageId = 1, SortOrder = 1, Name = "Identificación oficial del propietario" },
                new PipelineStageDocumentTemplate { Id = 2, StageId = 1, SortOrder = 2, Name = "Comprobante de domicilio" },
                new PipelineStageDocumentTemplate { Id = 3, StageId = 1, SortOrder = 3, Name = "Ficha de datos del inmueble" },

                new PipelineStageDocumentTemplate { Id = 4, StageId = 2, SortOrder = 1, Name = "Escritura pública inscrita" },
                new PipelineStageDocumentTemplate { Id = 5, StageId = 2, SortOrder = 2, Name = "Boleta predial al corriente" },
                new PipelineStageDocumentTemplate { Id = 6, StageId = 2, SortOrder = 3, Name = "Certificado de libertad de gravamen" },
                new PipelineStageDocumentTemplate { Id = 7, StageId = 2, SortOrder = 4, Name = "Comprobante de servicios (agua/luz)" },

                new PipelineStageDocumentTemplate { Id = 8, StageId = 3, SortOrder = 1, Name = "Contrato de exclusividad firmado" },
                new PipelineStageDocumentTemplate { Id = 9, StageId = 3, SortOrder = 2, Name = "Identificación de quien firma" },
                new PipelineStageDocumentTemplate { Id = 10, StageId = 3, SortOrder = 3, Name = "Formato KYC / prevención de lavado" },

                new PipelineStageDocumentTemplate { Id = 11, StageId = 4, SortOrder = 1, Name = "Dictamen del abogado sobre el contrato de exclusividad" },
                new PipelineStageDocumentTemplate { Id = 12, StageId = 4, SortOrder = 2, Name = "Acta de revisión de cláusulas" },

                new PipelineStageDocumentTemplate { Id = 13, StageId = 5, SortOrder = 1, Name = "Ficha técnica comercial" },
                new PipelineStageDocumentTemplate { Id = 14, StageId = 5, SortOrder = 2, Name = "Fotografías / video del inmueble" },
                new PipelineStageDocumentTemplate { Id = 15, StageId = 5, SortOrder = 3, Name = "Autorización de publicación" },

                new PipelineStageDocumentTemplate { Id = 16, StageId = 6, SortOrder = 1, Name = "Carta de oferta del comprador" },
                new PipelineStageDocumentTemplate { Id = 17, StageId = 6, SortOrder = 2, Name = "Comprobante de solvencia / precalificación crédito" },

                new PipelineStageDocumentTemplate { Id = 18, StageId = 7, SortOrder = 1, Name = "Minuta de compraventa revisada por notaría" },
                new PipelineStageDocumentTemplate { Id = 19, StageId = 7, SortOrder = 2, Name = "Dictamen del abogado sobre el contrato de compraventa" },
                new PipelineStageDocumentTemplate { Id = 20, StageId = 7, SortOrder = 3, Name = "Carta saldo / cancelación de hipoteca (si aplica)" },

                new PipelineStageDocumentTemplate { Id = 21, StageId = 8, SortOrder = 1, Name = "Avalúo comercial oficial" },
                new PipelineStageDocumentTemplate { Id = 22, StageId = 8, SortOrder = 2, Name = "Hoja de retención ISR" },
                new PipelineStageDocumentTemplate { Id = 23, StageId = 8, SortOrder = 3, Name = "Escritura de compraventa firmada" },

                new PipelineStageDocumentTemplate { Id = 24, StageId = 9, SortOrder = 1, Name = "Acta de entrega-recepción" },
                new PipelineStageDocumentTemplate { Id = 25, StageId = 9, SortOrder = 2, Name = "Carta garantía / finiquito" },
                new PipelineStageDocumentTemplate { Id = 26, StageId = 9, SortOrder = 3, Name = "Encuesta de satisfacción" }
            );
        });

        builder.Entity<SaleProcess>(entity =>
        {
            entity.Property(s => s.ClientName).HasMaxLength(200).IsRequired();
            entity.Property(s => s.ClientPhone).HasMaxLength(30).IsRequired();
            entity.Property(s => s.PropertyAddress).HasMaxLength(300).IsRequired();
            entity.Property(s => s.EstimatedPrice).HasColumnType("numeric(14,2)");
            entity.HasIndex(s => s.AgentUserId);
            entity.HasIndex(s => s.CurrentStageId);

            entity.HasOne(s => s.AgentUser)
                  .WithMany()
                  .HasForeignKey(s => s.AgentUserId)
                  .OnDelete(DeleteBehavior.Cascade);

            // SetNull, not Cascade/Restrict: removing or un-publishing the Listing must never
            // take the sale process (and its history/checklist/tasks) down with it.
            entity.HasOne(s => s.Listing)
                  .WithMany()
                  .HasForeignKey(s => s.ListingId)
                  .OnDelete(DeleteBehavior.SetNull);

            // Restrict, not SetNull/Cascade: the stage catalog is fixed and never deleted, so
            // this only guards against a future catalog edit accidentally removing a stage still
            // referenced by live sale processes.
            entity.HasOne(s => s.CurrentStage)
                  .WithMany()
                  .HasForeignKey(s => s.CurrentStageId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<SaleProcessDocument>(entity =>
        {
            entity.Property(d => d.Name).HasMaxLength(200).IsRequired();
            entity.HasIndex(d => d.SaleProcessId);

            entity.HasOne(d => d.SaleProcess)
                  .WithMany(s => s.Documents)
                  .HasForeignKey(d => d.SaleProcessId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(d => d.Stage)
                  .WithMany()
                  .HasForeignKey(d => d.StageId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<SaleProcessTask>(entity =>
        {
            entity.Property(t => t.Title).HasMaxLength(300).IsRequired();
            entity.HasIndex(t => t.SaleProcessId);

            entity.HasOne(t => t.SaleProcess)
                  .WithMany(s => s.Tasks)
                  .HasForeignKey(t => t.SaleProcessId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<RefreshToken>(entity =>
        {
            entity.Property(t => t.TokenHash).HasMaxLength(64).IsRequired();
            // Every lookup is by hash (refresh/logout); UserId backs "revoke all for this user"
            // on reuse detection.
            entity.HasIndex(t => t.TokenHash).IsUnique();
            entity.HasIndex(t => t.UserId);

            entity.HasOne(t => t.User)
                  .WithMany()
                  .HasForeignKey(t => t.UserId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Cadena>(entity =>
        {
            entity.Property(c => c.Slug).HasMaxLength(50).IsRequired();
            entity.HasIndex(c => c.Slug).IsUnique();
            entity.Property(c => c.Nombre).HasMaxLength(100).IsRequired();
            entity.Property(c => c.Categoria).HasMaxLength(50).IsRequired();
            entity.Property(c => c.ModeloAdquisicion).HasMaxLength(50).IsRequired();

            entity.HasMany(c => c.Perfiles)
                  .WithOne(p => p.Cadena)
                  .HasForeignKey(p => p.CadenaId)
                  .OnDelete(DeleteBehavior.Cascade);

            // Starter catalog, EXACTLY the spec's own "VALIDAR antes de publicar" seed (section 3)
            // — real public references as of the market-study doc's own research date (27/11/2026),
            // not yet confirmed with each chain's expansion department. Only the three chains with
            // a concrete, mostly-unconditional public minimum are seeded for this first cut
            // (EvaluacionCadenasService below); Bodega Aurrerá Express ("inferido", no real source)
            // and the farmacia/pizzería "sin perfil" placeholders are deliberately left out rather
            // than seeded with criteria this app can't actually stand behind yet. 3B CEDIS (below)
            // was added later, directly from requirements the user supplied in chat (2026-12-15) —
            // no published source to cite, hence FuenteTipo.Inferido on its own perfil.
            entity.HasData(
                new Cadena { Id = CadenaIds.Oxxo, Slug = "oxxo", Nombre = "Oxxo", Categoria = "conveniencia", ModeloAdquisicion = "renta", Activa = true, CreadoEn = SeedDate },
                new Cadena { Id = CadenaIds.TresB, Slug = "3b-tienda", Nombre = "Tiendas 3B", Categoria = "abarrotes", ModeloAdquisicion = "mixto", Activa = true, CreadoEn = SeedDate },
                new Cadena { Id = CadenaIds.Neto, Slug = "neto", Nombre = "Tiendas Neto", Categoria = "abarrotes", ModeloAdquisicion = "mixto", Activa = true, CreadoEn = SeedDate },
                // ModeloAdquisicion "mixto" is a guess (same as Tiendas 3B's own row) — the
                // requirements the user pasted say nothing about rent-vs-buy for this format.
                new Cadena { Id = CadenaIds.Cedis, Slug = "3b-cedis", Nombre = "3B CEDIS", Categoria = "logistica", ModeloAdquisicion = "mixto", Activa = true, CreadoEn = SeedDate }
            );
        });

        builder.Entity<CadenaPerfil>(entity =>
        {
            entity.Property(p => p.FuenteUrl).HasMaxLength(500);
            entity.Property(p => p.Comentarios).HasMaxLength(1000);
            entity.HasIndex(p => new { p.CadenaId, p.Version }).IsUnique();

            entity.HasMany(p => p.Criterios)
                  .WithOne(c => c.Perfil)
                  .HasForeignKey(c => c.PerfilId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasData(
                new CadenaPerfil { Id = CadenaIds.OxxoPerfil, CadenaId = CadenaIds.Oxxo, Version = 1, Vigente = true, VerificadoEn = SeedVerifiedOn, FuenteTipo = FuenteTipo.Prensa, Comentarios = "Referencia pública (estudio-mercado-y-plan-de-accion-terrenos-cadenas.md); sin contacto directo con expansión Oxxo todavía." },
                new CadenaPerfil { Id = CadenaIds.TresBPerfil, CadenaId = CadenaIds.TresB, Version = 1, Vigente = true, VerificadoEn = SeedVerifiedOn, FuenteTipo = FuenteTipo.Oficial, Comentarios = "Página oficial de 3B (captura 2026-11-27); la superficie de terreno (vs. local/bodega ya construidos) está pendiente de confirmar con expansión — ver el criterio superficie_m2." },
                new CadenaPerfil { Id = CadenaIds.NetoPerfil, CadenaId = CadenaIds.Neto, Version = 1, Vigente = true, VerificadoEn = SeedVerifiedOn, FuenteTipo = FuenteTipo.Prensa, Comentarios = "Referencia pública (estudio-mercado-y-plan-de-accion-terrenos-cadenas.md); sin contacto directo con expansión Neto todavía." },
                new CadenaPerfil { Id = CadenaIds.CedisPerfil, CadenaId = CadenaIds.Cedis, Version = 1, Vigente = true, VerificadoEn = new DateOnly(2026, 12, 15), FuenteTipo = FuenteTipo.Inferido, Comentarios = "Requisitos aportados por el usuario en chat (2026-12-15), sin fuente pública citada ni contacto con expansión 3B todavía — ver CadenaCriterio.Explicacion de cada fila para lo que SÍ y NO se evalúa." }
            );
        });

        builder.Entity<CadenaCriterio>(entity =>
        {
            entity.Property(c => c.Codigo).HasMaxLength(50).IsRequired();
            entity.Property(c => c.EtiquetaUsuario).HasMaxLength(200).IsRequired();
            entity.Property(c => c.Explicacion).HasMaxLength(500);
            entity.HasIndex(c => new { c.PerfilId, c.Codigo }).IsUnique();

            // The "Todas" row in the spec's own seed table (régimen privado, libre de gravamen,
            // uso de suelo compatible) isn't modeled as a fake shared Cadena — each real chain's
            // own perfil below just repeats these same three criteria, since every chain profile
            // needs its own self-contained criterio list for EvaluacionCadenasService to read.
            entity.HasData(
                // Oxxo
                new CadenaCriterio { Id = CadenaIds.Criterio(1), PerfilId = CadenaIds.OxxoPerfil, Codigo = "superficie_m2", Operador = CriterioOperador.Gte, ValorMin = 300, Excluyente = true, Peso = 1, EtiquetaUsuario = "Superficie mínima 300 m²" },
                new CadenaCriterio { Id = CadenaIds.Criterio(2), PerfilId = CadenaIds.OxxoPerfil, Codigo = "frente_m", Operador = CriterioOperador.Gte, ValorMin = 15, Excluyente = true, Peso = 1, EtiquetaUsuario = "Frente mínimo 15 m" },
                new CadenaCriterio { Id = CadenaIds.Criterio(3), PerfilId = CadenaIds.OxxoPerfil, Codigo = "fondo_m", Operador = CriterioOperador.Gte, ValorMin = 18, Excluyente = false, Peso = 2, EtiquetaUsuario = "Fondo deseable 18 m" },
                new CadenaCriterio { Id = CadenaIds.Criterio(4), PerfilId = CadenaIds.OxxoPerfil, Codigo = "es_esquina", Operador = CriterioOperador.BoolTrue, Excluyente = true, Peso = 1, EtiquetaUsuario = "Debe ser esquina" },
                new CadenaCriterio { Id = CadenaIds.Criterio(5), PerfilId = CadenaIds.OxxoPerfil, Codigo = "vialidades_principales", Operador = CriterioOperador.Gte, ValorMin = 2, Excluyente = false, Peso = 2, EtiquetaUsuario = "2 o más vialidades principales (deseable)" },
                new CadenaCriterio { Id = CadenaIds.Criterio(6), PerfilId = CadenaIds.OxxoPerfil, Codigo = "regimen_propiedad", Operador = CriterioOperador.In, ValorTexto = "Privado", Excluyente = true, Peso = 1, EtiquetaUsuario = "Régimen privado" },
                new CadenaCriterio { Id = CadenaIds.Criterio(7), PerfilId = CadenaIds.OxxoPerfil, Codigo = "libre_gravamen", Operador = CriterioOperador.BoolTrue, Excluyente = true, Peso = 1, EtiquetaUsuario = "Libre de gravamen" },
                new CadenaCriterio { Id = CadenaIds.Criterio(8), PerfilId = CadenaIds.OxxoPerfil, Codigo = "uso_suelo_compatible", Operador = CriterioOperador.BoolTrue, Excluyente = true, Peso = 1, EtiquetaUsuario = "Uso de suelo compatible" },

                // 3B (tienda) — altura_m/forma_regular/estacionamiento/entorno deliberately not
                // seeded here: altura_m only applies to an already-built local/bodega (not a bare
                // terreno), and forma_regular/estacionamiento/entorno are qualitative/conditional
                // criteria this evaluator's current Codigo catalog can't score yet.
                new CadenaCriterio { Id = CadenaIds.Criterio(9), PerfilId = CadenaIds.TresBPerfil, Codigo = "superficie_m2", Operador = CriterioOperador.Gte, ValorMin = 450, Excluyente = true, Peso = 1, EtiquetaUsuario = "Superficie mínima 450 m²", Explicacion = "Mínimo publicado para local/bodega; para un terreno baldío el mínimo real puede ser distinto — confirmar con expansión 3B." },
                new CadenaCriterio { Id = CadenaIds.Criterio(10), PerfilId = CadenaIds.TresBPerfil, Codigo = "frente_m", Operador = CriterioOperador.Gt, ValorMin = 10, Excluyente = true, Peso = 1, EtiquetaUsuario = "Frente mayor a 10 m" },
                new CadenaCriterio { Id = CadenaIds.Criterio(11), PerfilId = CadenaIds.TresBPerfil, Codigo = "regimen_propiedad", Operador = CriterioOperador.In, ValorTexto = "Privado", Excluyente = true, Peso = 1, EtiquetaUsuario = "Régimen privado" },
                new CadenaCriterio { Id = CadenaIds.Criterio(12), PerfilId = CadenaIds.TresBPerfil, Codigo = "libre_gravamen", Operador = CriterioOperador.BoolTrue, Excluyente = true, Peso = 1, EtiquetaUsuario = "Libre de gravamen" },
                new CadenaCriterio { Id = CadenaIds.Criterio(13), PerfilId = CadenaIds.TresBPerfil, Codigo = "uso_suelo_compatible", Operador = CriterioOperador.BoolTrue, Excluyente = true, Peso = 1, EtiquetaUsuario = "Uso de suelo compatible" },
                // Mismo criterio duro que ya aplica a los giros de alto tráfico/reparto pesado en
                // el motor de viabilidad general (BusinessTypeCriteria.RequiresPavedStreetAccess) —
                // una tienda 3B recibe camiones de reparto igual que un OXXO/farmacia/gasolinera.
                // FaltaDato hasta que un admin lo capture en la ficha (ver Lead.CallePavimentada).
                new CadenaCriterio { Id = CadenaIds.Criterio(19), PerfilId = CadenaIds.TresBPerfil, Codigo = "calle_pavimentada", Operador = CriterioOperador.BoolTrue, Excluyente = true, Peso = 1, EtiquetaUsuario = "Calle pavimentada" },

                // Neto
                new CadenaCriterio { Id = CadenaIds.Criterio(14), PerfilId = CadenaIds.NetoPerfil, Codigo = "superficie_m2", Operador = CriterioOperador.Between, ValorMin = 220, ValorMax = 350, Excluyente = true, Peso = 1, EtiquetaUsuario = "Superficie entre 220 y 350 m²" },
                new CadenaCriterio { Id = CadenaIds.Criterio(15), PerfilId = CadenaIds.NetoPerfil, Codigo = "frente_m", Operador = CriterioOperador.Gte, ValorMin = 10, Excluyente = true, Peso = 1, EtiquetaUsuario = "Frente mínimo 10 m" },
                new CadenaCriterio { Id = CadenaIds.Criterio(16), PerfilId = CadenaIds.NetoPerfil, Codigo = "regimen_propiedad", Operador = CriterioOperador.In, ValorTexto = "Privado", Excluyente = true, Peso = 1, EtiquetaUsuario = "Régimen privado" },
                new CadenaCriterio { Id = CadenaIds.Criterio(17), PerfilId = CadenaIds.NetoPerfil, Codigo = "libre_gravamen", Operador = CriterioOperador.BoolTrue, Excluyente = true, Peso = 1, EtiquetaUsuario = "Libre de gravamen" },
                new CadenaCriterio { Id = CadenaIds.Criterio(18), PerfilId = CadenaIds.NetoPerfil, Codigo = "uso_suelo_compatible", Operador = CriterioOperador.BoolTrue, Excluyente = true, Peso = 1, EtiquetaUsuario = "Uso de suelo compatible" },

                // 3B CEDIS — requisitos tal cual los dio el usuario en chat (2026-12-15):
                // Ubicación zona industrial / Uso de suelo comercial / superficie mínima 15,000 m²
                // (local o bodega) / altura mínima 9 m / forma regular / 50 cajones de
                // estacionamiento / 21 andenes de carga y descarga / alta densidad poblacional.
                // "Ubicación: Zona Industrial" y "Uso de Suelo: Comercial" se funden en el mismo
                // booleano genérico uso_suelo_compatible que ya usan las demás cadenas (el admin
                // decide manualmente si el uso de suelo del predio aplica) — no hay un campo propio
                // de tipo de zonificación en Lead. "Entorno: accesos a vialidades principales,
                // carreteras" sí mapea a vialidades_principales, igual que en el perfil de Oxxo.
                // Altura/forma regular/cajones de estacionamiento/andenes de carga-descarga/
                // densidad poblacional generadora quedan FUERA por la misma razón que 3B (tienda)
                // ya documenta arriba: este evaluador no tiene todavía un Codigo que los capture
                // (Lead no registra altura de construcción, forma del predio, cajones ni andenes;
                // la densidad poblacional se calcula por radio en Listing, no existe para Lead).
                new CadenaCriterio { Id = CadenaIds.Criterio(20), PerfilId = CadenaIds.CedisPerfil, Codigo = "superficie_m2", Operador = CriterioOperador.Gte, ValorMin = 15000, Excluyente = true, Peso = 1, EtiquetaUsuario = "Superficie mínima 15,000 m²" },
                new CadenaCriterio { Id = CadenaIds.Criterio(21), PerfilId = CadenaIds.CedisPerfil, Codigo = "vialidades_principales", Operador = CriterioOperador.Gte, ValorMin = 1, Excluyente = false, Peso = 2, EtiquetaUsuario = "Acceso a vialidad principal o carretera (deseable)" },
                new CadenaCriterio { Id = CadenaIds.Criterio(22), PerfilId = CadenaIds.CedisPerfil, Codigo = "regimen_propiedad", Operador = CriterioOperador.In, ValorTexto = "Privado", Excluyente = true, Peso = 1, EtiquetaUsuario = "Régimen privado" },
                new CadenaCriterio { Id = CadenaIds.Criterio(23), PerfilId = CadenaIds.CedisPerfil, Codigo = "libre_gravamen", Operador = CriterioOperador.BoolTrue, Excluyente = true, Peso = 1, EtiquetaUsuario = "Libre de gravamen" },
                new CadenaCriterio { Id = CadenaIds.Criterio(24), PerfilId = CadenaIds.CedisPerfil, Codigo = "uso_suelo_compatible", Operador = CriterioOperador.BoolTrue, Excluyente = true, Peso = 1, EtiquetaUsuario = "Uso de suelo compatible" },
                new CadenaCriterio { Id = CadenaIds.Criterio(25), PerfilId = CadenaIds.CedisPerfil, Codigo = "calle_pavimentada", Operador = CriterioOperador.BoolTrue, Excluyente = true, Peso = 1, EtiquetaUsuario = "Calle pavimentada" }
            );
        });
    }

    // Fixed, hand-assigned Guids for the Cadena/CadenaPerfil/CadenaCriterio seed above — HasData
    // needs stable keys across migrations, unlike `= Guid.NewGuid()` on the entity itself (which
    // would generate a new value every time the model snapshot is rebuilt).
    private static class CadenaIds
    {
        public static readonly Guid Oxxo = Guid.Parse("00000000-0000-0000-0001-000000000001");
        public static readonly Guid TresB = Guid.Parse("00000000-0000-0000-0001-000000000002");
        public static readonly Guid Neto = Guid.Parse("00000000-0000-0000-0001-000000000003");
        public static readonly Guid Cedis = Guid.Parse("00000000-0000-0000-0001-000000000004");

        public static readonly Guid OxxoPerfil = Guid.Parse("00000000-0000-0000-0002-000000000001");
        public static readonly Guid TresBPerfil = Guid.Parse("00000000-0000-0000-0002-000000000002");
        public static readonly Guid NetoPerfil = Guid.Parse("00000000-0000-0000-0002-000000000003");
        public static readonly Guid CedisPerfil = Guid.Parse("00000000-0000-0000-0002-000000000004");

        public static Guid Criterio(int n) => Guid.Parse($"00000000-0000-0000-0003-{n:D12}");
    }

    private static readonly DateTime SeedDate = new(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly SeedVerifiedOn = new(2026, 11, 27);
}
