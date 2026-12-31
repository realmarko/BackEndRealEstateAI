namespace RealEstate.Api.Models.DTOs;

public class PaidCallsDto
{
    public int DailyLimit { get; set; }
    // Today, this week (from Monday) and this month, in Mexico City time, whatever the grouping.
    public List<PaidTotalDto> Totals { get; set; } = new();
    public List<PaidQuotaDto> Quotas { get; set; } = new();
    public List<PaidPeriodDto> Periods { get; set; } = new();
    public List<PaidPageDto> Pages { get; set; } = new();
    public List<PaidCallDto> History { get; set; } = new();
}

public class PaidTotalDto
{
    public string Range { get; set; } = string.Empty;
    public int Accepted { get; set; }
    public int Rejected { get; set; }
    public int Failed { get; set; }
}

public class PaidQuotaDto
{
    public string Method { get; set; } = string.Empty;
    public int Accepted { get; set; }
    public int Rejected { get; set; }
}

public class PaidPeriodDto
{
    public string Period { get; set; } = string.Empty;
    public string? User { get; set; }
    public int Accepted { get; set; }
    public int Rejected { get; set; }
    public int Failed { get; set; }
}

public class PaidPageDto
{
    public string Page { get; set; } = string.Empty;
    public string Service { get; set; } = string.Empty;
    public int Count { get; set; }
}

public class PaidCallDto
{
    public DateTime At { get; set; }
    public string? User { get; set; }
    public string Service { get; set; } = string.Empty;
    public string Page { get; set; } = string.Empty;
    public int Status { get; set; }
}
