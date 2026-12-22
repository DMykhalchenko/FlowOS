// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text;
using Microsoft.Extensions.Options;

namespace FlowOS.Tests.Unit.Client.Http;

internal sealed class TestClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;

    // Waits are recorded and not slept.
    public List<TimeSpan> Waits { get; } = [];

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        Waits.Add(dueTime);
        return base.CreateTimer(callback, state, TimeSpan.Zero, Timeout.InfiniteTimeSpan);
    }
}

internal sealed class MemoryTokenStore(FlowOS.Client.Http.FirstPartyTokens? initial) : FlowOS.Client.Http.IFirstPartyTokenStore
{
    public FlowOS.Client.Http.FirstPartyTokens? Current { get; private set; } = initial;

    public int Writes { get; private set; }

    public Task<FlowOS.Client.Http.FirstPartyTokens?> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(Current);

    public Task WriteAsync(FlowOS.Client.Http.FirstPartyTokens tokens, CancellationToken cancellationToken)
    {
        Current = tokens;
        Writes++;
        return Task.CompletedTask;
    }

    public Task ClearAsync(CancellationToken cancellationToken)
    {
        Current = null;
        return Task.CompletedTask;
    }
}

// The server, as a list of answers; every request it receives is kept.
internal sealed class ScriptedServer(params Func<HttpRequestMessage, HttpResponseMessage>[] answers) : HttpMessageHandler
{
    private int _next;

    public List<(HttpMethod Method, string Path, string? Authorization, string Body)> Seen { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        Seen.Add((request.Method, request.RequestUri!.AbsolutePath, request.Headers.Authorization?.ToString(), body));
        return answers[Math.Min(_next++, answers.Length - 1)](request);
    }

    public static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    public static HttpResponseMessage Tokens(string access, string refresh) =>
        Json(HttpStatusCode.OK, $"{{\"access_token\":\"{access}\",\"token_type\":\"Bearer\",\"expires_in\":3600,\"refresh_token\":\"{refresh}\"}}");
}

internal static class Options
{
    public static IOptions<FlowOS.Client.Http.FirstPartyHttpOptions> Default() =>
        Microsoft.Extensions.Options.Options.Create(new FlowOS.Client.Http.FirstPartyHttpOptions());
}
