// SPDX-License-Identifier: Apache-2.0
using System.Net;
using FlowOS.Client.Http;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

public sealed class FirstPartyTokenHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);

    private static (HttpClient Client, MemoryTokenStore Store, ScriptedServer Server) Build(FirstPartyTokens? tokens, params Func<HttpRequestMessage, HttpResponseMessage>[] answers)
    {
        var store = new MemoryTokenStore(tokens);
        var server = new ScriptedServer(answers);
        var handler = new FirstPartyTokenHandler(store, Options.Default(), new TestClock(Now)) { InnerHandler = server };
        return (new HttpClient(handler) { BaseAddress = new Uri("https://flowos.in.ua") }, store, server);
    }

    private static FirstPartyTokens Fresh(string access = "fos_ft_a", string refresh = "fos_fr_a") => new(access, refresh, Now.AddMinutes(30));

    [Fact]
    public async Task PutsTheAccessTokenOnTheRequest()
    {
        var (client, _, server) = Build(Fresh(), _ => ScriptedServer.Json(HttpStatusCode.OK, "[]"));

        await client.GetAsync("/api/me/bookings");

        Assert.Equal("Bearer fos_ft_a", server.Seen.Single().Authorization);
    }

    [Fact]
    public async Task WithNoTokens_IsSignedOutAndSendsNothing()
    {
        var (client, _, server) = Build(null, _ => ScriptedServer.Json(HttpStatusCode.OK, "[]"));

        await Assert.ThrowsAsync<FirstPartySignedOutException>(() => client.GetAsync("/api/me"));

        Assert.Empty(server.Seen);
    }

    [Fact]
    public async Task AnExpiredAccessToken_IsRefreshedBeforeTheRequest()
    {
        var (client, store, server) = Build(
            new FirstPartyTokens("fos_ft_old", "fos_fr_old", Now.AddMinutes(-1)),
            _ => ScriptedServer.Tokens("fos_ft_new", "fos_fr_new"),
            _ => ScriptedServer.Json(HttpStatusCode.OK, "[]"));

        await client.GetAsync("/api/me/bookings");

        Assert.Equal("/connect/token", server.Seen[0].Path);
        Assert.Contains("refresh_token=fos_fr_old", server.Seen[0].Body);
        Assert.Equal("Bearer fos_ft_new", server.Seen[1].Authorization);
        Assert.Equal("fos_fr_new", store.Current!.RefreshToken);
    }

    [Fact]
    public async Task A401_RefreshesOnceAndRepeatsTheRequestWithItsBody()
    {
        var (client, store, server) = Build(
            Fresh(),
            _ => ScriptedServer.Json(HttpStatusCode.Unauthorized, "{\"error\":\"invalid_token\"}"),
            _ => ScriptedServer.Tokens("fos_ft_new", "fos_fr_new"),
            _ => ScriptedServer.Json(HttpStatusCode.Created, "{\"status\":\"booked\"}"));

        var response = await client.PostAsync("/api/me/bookings", new StringContent("{\"slot_id\":\"x\"}", System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(["/api/me/bookings", "/connect/token", "/api/me/bookings"], server.Seen.Select(s => s.Path));
        Assert.Equal("{\"slot_id\":\"x\"}", server.Seen[2].Body);
        Assert.Equal("Bearer fos_ft_new", server.Seen[2].Authorization);
        Assert.Equal(1, store.Writes);
    }

    [Fact]
    public async Task ARefusedRefreshToken_ClearsTheStoreAndSignsOut()
    {
        var (client, store, _) = Build(
            Fresh(),
            _ => ScriptedServer.Json(HttpStatusCode.Unauthorized, "{\"error\":\"invalid_token\"}"),
            _ => ScriptedServer.Json(HttpStatusCode.BadRequest, "{\"error\":\"invalid_grant\"}"));

        await Assert.ThrowsAsync<FirstPartySignedOutException>(() => client.GetAsync("/api/me"));

        Assert.Null(store.Current);
    }

    [Fact]
    public async Task TwoRequestsThatBothMeetA401_SpendTheRefreshTokenOnce()
    {
        var spent = 0;
        var arrived = 0;
        var bothArrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var store = new MemoryTokenStore(Fresh());
        var server = new GatedServer(async request =>
        {
            if (request.RequestUri!.AbsolutePath == "/connect/token")
                return Interlocked.Increment(ref spent) == 1 ? ScriptedServer.Tokens("fos_ft_new", "fos_fr_new") : ScriptedServer.Json(HttpStatusCode.BadRequest, "{\"error\":\"invalid_grant\"}");

            if (request.Headers.Authorization!.Parameter == "fos_ft_new")
                return ScriptedServer.Json(HttpStatusCode.OK, "[]");

            // Both requests are refused with the old token before either may refresh: the race the gate exists for.
            if (Interlocked.Increment(ref arrived) == 2)
                bothArrived.SetResult();
            await bothArrived.Task;
            return ScriptedServer.Json(HttpStatusCode.Unauthorized, "{\"error\":\"invalid_token\"}");
        });
        var client = new HttpClient(new FirstPartyTokenHandler(store, Options.Default(), new TestClock(Now)) { InnerHandler = server }) { BaseAddress = new Uri("https://flowos.in.ua") };

        var both = await Task.WhenAll(client.GetAsync("/api/me/bookings"), client.GetAsync("/api/me/devices"));

        Assert.All(both, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal(1, spent);
        Assert.NotNull(store.Current);
    }

    private sealed class GatedServer(Func<HttpRequestMessage, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Yield();
            return await answer(request);
        }
    }
}
