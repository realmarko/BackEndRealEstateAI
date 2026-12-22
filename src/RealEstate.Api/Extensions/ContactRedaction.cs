namespace RealEstate.Api.Extensions;

// Single source of truth for the "hide real contact info from anonymous callers" rule, previously
// copied verbatim in AgentsController, OwnersController and ListingExtensions. The real value is
// never sent to an anonymous caller at all, not just hidden by the frontend's CSS blur.
public static class ContactRedaction
{
    private const string RedactedEmail = "•••••••@•••••.com";
    private const string RedactedPhone = "••• ••• ••••";

    public static string? Email(string? value, bool isAuthenticated) =>
        isAuthenticated || value is null ? value : RedactedEmail;

    public static string? Phone(string? value, bool isAuthenticated) =>
        isAuthenticated || value is null ? value : RedactedPhone;
}
