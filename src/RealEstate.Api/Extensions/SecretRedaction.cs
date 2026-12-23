using System.Text.RegularExpressions;

namespace RealEstate.Api.Extensions;

// The password-reset link carries an email and a token in its query string; neither belongs in
// error_logs or page_views. The frontend strips them too, but a cached older build still sends them.
public static partial class SecretRedaction
{
    [GeneratedRegex("""([?&](?:email|token)=)[^&\s"]*""", RegexOptions.IgnoreCase)]
    private static partial Regex Secrets();

    public static string Redact(string value) => Secrets().Replace(value, "$1[redactado]");
}
