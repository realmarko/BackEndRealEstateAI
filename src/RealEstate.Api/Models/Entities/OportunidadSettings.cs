namespace RealEstate.Api.Models.Entities;

// Single row (Id always 1, seeded by its own migration) — admin-editable at runtime via
// GeomarketingController's settings endpoints, same reasoning as BusinessTypeCriteria: these are
// provisional, defensible-but-unmeasured defaults (no local sales/footfall data yet to calibrate
// against) meant to be tuned over time as real outcomes come in, not fixed constants baked into a
// deploy.
public class OportunidadSettings
{
    public int Id { get; set; }

    // Vialidad/acceso's share of Puntaje (the other share is the Huff-based demand percentile) —
    // see OportunidadScoring.Blend. 0.25 (25%) was the original, never-measured starting point.
    public double VialidadWeight { get; set; }

    // Huff (1964) gravity-model distance decay exponent — 2.0 is the standard textbook default
    // absent a locally-fitted value. Higher values make distance matter more (demand drops off
    // faster with distance); lower values flatten the model toward splitting demand evenly
    // regardless of distance.
    public double HuffDistanceDecayExponent { get; set; }

    // Floor applied to every Huff distance (to the candidate site AND to each competitor) so a
    // population point sitting almost exactly on top of a store doesn't produce a near-infinite
    // attraction score. 150 m is roughly half a city block.
    public double HuffMinDistanceMeters { get; set; }

    public DateTime UpdatedAt { get; set; }
}
