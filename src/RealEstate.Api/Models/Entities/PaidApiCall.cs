namespace RealEstate.Api.Models.Entities;

// One request the server sent to a billed API. Never holds the URL: some carry the API key.
public class PaidApiCall
{
    public long Id { get; set; }
    public DateTime CreatedAt { get; set; }
    // Null for anonymous visitors and background jobs.
    public Guid? UserId { get; set; }
    public string Service { get; set; } = string.Empty;
    // The site page that caused it, or the API path when the site didn't say.
    public string Page { get; set; } = string.Empty;
    // The API's HTTP status; 0 when no answer came back.
    public int StatusCode { get; set; }
}
