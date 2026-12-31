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

// #13905 — «Мої абонементи» over HTTP.
public sealed class HttpStudentMembershipsClientTests
{
    private static readonly PlatformActorId Anyone = new(Guid.NewGuid());
    private static readonly Guid Id = Guid.NewGuid();
    private static readonly DateTimeOffset Day = new(2027, 1, 4, 0, 0, 0, TimeSpan.Zero);

    private static (HttpStudentMembershipsClient Client, ScriptedServer Server) Build(HttpStatusCode status, string body = "")
    {
        var server = new ScriptedServer(_ => ScriptedServer.Json(status, body));
        return (new HttpStudentMembershipsClient(new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") }), server);
    }

    private static string Sent<T>(T value) => JsonSerializer.Serialize(value, FirstPartyJson.Options);

    [Fact]
    public async Task TheList_IsReadBackWhole()
    {
        var row = new StudentMembershipView(Id, Guid.NewGuid(), "Лотос", "Сімейний", 5, 8, false, "Active", Day, Day.AddDays(30), true, true, false, false, false, false, "lotus",
            PlanScope.Group | PlanScope.Online, Guid.NewGuid(), Guid.NewGuid(), IsShared: true, IsOwner: false);
        var (client, server) = Build(HttpStatusCode.OK, Sent(new[] { row }));

        Assert.Equal(row, Assert.Single(await client.GetMineAsync(Anyone, CancellationToken.None)));
        Assert.Equal((HttpMethod.Get, "/api/me/memberships"), (server.Seen.Single().Method, server.Seen.Single().Path));
    }

    [Fact]
    public async Task TheDetail_IsReadBackWithItsPeople()
    {
        var people = new SharedMembershipView(true, 4, string.Empty, [new(Guid.NewGuid(), "Марко", true, false, 2, new(Day, "Йога"))], true, true);
        var detail = new StudentMembershipDetail([new(Day, "Хатха")], new(Day, 240000), people);
        var (client, server) = Build(HttpStatusCode.OK, Sent(detail));

        var read = await client.GetDetailAsync(Anyone, Id, CancellationToken.None);

        Assert.Equal(Sent(detail), Sent(read));
        Assert.True(read.Shared!.TakesInvites);
        Assert.Equal($"/api/me/memberships/{Id}", server.Seen.Single().Path);
    }

    [Fact]
    public async Task TheActions_NameTheMembership_AndOnlyWhatTheyChange()
    {
        var member = Guid.NewGuid();
        var (inviting, invited) = Build(HttpStatusCode.OK, "{\"code\":\"Q7KD92PX\"}");
        Assert.Equal("Q7KD92PX", await inviting.CreateInviteAsync(Anyone, Id, CancellationToken.None));
        Assert.Equal((HttpMethod.Post, $"/api/me/memberships/{Id}/invites"), (invited.Seen.Single().Method, invited.Seen.Single().Path));

        var (client, server) = Build(HttpStatusCode.NoContent);
        await client.AddChildAsync(Anyone, Id, "Марко", CancellationToken.None);
        await client.RemoveMemberAsync(Anyone, Id, member, CancellationToken.None);
        await client.RemoveMemberAsync(Anyone, Id, null, CancellationToken.None);

        Assert.Equal(
            [(HttpMethod.Post, $"/api/me/memberships/{Id}/children"), (HttpMethod.Delete, $"/api/me/memberships/{Id}/members/{member}"), (HttpMethod.Post, $"/api/me/memberships/{Id}/leave")],
            server.Seen.Select(s => (s.Method, s.Path)));
        Assert.Equal("Марко", JsonElement.Parse(server.Seen[0].Body!).GetProperty("name").GetString());
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "not_found")]
    [InlineData(HttpStatusCode.Conflict, "membership.members_full")]
    public async Task ARefusal_Throws(HttpStatusCode status, string word)
    {
        var error = await Assert.ThrowsAsync<FirstPartyApiException>(() => Build(status, $"{{\"error\":\"{word}\"}}").Client.CreateInviteAsync(Anyone, Id, CancellationToken.None));

        Assert.Equal((status, word), (error.Status, error.Error));
    }
}
