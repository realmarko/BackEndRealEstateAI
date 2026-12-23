using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.HttpOverrides;

namespace RealEstate.Api.Extensions;

// Requests arrive as client -> CloudFront -> nginx on this instance -> Kestrel, so without this
// every visitor looks like 127.0.0.1 and shares one rate-limit bucket. The origin is also
// reachable directly, so X-Forwarded-For is only believed hop by hop: the first from nginx
// (loopback, trusted by default), the second only when nginx saw a CloudFront address.
public static class CloudFrontForwardedHeaders
{
    private const string RangesUrl = "https://ip-ranges.amazonaws.com/ip-ranges.json";

    public static ForwardedHeadersOptions Options(IEnumerable<System.Net.IPNetwork> cloudFrontRanges)
    {
        var options = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor, ForwardLimit = 2 };
        foreach (var range in cloudFrontRanges) options.KnownIPNetworks.Add(range);
        return options;
    }

    public static IEnumerable<System.Net.IPNetwork> ParseRanges(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        return Read(root, "prefixes", "ip_prefix").Concat(Read(root, "ipv6_prefixes", "ipv6_prefix")).ToList();

        static IEnumerable<System.Net.IPNetwork> Read(JsonElement root, string list, string field) =>
            root.GetProperty(list).EnumerateArray()
                .Where(p => p.GetProperty("service").GetString() == "CLOUDFRONT_ORIGIN_FACING")
                .Select(p => System.Net.IPNetwork.Parse(p.GetProperty(field).GetString()!));
    }

    // AWS publishes the ranges and changes them now and then, hence reading them at startup. If
    // that fails the app still runs: limits then apply per CloudFront edge instead of per visitor.
    public static async Task<IEnumerable<System.Net.IPNetwork>> LoadRangesAsync(ILogger logger)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
            return ParseRanges(await http.GetStringAsync(RangesUrl));
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not load CloudFront ranges; rate limits will group visitors by edge server");
            return [];
        }
    }
}
