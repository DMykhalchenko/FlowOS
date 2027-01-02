// SPDX-License-Identifier: Apache-2.0
using System.Net;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Web.Scheduling;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #14075 — the family of a class over the first-party API.
public sealed class HttpFamilyBookingClientTests
{
    private static readonly PlatformActorId Anyone = new(Guid.NewGuid());
    private static readonly Guid Slot = Guid.NewGuid();

    private static (HttpFamilyBookingClient Client, ScriptedServer Server) Build(HttpStatusCode status, string body)
    {
        var server = new ScriptedServer(_ => ScriptedServer.Json(status, body));
        return (new HttpFamilyBookingClient(new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") }), server);
    }

    [Fact]
    public async Task TheFamily_IsReadForTheClass_AndNoneIsNull()
    {
        var child = Guid.NewGuid();
        var (client, server) = Build(HttpStatusCode.OK,
            $"{{\"planName\":\"Сімейний\",\"visits\":5,\"total\":8,\"unlimited\":false,\"ownDrawsHere\":true,\"children\":[{{\"clientId\":\"{child}\",\"name\":\"Марко\",\"bookingId\":null}}],\"canBook\":true}}");

        var family = await client.GetAsync(Slot, Anyone, CancellationToken.None);

        Assert.Equal((5, true, child), (family!.Visits, family.CanBook, Assert.Single(family.Children).ClientId));
        Assert.Equal($"/api/me/classes/{Slot}/family", server.Seen.Single().Path);
        Assert.Null(await Build(HttpStatusCode.NotFound, "{\"error\":\"not_found\"}").Client.GetAsync(Slot, Anyone, CancellationToken.None));
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "{\"booked\":2}", 2)]
    [InlineData(HttpStatusCode.NotFound, "{\"error\":\"not_found\"}", 0)]
    public async Task Booking_SendsOnlyTheChildren_AndSaysHowMany(HttpStatusCode status, string body, int booked)
    {
        var child = Guid.NewGuid();
        var (client, server) = Build(status, body);

        Assert.Equal(booked, await client.BookAsync(Slot, Anyone, [child], CancellationToken.None));

        var seen = server.Seen.Single();
        Assert.Equal(HttpMethod.Post, seen.Method);
        Assert.Contains(child.ToString(), seen.Body);
        Assert.DoesNotContain(Anyone.Value.ToString(), seen.Body);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "{\"status\":\"cancelled\",\"refund_kept\":false}", CancelOutcome.Cancelled)]
    [InlineData(HttpStatusCode.OK, "{\"status\":\"cancelled\",\"refund_kept\":true}", CancelOutcome.CancelledWithoutRefund)]
    [InlineData(HttpStatusCode.Conflict, "{\"error\":\"class_started\"}", CancelOutcome.ClassStarted)]
    [InlineData(HttpStatusCode.NotFound, "{\"error\":\"not_found\"}", CancelOutcome.Failed)]
    public async Task Cancel_AnswersTheOutcome(HttpStatusCode status, string body, CancelOutcome expected)
    {
        var (client, server) = Build(status, body);
        var booking = Guid.NewGuid();

        Assert.Equal(expected, await client.CancelAsync(Slot, Anyone, booking, CancellationToken.None));

        Assert.Equal((HttpMethod.Delete, $"/api/me/classes/{Slot}/family/{booking}"), (server.Seen.Single().Method, server.Seen.Single().Path));
    }

    [Fact]
    public async Task AServerThatFails_Throws()
    {
        var (client, _) = Build(HttpStatusCode.TooManyRequests, "{\"error\":\"rate_limited\"}");

        await Assert.ThrowsAsync<FirstPartyApiException>(() => client.GetAsync(Slot, Anyone, CancellationToken.None));
        await Assert.ThrowsAsync<FirstPartyApiException>(() => client.BookAsync(Slot, Anyone, [Guid.NewGuid()], CancellationToken.None));
        await Assert.ThrowsAsync<FirstPartyApiException>(() => client.CancelAsync(Slot, Anyone, Guid.NewGuid(), CancellationToken.None));
    }
}
