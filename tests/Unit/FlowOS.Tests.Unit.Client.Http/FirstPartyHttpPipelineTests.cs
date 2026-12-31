// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Headers;
using FlowOS.ClientHttp;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

public sealed class FirstPartyHttpPipelineTests
{
    [Fact]
    public async Task ARepeatedGetCarriesTheTokenAndTheClientIsAimedAtTheServer()
    {
        var now = new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
        var store = new MemoryTokenStore(new FirstPartyTokens("fos_ft_a", "fos_fr_a", now.AddMinutes(30)));
        var limited = ScriptedServer.Json(HttpStatusCode.TooManyRequests, "{\"error\":\"rate_limited\"}");
        limited.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(1));
        var server = new ScriptedServer(_ => limited, _ => ScriptedServer.Json(HttpStatusCode.OK, "[]"));
        var client = FirstPartyHttpPipeline.Create(store, new FirstPartyHttpOptions { BaseAddress = new Uri("https://example.test") }, new TestClock(now), server);

        var response = await client.GetAsync("/api/me/bookings");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new Uri("https://example.test"), client.BaseAddress);
        Assert.All(server.Seen, s => Assert.Equal("Bearer fos_ft_a", s.Authorization));
        Assert.Equal(2, server.Seen.Count);
    }

    // #13949 — the screens ignore a cancellation, so a timeout that came as one left them blank.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARequestThatIsNotAnsweredInTime_IsAFailedConnection(bool bodyStops)
    {
        var client = Silent(bodyStops, TimeSpan.FromMilliseconds(50));

        var failed = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync("/api/me/bookings"));

        Assert.IsType<TimeoutException>(failed.InnerException);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ACancellationOfTheCaller_StaysACancellation(bool bodyStops)
    {
        using var left = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        var client = Silent(bodyStops, TimeSpan.FromMinutes(5));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetAsync("/api/me/bookings", left.Token));
    }

    private static HttpClient Silent(bool bodyStops, TimeSpan timeout)
    {
        var now = new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
        var store = new MemoryTokenStore(new FirstPartyTokens("fos_ft_a", "fos_fr_a", now.AddMinutes(30)));
        return FirstPartyHttpPipeline.Create(store, new FirstPartyHttpOptions { Timeout = timeout }, new TestClock(now), new SilentServer(bodyStops));
    }

    // Takes the request and never answers, or answers and stops before the body.
    private sealed class SilentServer(bool bodyStops) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (bodyStops)
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StoppedBody() };
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            throw new InvalidOperationException("The wait has no end of its own.");
        }
    }

    private sealed class StoppedBody : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => Task.Delay(Timeout.InfiniteTimeSpan);

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken cancellationToken) =>
            Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }
    }
}
