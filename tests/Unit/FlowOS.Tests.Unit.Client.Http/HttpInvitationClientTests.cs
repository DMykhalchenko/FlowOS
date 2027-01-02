// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Web.Account;
using FlowOS.Web.FirstParty;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #14077 — accepting an invitation by its link, over HTTP.
public sealed class HttpInvitationClientTests
{
    private const string Token = "invitation-invitationx";
    private static readonly PlatformActorId Anyone = new(Guid.NewGuid());

    private static (HttpInvitationClient Client, ScriptedServer Server) Build(HttpStatusCode status, string body)
    {
        var server = new ScriptedServer(_ => ScriptedServer.Json(status, body));
        return (new HttpInvitationClient(new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") }), server);
    }

    [Fact]
    public async Task TheInvitation_IsReadBackAsTheServerWroteIt_AndIsAcceptedByItsOwnAddress()
    {
        var sent = new InvitationLanding(InvitationKind.Teacher, InvitationState.Accepted, "Олена", "Марія", new DateTimeOffset(2027, 5, 26, 9, 0, 0, TimeSpan.Zero), ByThisPress: true);
        var (client, server) = Build(HttpStatusCode.OK, JsonSerializer.Serialize(sent, FirstPartyJson.Options));

        Assert.Equal(sent, await client.ReadAsync(Token, CancellationToken.None));
        Assert.Equal(sent, await client.AcceptAsync(Token, Anyone, CancellationToken.None));

        Assert.Equal(["/api/me/invite/" + Token, "/api/me/invite/" + Token + "/acceptance"], server.Seen.Select(s => s.Path));
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "not_found", InvitationState.Unknown)]
    [InlineData(HttpStatusCode.TooManyRequests, InvitationLookupsSpent.Error, InvitationState.TooMany)]
    public async Task ARefusalTheScreenHasAStateFor_IsThatState(HttpStatusCode status, string error, InvitationState state) =>
        Assert.Equal(state, (await Build(status, $"{{\"error\":\"{error}\"}}").Client.ReadAsync(Token, CancellationToken.None)).State);

    [Fact]
    public async Task ARefusalOfTheDomain_IsThrownAsItsCode()
    {
        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Build(HttpStatusCode.Conflict, "{\"error\":\"relationships.self_edge_forbidden\"}").Client.AcceptAsync(Token, Anyone, CancellationToken.None));

        Assert.Equal("relationships.self_edge_forbidden", thrown.Message);
    }

    // The person's general limit is not «too many invitations»: it passes in a minute, and the screen offers to try again.
    [Fact]
    public async Task TheGeneralLimit_Throws_WithoutNamingTheToken()
    {
        var thrown = await Assert.ThrowsAsync<FirstPartyApiException>(() => Build(HttpStatusCode.TooManyRequests, "{\"error\":\"rate_limited\"}").Client.ReadAsync(Token, CancellationToken.None));

        Assert.DoesNotContain(Token, thrown.ToString());
    }
}
