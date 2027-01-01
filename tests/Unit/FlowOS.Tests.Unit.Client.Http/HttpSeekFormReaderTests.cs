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

// #14038 — the form «Шукаю» of a link over HTTP.
public sealed class HttpSeekFormReaderTests
{
    private static readonly PlatformActorId Anyone = new(Guid.NewGuid());
    private static readonly Guid Id = Guid.NewGuid();
    private static readonly SeekRequestDraft Draft = new("Hatha", SessionFormat.Group, SeekDays.Tuesday, PartsOfDay.Evening, null, null, null);

    private static (HttpSeekFormReader Reader, ScriptedServer Server) Build(HttpStatusCode status, string body)
    {
        var server = new ScriptedServer(_ => ScriptedServer.Json(status, body));
        return (new HttpSeekFormReader(new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") }), server);
    }

    [Theory]
    [InlineData(SeekTargetKind.Space, "spaces")]
    [InlineData(SeekTargetKind.Teacher, "teachers")]
    public async Task TheFormOfALink_IsReadWhole(SeekTargetKind kind, string of)
    {
        var form = new SeekFormView(kind, "lotus", "Лотос", "Поділ", "logo", [new("Hatha", "Хатха")]);
        var (reader, server) = Build(HttpStatusCode.OK, JsonSerializer.Serialize(form, FirstPartyJson.Options));

        var read = await reader.FindAsync(kind, "lotus", CancellationToken.None);

        Assert.Equal(form with { Disciplines = [] }, read! with { Disciplines = [] });
        Assert.Equal(form.Disciplines, read.Disciplines);
        Assert.Equal((HttpMethod.Get, $"/api/me/catalogue/{of}/lotus/request"), (server.Seen.Single().Method, server.Seen.Single().Path));
    }

    [Theory]
    [InlineData(SeekTargetKind.Space, "/api/me/catalogue/spaces/lotus/request")]
    [InlineData(SeekTargetKind.Teacher, "/api/me/catalogue/teachers/lotus/request")]
    [InlineData(SeekTargetKind.General, "/api/me/requests")]
    public async Task ARequest_GoesToWhoseTheLinkIs(SeekTargetKind kind, string path)
    {
        var (reader, server) = Build(HttpStatusCode.OK, $"{{\"id\":\"{Id}\"}}");

        Assert.Equal(Id, await reader.SendAsync(Anyone, kind, "lotus", Draft, CancellationToken.None));

        var seen = Assert.Single(server.Seen);
        Assert.Equal((HttpMethod.Post, path), (seen.Method, seen.Path));
        Assert.Equal(Draft, JsonSerializer.Deserialize<SeekRequestDraft>(seen.Body, FirstPartyJson.Options));
        Assert.DoesNotContain(Anyone.Value.ToString(), seen.Body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task WhatWasSent_IsReadByItsId()
    {
        var sent = new SeekRequestSent(Draft, new DateTimeOffset(2027, 1, 31, 0, 0, 0, TimeSpan.Zero));
        var (reader, server) = Build(HttpStatusCode.OK, JsonSerializer.Serialize(sent, FirstPartyJson.Options));

        Assert.Equal(sent, await reader.GetSentAsync(Anyone, SeekTargetKind.General, "", Id, CancellationToken.None));
        Assert.Equal($"/api/me/requests/{Id}", server.Seen.Single().Path);
    }

    [Fact]
    public async Task AnUnknownLink_IsNothing_AndTheFlagOffIsSaidByItsWord()
    {
        var unknown = Build(HttpStatusCode.NotFound, "{\"error\":\"not_found\"}").Reader;
        Assert.Null(await unknown.FindAsync(SeekTargetKind.Space, "nobody", CancellationToken.None));
        Assert.Null(await unknown.SendAsync(Anyone, SeekTargetKind.Space, "nobody", Draft, CancellationToken.None));

        var off = await Assert.ThrowsAsync<FirstPartyApiException>(() => Build(HttpStatusCode.NotFound, "{\"error\":\"seek_off\"}").Reader.FindAsync(SeekTargetKind.Space, "lotus", CancellationToken.None));
        Assert.Equal(SeekRequestsOff.Error, off.Error);
    }

    [Fact]
    public async Task ARefusalOfTheDomain_KeepsItsCode()
    {
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Build(HttpStatusCode.Conflict, "{\"error\":\"relationships.seek_request_limit\"}").Reader.SendAsync(Anyone, SeekTargetKind.General, "", Draft, CancellationToken.None));
        Assert.Equal("relationships.seek_request_limit", refused.Message);
    }
}
