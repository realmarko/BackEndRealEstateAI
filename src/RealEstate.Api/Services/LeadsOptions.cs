namespace RealEstate.Api.Services;

// Who gets notified when a new Lead comes in (LeadsController) — a single business inbox, not
// tied to any existing Agent/Owner/Admin account.
public class LeadsOptions
{
    public string NotificationEmail { get; set; } = string.Empty;
}
