using NetTopologySuite.Geometries;

namespace RealEstate.Api.Models.Entities;

// One row per OSM-equivalent road segment from INEGI's Marco Geoestadístico "ejes de vialidad"
// layer (database/data-imports/vialidades-principales/) — imported once per census/cartography
// edition, same "static reference data" shape as AgebPopulation above, not a live external proxy.
// Only Avenida/Calzada/Boulevard/Carretera/Autopista/Periférico/Viaducto/Eje Vial (Classification
// "Avenida/carretera principal") and Circuito/Circunvalación ("Avenida secundaria") are imported —
// INEGI's much finer street-level TIPOVIAL values (Calle, Privada, Andador, ...) are deliberately
// left out, same reasoning Overpass's primary/secondary-only query used before this replaced it.
public class RoadNetworkSegment
{
    public int Id { get; set; }

    // INEGI's NOMVIAL — null for the rare segment INEGI itself leaves unnamed.
    public string? Name { get; set; }

    // "Avenida/carretera principal" or "Avenida secundaria" — same two labels
    // ViabilityReportPageComponent.ROAD_LINE_STYLES / map-view.component.ts's
    // ROAD_CLASSIFICATION_COLORS already key off, so neither needs to change for this swap.
    public string Classification { get; set; } = string.Empty;

    // SRID 4326 (WGS84) LineString, same reprojection as AgebPopulation.Boundary.
    public Geometry Path { get; set; } = null!;
}
