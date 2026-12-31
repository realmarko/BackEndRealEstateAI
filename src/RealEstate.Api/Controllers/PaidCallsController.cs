using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RealEstate.Api.Data;
using RealEstate.Api.Models.DTOs;
using RealEstate.Api.Services;

namespace RealEstate.Api.Controllers;

[ApiController]
[Route("api/admin/paid-calls")]
[Authorize(Roles = "Admin")]
public class PaidCallsController : ControllerBase
{
    private const int HistorySize = 200;
    // Mexico City keeps UTC-6 all year; Google resets daily quotas at Pacific midnight.
    private static readonly TimeSpan MexicoOffset = TimeSpan.FromHours(-6);
    private static readonly TimeZoneInfo Pacific = TimeZoneInfo.FindSystemTimeZoneById("America/Los_Angeles");

    private readonly ApplicationDbContext _db;
    private readonly GoogleMapsOptions _options;
    private readonly TimeProvider _clock;

    public PaidCallsController(ApplicationDbContext db, IOptions<GoogleMapsOptions> options, TimeProvider clock)
    {
        _db = db;
        _options = options.Value;
        _clock = clock;
    }

    // GET /api/admin/paid-calls?group=day|week|month — the last 30 days, 12 weeks or 12 months.
    [HttpGet]
    public async Task<ActionResult<PaidCallsDto>> Get([FromQuery] string group = "day", CancellationToken cancellationToken = default)
    {
        if (group is not ("day" or "week" or "month"))
            return BadRequest(new { message = "group must be day, week or month." });

        var now = _clock.GetUtcNow().UtcDateTime;
        var today = DateOnly.FromDateTime(now + MexicoOffset);
        var first = group switch
        {
            "day" => today.AddDays(-29),
            "week" => Monday(today).AddDays(-7 * 11),
            _ => new DateOnly(today.Year, today.Month, 1).AddMonths(-11)
        };
        var since = Utc(first);

        var rows = await (
            from call in _db.PaidApiCalls.AsNoTracking()
            where call.CreatedAt >= since
            join user in _db.Users on call.UserId equals user.Id into users
            from user in users.DefaultIfEmpty()
            orderby call.CreatedAt descending
            select new { call.CreatedAt, Email = user != null ? user.Email : null, call.Service, call.Page, call.StatusCode }
        ).ToListAsync(cancellationToken);

        string Period(DateTime utc)
        {
            var date = DateOnly.FromDateTime(utc + MexicoOffset);
            return group switch
            {
                "day" => date.ToString("yyyy-MM-dd"),
                "week" => Monday(date).ToString("yyyy-MM-dd"),
                _ => date.ToString("yyyy-MM")
            };
        }

        // Read apart from the rows above: the grouping's window need not hold the whole current month.
        var weekStart = Monday(today);
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var earliest = Utc(weekStart < monthStart ? weekStart : monthStart);
        var recent = await _db.PaidApiCalls.AsNoTracking()
            .Where(c => c.CreatedAt >= earliest)
            .Select(c => new { c.CreatedAt, c.StatusCode })
            .ToListAsync(cancellationToken);
        var totals = new[] { ("today", today), ("week", weekStart), ("month", monthStart) }.Select(range =>
        {
            var from = Utc(range.Item2);
            var mine = recent.Where(c => c.CreatedAt >= from).ToList();
            var accepted = mine.Count(c => c.StatusCode is >= 200 and < 300);
            var rejected = mine.Count(c => c.StatusCode == StatusCodes.Status429TooManyRequests);
            return new PaidTotalDto { Range = range.Item1, Accepted = accepted, Rejected = rejected, Failed = mine.Count - accepted - rejected };
        }).ToList();

        // The quota day is Pacific, whatever the grouping shows.
        var pacificMidnight = TimeZoneInfo.ConvertTimeFromUtc(now, Pacific).Date;
        var quotaStart = TimeZoneInfo.ConvertTimeToUtc(pacificMidnight, Pacific);
        var todayCalls = await _db.PaidApiCalls.AsNoTracking()
            .Where(c => c.CreatedAt >= quotaStart && c.Service.StartsWith("places_"))
            .Select(c => new { c.Service, c.StatusCode })
            .ToListAsync(cancellationToken);

        return Ok(new PaidCallsDto
        {
            DailyLimit = _options.PlacesDailyLimit,
            Totals = totals,
            // Google counts each method against its own quota; schools and nearby share one.
            Quotas = new[] { "text", "nearby" }.Select(method =>
            {
                var mine = todayCalls.Where(c => (c.Service == "places_text") == (method == "text")).ToList();
                return new PaidQuotaDto
                {
                    Method = method,
                    Accepted = mine.Count(c => c.StatusCode is >= 200 and < 300),
                    Rejected = mine.Count(c => c.StatusCode == StatusCodes.Status429TooManyRequests)
                };
            }).ToList(),
            Periods = rows.GroupBy(r => new { Period = Period(r.CreatedAt), r.Email })
                .Select(g => new PaidPeriodDto
                {
                    Period = g.Key.Period,
                    User = g.Key.Email,
                    Accepted = g.Count(r => r.StatusCode is >= 200 and < 300),
                    Rejected = g.Count(r => r.StatusCode == StatusCodes.Status429TooManyRequests),
                    Failed = g.Count(r => r.StatusCode is < 200 or >= 300 && r.StatusCode != StatusCodes.Status429TooManyRequests)
                })
                .OrderByDescending(p => p.Period).ThenByDescending(p => p.Accepted)
                .ToList(),
            Pages = rows.GroupBy(r => new { r.Page, r.Service })
                .Select(g => new PaidPageDto { Page = g.Key.Page, Service = g.Key.Service, Count = g.Count() })
                .OrderByDescending(p => p.Count)
                .ToList(),
            History = rows.Take(HistorySize)
                .Select(r => new PaidCallDto { At = DateTime.SpecifyKind(r.CreatedAt, DateTimeKind.Utc), User = r.Email, Service = r.Service, Page = r.Page, Status = r.StatusCode })
                .ToList()
        });
    }

    // Where a Mexico City day starts.
    private static DateTime Utc(DateOnly date) => DateTime.SpecifyKind(date.ToDateTime(TimeOnly.MinValue) - MexicoOffset, DateTimeKind.Utc);

    private static DateOnly Monday(DateOnly date) => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));
}
