namespace FlowOS.Tests.Unit.Integrations.Infrastructure;

// Local copy of the fake HTTP transport pattern already used by
// tests/Unit/FlowOS.Tests.Unit.Messenger.Infrastructure/StubHttpMessageHandler.cs — not shared across
// test projects because no common test-infrastructure project exists for this pair yet.
internal sealed class StubHttpMessageHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;

    public List<HttpRequestMessage> Requests { get; } = [];

    public StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) => _respond = respond;

    public static StubHttpMessageHandler Returning(System.Net.HttpStatusCode status, string body) =>
        new(_ => new HttpResponseMessage(status) { Content = new StringContent(body) });

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return Task.FromResult(_respond(request));
    }
}
