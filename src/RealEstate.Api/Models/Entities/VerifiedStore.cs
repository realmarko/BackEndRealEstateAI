namespace RealEstate.Api.Models.Entities;

// A store someone confirmed themselves, for the chains DENUE misses. Its data must be first-hand
// (a visit, local knowledge, the chain's own list): never copied from Google Maps or Places.
public class VerifiedStore
{
    public Guid Id { get; set; } = Guid.NewGuid();
    // The giro's DenueSearchTerm, e.g. "bodega aurrera".
    public string ChainTerm { get; set; } = string.Empty;
    public string? Name { get; set; }
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public string Source { get; set; } = string.Empty;
    public DateOnly VerifiedOn { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    // Set on dev once production has this store, whether this send created it or it was there already.
    public DateTime? SentToProdAt { get; set; }
}
