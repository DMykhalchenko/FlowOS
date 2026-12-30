// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.FirstParty;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

public sealed class HttpStudentBookingClientTests
{
    private static readonly PlatformActorId Anyone = new(Guid.NewGuid());

    private static EnrichedBookingDto Booking() => new(
        Guid.NewGuid(), Guid.NewGuid(), "Studio", Guid.NewGuid(), "Hatha", new DateTimeOffset(2026, 12, 28, 9, 0, 0, TimeSpan.Zero),
        new DateTimeOffset(2026, 12, 28, 10, 0, 0, TimeSpan.Zero), "Confirmed", null, null, null, InstructorDisplayName: "Ola",
        MembershipId: Guid.NewGuid(), IsIndividual: true, Format: "Hybrid", SlotCancelled: true, StudioAddress: "Street 1", Discipline: "yoga", SecondDiscipline: "pilates",
        Payment: new BookingPaymentFacts(BookingPaymentMark.AwaitingPayment, 35000, new DateTimeOffset(2026, 12, 28, 7, 0, 0, TimeSpan.Zero), OnSiteOnly: true));

    private static (HttpStudentBookingClient Client, ScriptedServer Server) Build(params Func<HttpRequestMessage, HttpResponseMessage>[] answers)
    {
        var server = new ScriptedServer(answers);
        return (new HttpStudentBookingClient(new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") }), server);
    }

    [Fact]
    public async Task Upcoming_ReadsTheWholeContractRecordTheServerWrote()
    {
        var sent = Booking();
        var (client, server) = Build(_ => ScriptedServer.Json(HttpStatusCode.OK, JsonSerializer.Serialize(new[] { sent }, FirstPartyJson.Options)));

        var read = await client.GetUpcomingBookingsAsync(Anyone, CancellationToken.None);

        Assert.Equal(sent, Assert.Single(read));
        Assert.Equal("/api/me/bookings", server.Seen.Single().Path);
    }

    [Fact]
    public async Task History_UsesItsOwnRoute_AndSendsNoActor()
    {
        var (client, server) = Build(_ => ScriptedServer.Json(HttpStatusCode.OK, "[]"));

        Assert.Empty(await client.GetBookingHistoryAsync(Anyone, CancellationToken.None));

        var seen = server.Seen.Single();
        Assert.Equal("/api/me/bookings/history", seen.Path);
        Assert.DoesNotContain(Anyone.Value.ToString(), seen.Path + seen.Body);
    }

    [Fact]
    public async Task ARefusal_IsTheStatusAndTheWord()
    {
        var (client, _) = Build(_ => ScriptedServer.Json(HttpStatusCode.TooManyRequests, "{\"error\":\"rate_limited\"}"));

        var error = await Assert.ThrowsAsync<FirstPartyApiException>(() => client.GetUpcomingBookingsAsync(Anyone, CancellationToken.None));

        Assert.Equal(HttpStatusCode.TooManyRequests, error.Status);
    }

    [Fact]
    public async Task TheTeachersViewOfAStudent_IsNotSomethingThisClientAnswers()
    {
        var (client, server) = Build(_ => ScriptedServer.Json(HttpStatusCode.OK, "[]"));

        await Assert.ThrowsAsync<NotSupportedException>(() => client.GetBookingHistoryWithTeacherAsync(Anyone, Anyone, CancellationToken.None));

        Assert.Empty(server.Seen);
    }
}
