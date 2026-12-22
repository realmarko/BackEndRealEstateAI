namespace RealEstate.Api.Models.Entities;

// A message a prospective buyer/renter sends to a listing owner
public class Inquiry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ListingId { get; set; }
    public Listing? Listing { get; set; }

    public Guid? SenderId { get; set; }
    public ApplicationUser? Sender { get; set; }

    public string SenderName { get; set; } = string.Empty;
    public string SenderEmail { get; set; } = string.Empty;
    public string? SenderPhone { get; set; }
    public string Message { get; set; } = string.Empty;

    // Buyer-qualification answers, all optional — asked in the contact form so the listing
    // owner/agent can tell a serious, ready-to-buy lead from someone just browsing.
    public FundingMethod? FundingMethod { get; set; }
    public PurchaseTimeline? Timeline { get; set; }
    public bool? HasAgent { get; set; }

    public bool IsRead { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Client-supplied "Idempotency-Key" header value (InquiriesController.Create) — lets a client
    // retry on a timeout/connection drop without risking a duplicate inquiry (and a duplicate
    // fact-sheet email) being created for the same submission. Null for older rows and for any
    // client that doesn't send the header; the unique index below only applies where it's set.
    public string? IdempotencyKey { get; set; }

    // Set only by ListingsController.ContactOwner — marks this as the one persisted trace of a
    // "contact the owner" message (the owner it was emailed to usually has no account/dashboard
    // here at all), so InquiriesController.Received routes it to Admins instead of/alongside the
    // listing's own OwnerId, regardless of who that owner actually is.
    public bool IsOwnerContactNotification { get; set; }
}
