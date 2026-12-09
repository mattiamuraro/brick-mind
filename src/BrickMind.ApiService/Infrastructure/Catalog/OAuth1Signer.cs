using System.Security.Cryptography;
using System.Text;

namespace BrickMind.ApiService.Infrastructure.Catalog;

/// <summary>
/// Firma OAuth 1.0a (HMAC-SHA1, RFC 5849) di una richiesta, nel formato richiesto dalle API di BrickLink.
/// I parametri della query entrano nella firma; il corpo non è gestito (solo richieste GET).
/// </summary>
public static class OAuth1Signer
{
    public sealed record Credentials(string ConsumerKey, string ConsumerSecret, string TokenValue, string TokenSecret);

    /// <summary>Valore dell'header <c>Authorization</c> (schema escluso).</summary>
    public static string CreateAuthorizationParameter(
        HttpMethod method,
        Uri requestUri,
        Credentials credentials,
        long timestamp,
        string nonce)
    {
        var oauth = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["oauth_consumer_key"] = credentials.ConsumerKey,
            ["oauth_nonce"] = nonce,
            ["oauth_signature_method"] = "HMAC-SHA1",
            ["oauth_timestamp"] = timestamp.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["oauth_token"] = credentials.TokenValue,
            ["oauth_version"] = "1.0"
        };

        var parameters = ParseQuery(requestUri.Query)
            .Concat(oauth.Select(p => (p.Key, p.Value)))
            .Select(p => (Key: Encode(p.Key), Value: Encode(p.Value)))
            .OrderBy(p => p.Key, StringComparer.Ordinal)
            .ThenBy(p => p.Value, StringComparer.Ordinal)
            .Select(p => $"{p.Key}={p.Value}");

        var baseUri = requestUri.GetLeftPart(UriPartial.Path);
        var signatureBase = $"{method.Method.ToUpperInvariant()}&{Encode(baseUri)}&{Encode(string.Join('&', parameters))}";
        var key = $"{Encode(credentials.ConsumerSecret)}&{Encode(credentials.TokenSecret)}";

        var signature = Convert.ToBase64String(
            HMACSHA1.HashData(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(signatureBase)));

        oauth["oauth_signature"] = signature;
        return "realm=\"\", " + string.Join(", ", oauth.Select(p => $"{p.Key}=\"{Encode(p.Value)}\""));
    }

    /// <summary>Percent-encoding RFC 3986 (lo stesso usato da OAuth).</summary>
    private static string Encode(string value) => Uri.EscapeDataString(value);

    private static IEnumerable<(string Key, string Value)> ParseQuery(string query) =>
        query.TrimStart('?')
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(pair =>
            {
                var index = pair.IndexOf('=');
                return index < 0
                    ? (Uri.UnescapeDataString(pair), string.Empty)
                    : (Uri.UnescapeDataString(pair[..index]), Uri.UnescapeDataString(pair[(index + 1)..]));
            });
}
