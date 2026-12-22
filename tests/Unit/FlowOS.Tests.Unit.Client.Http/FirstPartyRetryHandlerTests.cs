// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Headers;
using FlowOS.Client.Http;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

public sealed class FirstPartyRetryHandlerTests
{
    private static (HttpClient Client, ScriptedServer Server, TestClock Clock) Build(params Func<HttpRequestMessage, HttpResponseMessage>[] answers)
    {
        var clock = new TestClock(new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero));
        var server = new ScriptedServer(answers);
        var handler = new FirstPartyRetryHandler(Options.Default(), clock) { InnerHandler = server };
        return (new HttpClient(handler) { BaseAddress = new Uri("https://flowos.in.ua") }, server, clock);
    }

    private static HttpResponseMessage TooMany(int seconds)
    {
        var response = ScriptedServer.Json(HttpStatusCode.TooManyRequests, "{\"error\":\"rate_limited\"}");
        response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(seconds));
        return response;
    }

    [Fact]
    public async Task AGetRefusedWith429_IsRepeatedAfterTheServersWait()
    {
        var (client, server, clock) = Build(_ => TooMany(5), _ => ScriptedServer.Json(HttpStatusCode.OK, "[]"));

        var response = await client.GetAsync("/api/me/bookings");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, server.Seen.Count);
        Assert.Equal([TimeSpan.FromSeconds(5)], clock.Waits);
    }

    [Fact]
    public async Task TheWaitIsCapped_AndTheRetriesAreBounded()
    {
        var (client, server, clock) = Build(_ => TooMany(600));

        var response = await client.GetAsync("/api/me/bookings");

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.Equal(3, server.Seen.Count);
        Assert.All(clock.Waits, w => Assert.Equal(TimeSpan.FromSeconds(10), w));
    }

    [Theory]
    [InlineData("POST")]
    [InlineData("DELETE")]
    public async Task ARequestThatChangesSomething_IsNeverRepeated(string method)
    {
        var (client, server, _) = Build(_ => ScriptedServer.Json(HttpStatusCode.ServiceUnavailable, "{\"error\":\"x\"}"));

        var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), "/api/me/bookings"));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Single(server.Seen);
    }

    [Fact]
    public async Task AnAnswerThatIsNotATransientRefusal_IsNotRepeated()
    {
        var (client, server, _) = Build(_ => ScriptedServer.Json(HttpStatusCode.NotFound, "{\"error\":\"not_found\"}"));

        await client.GetAsync("/api/me/bookings");

        Assert.Single(server.Seen);
    }
}
