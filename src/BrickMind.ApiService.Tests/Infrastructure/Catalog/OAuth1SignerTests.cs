using BrickMind.ApiService.Infrastructure.Catalog;

namespace BrickMind.ApiService.Tests.Infrastructure.Catalog;

public class OAuth1SignerTests
{
    // Esempio pubblicato nella documentazione di Twitter ("Creating a signature"): i parametri del corpo
    // sono passati in query, che per la firma OAuth è equivalente.
    private static readonly OAuth1Signer.Credentials TwitterExample = new(
        "xvz1evFS4wEEPTGEFPHBog",
        "kAcSOqF21Fu85e7zjz7ZN2U4ZRhfV3WpwPAoE3Z7kBw",
        "370773112-GmHxMAgYyLbNEtIKZeRNFsMKPR9EyMZeS9weJAEb",
        "LswwdoUaIvS8ltyTt5jkRh4J50vUPVVHtR2YPi5kE");

    private static readonly Uri TwitterUri = new(
        "https://api.twitter.com/1.1/statuses/update.json?include_entities=true" +
        "&status=Hello%20Ladies%20%2B%20Gentlemen%2C%20a%20signed%20OAuth%20request%21");

    private static Dictionary<string, string> Parse(string header) =>
        header.Split(", ")
            .Select(p => p.Split('=', 2))
            .ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1].Trim('"')));

    [Test]
    public void Signature_MatchesReferenceExample()
    {
        var header = OAuth1Signer.CreateAuthorizationParameter(
            HttpMethod.Post, TwitterUri, TwitterExample, 1318622958, "kYjzVBB8Y0ZFabxSWbWovY3uYSQ2pTgmZeNu2VS4cg");

        Assert.That(Parse(header)["oauth_signature"], Is.EqualTo("hCtSmYh+iHYCEqBWrE7C7hYmtUk="));
    }

    [Test]
    public void Header_ContainsAllOAuthParameters()
    {
        var header = OAuth1Signer.CreateAuthorizationParameter(
            HttpMethod.Get, new Uri("https://api.bricklink.com/api/store/v1/items/SET/75192-1/price"), TwitterExample, 42, "abc");

        var values = Parse(header);
        Assert.Multiple(() =>
        {
            Assert.That(header, Does.StartWith("realm=\"\", "));
            Assert.That(values["oauth_consumer_key"], Is.EqualTo(TwitterExample.ConsumerKey));
            Assert.That(values["oauth_token"], Is.EqualTo(TwitterExample.TokenValue));
            Assert.That(values["oauth_signature_method"], Is.EqualTo("HMAC-SHA1"));
            Assert.That(values["oauth_timestamp"], Is.EqualTo("42"));
            Assert.That(values["oauth_nonce"], Is.EqualTo("abc"));
            Assert.That(values["oauth_version"], Is.EqualTo("1.0"));
            Assert.That(values, Does.Not.ContainKey("oauth_consumer_secret"));
        });
    }

    [Test]
    public void Signature_ChangesWithQuery()
    {
        var baseUri = "https://api.bricklink.com/api/store/v1/items/SET/75192-1/price";
        string Sign(string query) => Parse(OAuth1Signer.CreateAuthorizationParameter(
            HttpMethod.Get, new Uri(baseUri + query), TwitterExample, 42, "abc"))["oauth_signature"];

        Assert.That(Sign("?new_or_used=N"), Is.Not.EqualTo(Sign("?new_or_used=U")));
    }
}
