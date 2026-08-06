namespace FlowOS.Tests.Unit.Messenger.Infrastructure;

// Shared fake HTTP transport (#3707 DoD: "unit-testable against a faked HTTP transport, no live Meta
// call"). `Respond` is invoked per request so a test can inspect what was actually sent (URL, headers,
// body) before deciding what to hand back — the same shape as EventDetailPageTests' fakes elsewhere in
// the suite, applied here to an HttpMessageHandler instead of an application-layer client.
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
