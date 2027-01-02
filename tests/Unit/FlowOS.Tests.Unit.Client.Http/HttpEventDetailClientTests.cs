// SPDX-License-Identifier: Apache-2.0
using System.Net;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

public sealed class HttpEventDetailClientTests
{
    private static readonly PlatformActorId Anyone = new(Guid.NewGuid());

    private static (HttpEventDetailClient Client, ScriptedServer Server) Build(HttpStatusCode status, string body)
    {
        var server = new ScriptedServer(_ => ScriptedServer.Json(status, body));
        return (new HttpEventDetailClient(new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") }), server);
    }

    [Theory]
    [InlineData(HttpStatusCode.Created, "{\"status\":\"booked\",\"payment_due\":false}", RegisterOutcome.Booked)]
    [InlineData(HttpStatusCode.Created, "{\"status\":\"booked\",\"payment_due\":true}", RegisterOutcome.BookedPaymentDue)]
    [InlineData(HttpStatusCode.Accepted, "{\"status\":\"waitlisted\"}", RegisterOutcome.Waitlisted)]
    [InlineData(HttpStatusCode.NotFound, "{\"error\":\"not_found\"}", RegisterOutcome.NotFound)]
    [InlineData(HttpStatusCode.Conflict, "{\"error\":\"booking_not_open\"}", RegisterOutcome.BookingNotOpen)]
    [InlineData(HttpStatusCode.BadRequest, "{\"error\":\"booking_failed\"}", RegisterOutcome.Failed)]
    public async Task Register_AnswersTheOutcomeTheServerImplementationWould(HttpStatusCode status, string body, RegisterOutcome expected)
    {
        var (client, server) = Build(status, body);
        var slot = Guid.NewGuid();

        var outcome = await client.RegisterAsync(slot, Anyone, BookingPayTiming.PayNow, CancellationToken.None);

        Assert.Equal(expected, outcome);
        var seen = server.Seen.Single();
        Assert.Equal(HttpMethod.Post, seen.Method);
        Assert.Equal("/api/me/bookings", seen.Path);
        Assert.Contains(slot.ToString(), seen.Body);
        Assert.DoesNotContain(Anyone.Value.ToString(), seen.Body);
    }

    // #14075 — only the choice of a hybrid class is sent.
    [Theory]
    [InlineData(AttendanceMode.Online, "\"attendance\":\"Online\"")]
    [InlineData(AttendanceMode.InPerson, "\"attendance\":\"InPerson\"")]
    [InlineData(null, null)]
    public async Task Register_SendsTheChoiceOfTheHallOrOnline(AttendanceMode? mode, string? sent)
    {
        var (client, server) = Build(HttpStatusCode.Created, "{\"status\":\"booked\",\"payment_due\":false}");

        await client.RegisterAsync(Guid.NewGuid(), Anyone, BookingPayTiming.PayAfter, mode, CancellationToken.None);

        var body = server.Seen.Single().Body;
        if (sent is null)
            Assert.DoesNotContain("attendance", body);
        else
            Assert.Contains(sent, body);
    }

    [Fact]
    public async Task Register_WhenTheServerFails_ThrowsTheStatusAndTheWord()
    {
        var (client, _) = Build(HttpStatusCode.TooManyRequests, "{\"error\":\"rate_limited\"}");

        var error = await Assert.ThrowsAsync<FirstPartyApiException>(() => client.RegisterAsync(Guid.NewGuid(), Anyone, BookingPayTiming.PayAfter, CancellationToken.None));

        Assert.Equal(HttpStatusCode.TooManyRequests, error.Status);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "{\"status\":\"cancelled\",\"refund_kept\":false}", CancelOutcome.Cancelled)]
    [InlineData(HttpStatusCode.OK, "{\"status\":\"cancelled\",\"refund_kept\":true}", CancelOutcome.CancelledWithoutRefund)]
    [InlineData(HttpStatusCode.Conflict, "{\"error\":\"class_started\"}", CancelOutcome.ClassStarted)]
    [InlineData(HttpStatusCode.NotFound, "{\"error\":\"not_found\"}", CancelOutcome.Failed)]
    [InlineData(HttpStatusCode.BadRequest, "{\"error\":\"cancel_failed\"}", CancelOutcome.Failed)]
    public async Task Cancel_AnswersTheOutcomeTheServerImplementationWould(HttpStatusCode status, string body, CancelOutcome expected)
    {
        var (client, server) = Build(status, body);
        var booking = Guid.NewGuid();

        var outcome = await client.CancelAsync(Guid.NewGuid(), booking, "student_cancelled", CancellationToken.None);

        Assert.Equal(expected, outcome);
        Assert.Equal(HttpMethod.Delete, server.Seen.Single().Method);
        Assert.Equal($"/api/me/bookings/{booking}", server.Seen.Single().Path);
    }

    // #14073 — the queue of a full class and the seat held for the person.
    [Theory]
    [InlineData(HttpStatusCode.Accepted, RegisterOutcome.Waitlisted)]
    [InlineData(HttpStatusCode.NotFound, RegisterOutcome.NotFound)]
    [InlineData(HttpStatusCode.Conflict, RegisterOutcome.BookingNotOpen)]
    [InlineData(HttpStatusCode.BadRequest, RegisterOutcome.Failed)]
    public async Task JoiningTheQueue_AnswersTheOutcome(HttpStatusCode status, RegisterOutcome expected)
    {
        var (client, server) = Build(status, "{}");
        var slot = Guid.NewGuid();

        Assert.Equal(expected, await client.JoinWaitlistAsync(slot, Anyone, CancellationToken.None));
        Assert.Equal((HttpMethod.Post, $"/api/me/classes/{slot}/queue"), (server.Seen.Single().Method, server.Seen.Single().Path));
    }

    [Theory]
    [InlineData(HttpStatusCode.NoContent, true)]
    [InlineData(HttpStatusCode.NotFound, false)]
    public async Task LeavingAndDeclining_SayWhetherAnythingWasThere(HttpStatusCode status, bool expected)
    {
        var (client, server) = Build(status, "{}");
        var (slot, entry) = (Guid.NewGuid(), Guid.NewGuid());

        Assert.Equal(expected, await client.LeaveMyQueueAsync(entry, Anyone, CancellationToken.None));
        Assert.Equal(expected, await client.DeclineMyOfferAsync(slot, entry, Anyone, CancellationToken.None));
        Assert.Equal([$"/api/me/queue/{entry}", $"/api/me/classes/{slot}/offer/{entry}"], server.Seen.Select(s => s.Path));
        Assert.All(server.Seen, s => Assert.Equal(HttpMethod.Delete, s.Method));
    }

    [Fact]
    public async Task AMemberWithNoRoute_RefusesWithoutARequest()
    {
        var (client, server) = Build(HttpStatusCode.OK, "{}");

        await Assert.ThrowsAsync<NotSupportedException>(() => client.GetAsync(Guid.NewGuid(), CancellationToken.None));
        await Assert.ThrowsAsync<NotSupportedException>(() => client.GetMyBookingIdAsync(Guid.NewGuid(), Anyone, CancellationToken.None));

        Assert.Empty(server.Seen);
    }
}
