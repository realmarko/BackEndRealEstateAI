using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using RealEstate.Api.Data;
using RealEstate.Api.Extensions;
using RealEstate.Api.Models.DTOs;
using RealEstate.Api.Models.Entities;
using RealEstate.Api.Services;

namespace RealEstate.Api.Controllers;

[ApiController]
[Route("api/inquiries")]
public class InquiriesController : ControllerBase
{
    private readonly ApplicationDbContext _db;
    private readonly IEmailService _emailService;
    private readonly IFactSheetBuilderService _factSheetBuilder;
    private readonly ILogger<InquiriesController> _logger;

    public InquiriesController(
        ApplicationDbContext db,
        IEmailService emailService,
        IFactSheetBuilderService factSheetBuilder,
        ILogger<InquiriesController> logger)
    {
        _db = db;
        _emailService = emailService;
        _factSheetBuilder = factSheetBuilder;
        _logger = logger;
    }

    // Anonymous, rate-limited — same "contact without an account" pattern as ListingsController.
    // ContactOwner/LeadsController/etc. TryGetUserId() still links the inquiry to the sender's
    // account when they happen to be signed in (so it shows up in their own sent messages), but
    // SenderName/Email/Phone from the form are what the listing's agent actually sees either way.
    // The Idempotency-Key header is optional — older/other clients that don't send one just get
    // the old at-most-once-per-request behavior (no dedup, same as before this header existed).
    [EnableRateLimiting("contact")]
    [HttpPost]
    public async Task<IActionResult> Create(InquiryCreateDto dto, [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey)
    {
        // A client-side retry (timeout, dropped connection, double-tap) replaying the same key for
        // a request that actually succeeded the first time: already saved, already (best-effort)
        // emailed — nothing left to do, so this must NOT re-insert or re-send the fact-sheet email.
        if (!string.IsNullOrEmpty(idempotencyKey) &&
            await _db.Inquiries.AnyAsync(i => i.IdempotencyKey == idempotencyKey))
        {
            return NoContent();
        }

        // Images/Owner aren't included here — only the qualifying-timeline branch below ever
        // needs them (for the fact-sheet PDF), and that's the minority of inquiries. See
        // SendFactSheetPdfAsync, which loads them itself only when it actually runs.
        var listing = await _db.Listings
            .Include(l => l.Address)
            .FirstOrDefaultAsync(l => l.Id == dto.ListingId);
        if (listing is null) return NotFound(new { message = "Listing not found" });

        _db.Inquiries.Add(new Inquiry
        {
            ListingId = dto.ListingId,
            SenderId = User.TryGetUserId(),
            SenderName = dto.SenderName,
            SenderEmail = dto.SenderEmail,
            SenderPhone = dto.SenderPhone,
            Message = dto.Message,
            FundingMethod = dto.FundingMethod,
            Timeline = dto.Timeline,
            HasAgent = dto.HasAgent,
            IdempotencyKey = string.IsNullOrEmpty(idempotencyKey) ? null : idempotencyKey
        });

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (idempotencyKey is not null && IsUniqueViolation(ex))
        {
            // Lost a race to a concurrent request carrying the exact same key (two retries of the
            // same client submission in flight together) — the other one's insert already won, so
            // from this caller's point of view the submission still succeeded exactly once.
            return NoContent();
        }

        // Best-effort, same reasoning as NotifySavedSearchesAsync: the inquiry is already
        // saved, so a failure here must never turn into an error response for it. Only sent to
        // leads who actually answered the qualifying questions with real intent — a Timeline of
        // null (the quick-message box never asks) or JustBrowsing doesn't count as "passing".
        if (dto.Timeline is PurchaseTimeline.ReadyNow or PurchaseTimeline.OneToThreeMonths or PurchaseTimeline.ThreeToSixMonths)
        {
            await SendFactSheetPdfAsync(dto.SenderEmail, dto.SenderName, listing);
        }

        return NoContent();
    }

    // Postgres SQLSTATE 23505 (unique_violation) — EF/Npgsql wrap the real error inside
    // DbUpdateException, so it has to be unwrapped to tell "duplicate key" apart from any other
    // save failure (which should still throw and surface as a 500, not a silent 204).
    private static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    // Emails the sender the fact-sheet PDF (IFactSheetBuilderService) for the listing. The lead
    // has just identified themselves via the inquiry, which is why the owner's real email/contact
    // can go on it (see ListingExtensions.ToDto's isAuthenticated redaction, which the builder
    // bypasses on purpose).
    private async Task SendFactSheetPdfAsync(string toEmail, string toName, Listing listing)
    {
        try
        {
            var pdfBytes = await _factSheetBuilder.BuildAsync(listing);

            var subject = $"Ficha técnica: {listing.Title}";
            var body =
                $"Gracias por tu interés en esta propiedad:\n\n" +
                $"{listing.Title}\n{listing.Address!.ToEmailLine()}\n{listing.Currency} {listing.Price}\n\n" +
                "Adjuntamos la ficha técnica en PDF con todas las características. Un agente se pondrá en contacto contigo pronto.";
            var fileName = $"ficha-tecnica-{listing.Id}.pdf";
            await _emailService.SendAsync(toEmail, toName, subject, body, new EmailAttachment(pdfBytes, fileName, "application/pdf"));
        }
        // Deliberately catches everything, not a filtered list: the inquiry above this call
        // already saved successfully, so nothing in here — SMTP, formatting, or an exception
        // thrown by QuestPDF/SkiaSharp while rendering a malformed downloaded photo, which isn't
        // an enumerable/predictable exception type — may ever turn into an error response for a
        // request that already succeeded.
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send fact-sheet email to {Email} for listing {ListingId}", toEmail, listing.Id);
        }
    }

    // Inquiries received on listings owned by the current user, plus — for an Admin — every
    // IsOwnerContactNotification row regardless of which listing/owner it's on (see Inquiry.
    // IsOwnerContactNotification's comment): those are the only record of a "contact the owner"
    // message, and the real owner they were emailed to has no account here to see them otherwise.
    [Authorize(Roles = "Owner,Admin")]
    [HttpGet("received")]
    public async Task<ActionResult<List<InquiryDto>>> Received()
    {
        var userId = User.GetUserId();
        var isAdmin = User.IsInRole("Admin");
        var inquiries = await _db.Inquiries
            .Include(i => i.Listing)
            .Where(i => i.Listing!.OwnerId == userId || (isAdmin && i.IsOwnerContactNotification))
            .OrderByDescending(i => i.CreatedAt)
            .ToListAsync();

        return Ok(inquiries.Select(ToDto));
    }

    [Authorize(Roles = "Owner,Admin")]
    [HttpPost("{id:guid}/read")]
    public async Task<IActionResult> MarkRead(Guid id)
    {
        var inquiry = await _db.Inquiries.Include(i => i.Listing).FirstOrDefaultAsync(i => i.Id == id);
        if (inquiry is null) return NotFound();
        var isAdmin = User.IsInRole("Admin");
        if (inquiry.Listing!.OwnerId != User.GetUserId() && !(isAdmin && inquiry.IsOwnerContactNotification))
        {
            return Forbid();
        }

        inquiry.IsRead = true;
        await _db.SaveChangesAsync();
        return NoContent();
    }

    private static InquiryDto ToDto(Inquiry i) => new()
    {
        Id = i.Id,
        ListingId = i.ListingId,
        ListingTitle = i.Listing?.Title ?? string.Empty,
        SenderName = i.SenderName,
        SenderEmail = i.SenderEmail,
        SenderPhone = i.SenderPhone,
        Message = i.Message,
        FundingMethod = i.FundingMethod?.ToString(),
        Timeline = i.Timeline?.ToString(),
        HasAgent = i.HasAgent,
        IsRead = i.IsRead,
        CreatedAt = i.CreatedAt,
        IsOwnerContactNotification = i.IsOwnerContactNotification,
        OwnerContactName = i.IsOwnerContactNotification ? i.Listing?.OwnerContactName : null,
        OwnerContactPhone = i.IsOwnerContactNotification ? i.Listing?.OwnerContactPhone : null,
        OwnerContactEmail = i.IsOwnerContactNotification ? i.Listing?.OwnerContactEmail : null
    };
}
