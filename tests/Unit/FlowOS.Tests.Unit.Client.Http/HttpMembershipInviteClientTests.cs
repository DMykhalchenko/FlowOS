// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Memberships;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #14072 — joining a shared membership by its link, over HTTP.
public sealed class HttpMembershipInviteClientTests
{
    private const string Code = "Ab3_efgh-j0123456789AB";
    private static readonly PlatformActorId Anyone = new(Guid.NewGuid());

    private static (HttpMembershipInviteClient Client, ScriptedServer Server) Build(HttpStatusCode status, string body)
    {
        var server = new ScriptedServer(_ => ScriptedServer.Json(status, body));
        return (new HttpMembershipInviteClient(new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") }), server);
    }

    [Fact]
    public async Task TheInvitation_IsReadBackAsTheServerWroteIt_AndIsAcceptedByItsOwnAddress()
    {
        var sent = new MembershipInviteSheet(
            MembershipInviteState.Offer, "Олена", "Простір Дихання", "Сімейний", 6, 8, false, PlanScope.Group | PlanScope.Online, new DateTimeOffset(2027, 5, 26, 20, 59, 59, TimeSpan.Zero));
        var (client, server) = Build(HttpStatusCode.OK, JsonSerializer.Serialize(sent, FirstPartyJson.Options));

        Assert.Equal(sent, await client.ReadAsync(Code, Anyone, CancellationToken.None));
        Assert.Equal(sent, await client.AcceptAsync(Code, Anyone, CancellationToken.None));

        Assert.Equal(["/api/me/m/" + Code, "/api/me/m/" + Code + "/joining"], server.Seen.Select(s => s.Path));
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "not_found", MembershipInviteState.Unknown)]
    [InlineData(HttpStatusCode.TooManyRequests, GiftLookupsSpent.Error, MembershipInviteState.TooMany)]
    public async Task ARefusalTheScreenHasAStateFor_IsThatState(HttpStatusCode status, string error, MembershipInviteState state) =>
        Assert.Equal(state, (await Build(status, $"{{\"error\":\"{error}\"}}").Client.ReadAsync(Code, Anyone, CancellationToken.None)).State);

    // The person's general limit is not «too many links»: it passes in a minute, and the screen offers to try again.
    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, "rate_limited")]
    [InlineData(HttpStatusCode.Conflict, "membership.invite_unavailable")]
    public async Task AnyOtherRefusal_Throws_WithoutNamingTheCode(HttpStatusCode status, string error)
    {
        var thrown = await Assert.ThrowsAsync<FirstPartyApiException>(() => Build(status, $"{{\"error\":\"{error}\"}}").Client.AcceptAsync(Code, Anyone, CancellationToken.None));

        Assert.Equal(error, thrown.Error);
        Assert.DoesNotContain(Code, thrown.ToString());
    }
}
