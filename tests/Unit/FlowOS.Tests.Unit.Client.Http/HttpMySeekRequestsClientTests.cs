// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Relationships;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #13932 — «Мої запити» over HTTP.
public sealed class HttpMySeekRequestsClientTests
{
    private static readonly PlatformActorId Anyone = new(Guid.NewGuid());
    private static readonly Guid Id = Guid.NewGuid();
    private static readonly DateTimeOffset Day = new(2027, 1, 4, 0, 0, 0, TimeSpan.Zero);
    private static readonly SeekRequestDraft Draft = new("Hatha", SessionFormat.Group, SeekDays.Tuesday | SeekDays.Thursday, PartsOfDay.Evening, SeekLevel.Beginner, "kyiv", "podil");

    private static (HttpMySeekRequestsClient Client, ScriptedServer Server) Build(HttpStatusCode status, string body = "")
    {
        var server = new ScriptedServer(_ => ScriptedServer.Json(status, body));
        return (new HttpMySeekRequestsClient(new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") }), server);
    }

    [Fact]
    public async Task TheList_IsReadBackWhole()
    {
        MySeekRequestRow[] rows =
        [
            new(Id, "Хатха", SessionFormat.Group, SeekDays.Tuesday | SeekDays.Thursday, PartsOfDay.Evening, null, "Поділ", SeekLevel.Beginner, null, MySeekRequestState.Live, Day, null, true),
            new(Guid.NewGuid(), null, SessionFormat.Online, SeekDays.Saturday, PartsOfDay.None, new TimeOnly(10, 0), null, null, "Марія Б.", MySeekRequestState.Faded, Day, Day, ToSpace: "Лотос"),
        ];
        var (client, server) = Build(HttpStatusCode.OK, JsonSerializer.Serialize(rows, FirstPartyJson.Options));

        Assert.Equal(rows, await client.GetAsync(Anyone, CancellationToken.None));
        Assert.Equal((HttpMethod.Get, "/api/me/requests"), (server.Seen.Single().Method, server.Seen.Single().Path));
    }

    [Fact]
    public async Task ARequest_IsSentWhole_AndItsIdReadBack()
    {
        var (client, server) = Build(HttpStatusCode.OK, $"{{\"id\":\"{Id}\"}}");

        Assert.Equal(Id, await client.SendAsync(Anyone, Draft, CancellationToken.None));

        var seen = Assert.Single(server.Seen);
        Assert.Equal((HttpMethod.Post, "/api/me/requests"), (seen.Method, seen.Path));
        Assert.Equal(Draft, JsonSerializer.Deserialize<SeekRequestDraft>(seen.Body, FirstPartyJson.Options));
        Assert.DoesNotContain(Anyone.Value.ToString(), seen.Body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RenewingAndWithdrawing_NameTheRequest()
    {
        var (client, server) = Build(HttpStatusCode.NoContent);

        await client.RenewAsync(Anyone, Id, CancellationToken.None);
        await client.WithdrawAsync(Anyone, Id, CancellationToken.None);

        Assert.Equal([(HttpMethod.Post, $"/api/me/requests/{Id}/renew"), (HttpMethod.Post, $"/api/me/requests/{Id}/withdraw")], server.Seen.Select(s => (s.Method, s.Path)));
    }

    // The form says the reason of the domain in words, so its codes arrive as the web's handler throws them.
    [Theory]
    [InlineData("relationships.seek_when_required")]
    [InlineData("relationships.seek_when_ambiguous")]
    [InlineData("relationships.seek_city_unknown")]
    [InlineData("relationships.seek_district_not_in_city")]
    [InlineData("relationships.interest_discipline_unknown")]
    [InlineData("relationships.seek_request_limit")]
    [InlineData("relationships.too_many_open_requests")]
    [InlineData("relationships.interest_request_unavailable")]
    [InlineData("relationships.interest_request_not_open")]
    [InlineData("relationships.interest_request_not_renewable")]
    public async Task ARefusalOfTheDomain_KeepsItsCode(string code)
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Build(HttpStatusCode.Conflict, $"{{\"error\":\"{code}\"}}").Client.SendAsync(Anyone, Draft, CancellationToken.None));

        Assert.Equal(code, error.Message);
    }

    [Fact]
    public async Task TheFlagOff_IsSaidByItsWord()
    {
        var error = await Assert.ThrowsAsync<FirstPartyApiException>(() => Build(HttpStatusCode.NotFound, "{\"error\":\"seek_off\"}").Client.GetAsync(Anyone, CancellationToken.None));

        Assert.Equal(SeekRequestsOff.Error, error.Error);
    }
}
