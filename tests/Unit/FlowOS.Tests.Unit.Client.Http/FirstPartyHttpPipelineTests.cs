// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Headers;
using FlowOS.Client.Http;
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
}
