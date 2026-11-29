namespace RealEstate.Api.Models.Entities;

// A seller lead submitted anonymously from the "Vende tu terreno a cadenas comerciales" landing
// page (LeadsController.CreateSellerLead) — unlike Inquiry, there's no existing Listing/Owner
// record to attach this to, so it's persisted on its own (the admin notification email can fail
// silently without losing the submission, same reasoning as Inquiry.IsOwnerContactNotification).
public class Lead
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public string Name { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string? Email { get; set; }

    // Free-text location (colonia/municipio) — this form has no map picker, unlike
    // ListingsController's own address flow.
    public string Location { get; set; } = string.Empty;

    // Both null when the owner picked "no sé" — never a fabricated/estimated number.
    public decimal? LotSizeSqm { get; set; }
    public decimal? AskingPrice { get; set; }

    public string? Notes { get; set; }
}
