using System.Net;
using System.Text;

namespace BrickMind.ApiService.Tests.TestDoubles;

/// <summary>
/// Handler HTTP finto: restituisce risposte predefinite in base all'URL e registra le richieste ricevute.
/// Le route sono confrontate con <c>StartsWith</c> sull'URL assoluto; vince la prima registrata.
/// </summary>
public sealed class StubHttpMessageHandler : HttpMessageHandler
{
    private readonly List<(string UrlPrefix, Func<HttpRequestMessage, HttpResponseMessage> Respond)> _routes = [];

    public List<HttpRequestMessage> Requests { get; } = [];

    public StubHttpMessageHandler RespondJson(string urlPrefix, string json, HttpStatusCode status = HttpStatusCode.OK) =>
        Respond(urlPrefix, _ => new HttpResponseMessage(status)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        });

    public StubHttpMessageHandler RespondStatus(string urlPrefix, HttpStatusCode status) =>
        Respond(urlPrefix, _ => new HttpResponseMessage(status));

    public StubHttpMessageHandler Throw(string urlPrefix, Exception exception) =>
        Respond(urlPrefix, _ => throw exception);

    public StubHttpMessageHandler Respond(string urlPrefix, Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        _routes.Add((urlPrefix, respond));
        return this;
    }

    public IEnumerable<HttpRequestMessage> RequestsTo(string urlPrefix) =>
        Requests.Where(r => r.RequestUri!.AbsoluteUri.StartsWith(urlPrefix, StringComparison.Ordinal));

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        var url = request.RequestUri!.AbsoluteUri;

        foreach (var (prefix, respond) in _routes)
        {
            if (url.StartsWith(prefix, StringComparison.Ordinal))
            {
                return Task.FromResult(respond(request));
            }
        }

        throw new InvalidOperationException($"Nessuna risposta configurata per {request.Method} {url}");
    }
}
