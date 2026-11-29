using System.Net.Mail;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using RealEstate.Api.Data;
using RealEstate.Api.Models.DTOs;
using RealEstate.Api.Models.Entities;
using RealEstate.Api.Services;

namespace RealEstate.Api.Controllers;

// Anonymous lead capture for people outside the system entirely — unlike Agents/Owners/
// Listings' own Contact endpoints (which email an EXISTING agent/owner about an existing
// listing), there's no existing record here to attach to, so the submission itself is
// persisted (see Lead's own doc comment) and a best-effort notification email goes to the
// business inbox (LeadsOptions.NotificationEmail), not to the submitter.
[ApiController]
[Route("api/leads")]
public class LeadsController : ControllerBase
{
    private readonly ApplicationDbContext _db;
    private readonly IEmailService _emailService;
    private readonly LeadsOptions _options;
    private readonly ILogger<LeadsController> _logger;

    public LeadsController(
        ApplicationDbContext db,
        IEmailService emailService,
        IOptions<LeadsOptions> options,
        ILogger<LeadsController> logger)
    {
        _db = db;
        _emailService = emailService;
        _options = options.Value;
        _logger = logger;
    }

    // POST /api/leads/sellers — the "Vende tu terreno a cadenas comerciales" landing page's form.
    [HttpPost("sellers")]
    [EnableRateLimiting("contact")]
    public async Task<IActionResult> CreateSellerLead(SellerLeadCreateDto dto)
    {
        var lead = new Lead
        {
            Name = dto.Name.Trim(),
            Phone = dto.Phone.Trim(),
            Email = string.IsNullOrWhiteSpace(dto.Email) ? null : dto.Email.Trim(),
            Location = dto.Location.Trim(),
            LotSizeSqm = dto.LotSizeSqm,
            AskingPrice = dto.AskingPrice,
            Notes = string.IsNullOrWhiteSpace(dto.Notes) ? null : dto.Notes.Trim()
        };
        _db.Leads.Add(lead);
        await _db.SaveChangesAsync();

        if (!string.IsNullOrWhiteSpace(_options.NotificationEmail))
        {
            var subject = $"Nuevo terreno disponible: {StripControlCharacters(lead.Name)}";
            var body =
                $"Nuevo lead de vendedor de terreno en Espacial.com.mx.\n\n" +
                $"Nombre: {lead.Name}\n" +
                $"Teléfono: {lead.Phone}\n" +
                $"Email: {lead.Email ?? "(no proporcionado)"}\n" +
                $"Ubicación: {lead.Location}\n" +
                $"Tamaño del terreno (m²): {(lead.LotSizeSqm.HasValue ? lead.LotSizeSqm.Value.ToString("N0") : "No sabe")}\n" +
                $"Precio esperado: {(lead.AskingPrice.HasValue ? lead.AskingPrice.Value.ToString("N0") : "No sabe")}\n" +
                (string.IsNullOrWhiteSpace(lead.Notes) ? "" : $"\nNotas:\n{lead.Notes}");

            try
            {
                await _emailService.SendAsync(_options.NotificationEmail, "Espacial.com.mx", subject, body);
            }
            catch (Exception ex) when (ex is SmtpException or FormatException or ArgumentException or InvalidOperationException)
            {
                // Same reasoning as ListingsController.ContactOwner: the Lead row above is the
                // real record of this submission — a failed notification email never loses it,
                // just delays whoever would have acted on the email.
                _logger.LogError(ex, "Failed to send lead notification email for lead {LeadId}", lead.Id);
            }
        }

        return NoContent();
    }

    private static string StripControlCharacters(string value) =>
        new(value.Where(c => !char.IsControl(c)).ToArray());
}
