using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RealEstate.Api.Extensions;

namespace RealEstate.Api.Tests.Extensions;

public class ProxyAndRedactionTests
{
    private const string Ranges = """
        {"prefixes":[{"ip_prefix":"130.176.0.0/16","service":"CLOUDFRONT_ORIGIN_FACING"},
                     {"ip_prefix":"9.9.9.0/24","service":"EC2"}],
         "ipv6_prefixes":[]}
        """;

    private static async Task<string> ResolveClientIp(string forwardedFor)
    {
        var middleware = new ForwardedHeadersMiddleware(
            _ => Task.CompletedTask,
            NullLoggerFactory.Instance,
            Options.Create(CloudFrontForwardedHeaders.Options(CloudFrontForwardedHeaders.ParseRanges(Ranges))));
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Loopback;
        context.Request.Headers["X-Forwarded-For"] = forwardedFor;

        await middleware.Invoke(context);
        return context.Connection.RemoteIpAddress!.ToString();
    }

    [Theory]
    // Through CloudFront: the visitor, not the edge, and not whatever they put in the header.
    [InlineData("203.0.113.7, 130.176.1.1", "203.0.113.7")]
    [InlineData("1.2.3.4, 203.0.113.7, 130.176.1.1", "203.0.113.7")]
    // Straight to the origin with a forged header: nginx's own entry is the one believed.
    [InlineData("1.2.3.4, 203.0.113.7", "203.0.113.7")]
    [InlineData("1.2.3.4, 9.9.9.9", "9.9.9.9")]
    public async Task ClientIpComesOnlyFromTrustedHops(string forwardedFor, string expected) =>
        Assert.Equal(expected, await ResolveClientIp(forwardedFor));

    [Fact]
    public void RedactsResetLinkSecrets()
    {
        Assert.Equal(
            "/restablecer?email=[redactado]&token=[redactado] falló",
            SecretRedaction.Redact("/restablecer?email=a%40b.com&token=abc123 falló"));
        Assert.Equal("/listings?page=2", SecretRedaction.Redact("/listings?page=2"));
    }
}
