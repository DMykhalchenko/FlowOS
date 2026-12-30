// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Scheduling;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #13825
public sealed class HttpBookedClassClientTests
{
    private static readonly PlatformActorId Anyone = new(Guid.NewGuid());

    private static (HttpBookedClassClient Client, ScriptedServer Server) Build(HttpStatusCode status, string body)
    {
        var server = new ScriptedServer(_ => ScriptedServer.Json(status, body));
        return (new HttpBookedClassClient(new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") }), server);
    }

    [Fact]
    public async Task TheBooking_IsReadBackAsTheServerWroteIt()
    {
        var start = new DateTimeOffset(2027, 1, 13, 16, 0, 0, TimeSpan.Zero);
        var sent = new BookedClassDto(
            Guid.NewGuid(), Guid.NewGuid(), "Vinyasa flow", start, start.AddHours(1), start.AddHours(-12), Booked: 4, Capacity: 10,
            Payment: new BookingPaymentFacts(BookingPaymentMark.AwaitingPayment, 35000, start.AddHours(-3)), Membership: new BookedClassMembership(4, 8, start.AddDays(30)),
            Leader: new LeaderReplacedOffer("Марія", "Олена"), PowerOutage: new EventPowerOutage("16:00–18:00", true));
        var (client, server) = Build(HttpStatusCode.OK, JsonSerializer.Serialize(sent, FirstPartyJson.Options));

        var read = await client.GetAsync(Anyone, sent.SlotId, CancellationToken.None);

        Assert.Equal(sent, read);
        Assert.Equal($"/api/me/classes/{sent.SlotId}/booking", server.Seen.Single().Path);
    }

    [Fact]
    public async Task NoBookingOfTheirs_IsNull()
    {
        var (client, _) = Build(HttpStatusCode.NotFound, "{\"error\":\"not_found\"}");

        Assert.Null(await client.GetAsync(Anyone, Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task AnyOtherRefusal_Throws()
    {
        var (client, _) = Build(HttpStatusCode.TooManyRequests, "{\"error\":\"rate_limited\"}");

        var error = await Assert.ThrowsAsync<FirstPartyApiException>(() => client.GetAsync(Anyone, Guid.NewGuid(), CancellationToken.None));
        Assert.Equal(HttpStatusCode.TooManyRequests, error.Status);
    }
}
