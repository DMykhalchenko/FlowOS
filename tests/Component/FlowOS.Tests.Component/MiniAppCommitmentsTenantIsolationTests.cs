using FlowOS.Web.Booking;
using FlowOS.Web.Telegram;

namespace FlowOS.Tests.Component;

// #3016 — the Mini App's read endpoint reuses IStudentBookingClient, whose bookings are CROSS-TENANT by
// design (#2017): a student's feed deliberately spans studios. That is right for the student's own feed
// and wrong here, because a Mini App is launched from ONE studio's bot — returning the whole span would
// tell this studio what the person booked at a competitor.
//
// The defect this guards is not a bug in the read; it is a correct read reused in a context whose
// boundary is narrower. Those are the ones that pass review, because every part looks right on its own.
public sealed class MiniAppCommitmentsTenantIsolationTests
{
    private static readonly Guid TenantA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid TenantB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    [Fact]
    public void OnlyTheTokensOwnTenantIsReturned()
    {
        var mine = Booking(TenantA, "Ранкова практика", "Confirmed");
        var theirs = Booking(TenantB, "Заняття в іншій студії", "Confirmed");

        var result = TelegramMiniAppReadEndpoints.ForTenant([mine, theirs], TenantA);

        var only = Assert.Single(result);
        Assert.Equal("Ранкова практика", only.Title);
    }

    [Fact]
    public void ANeighbouringStudiosBookingIsNeverDisclosed()
    {
        var theirs = Booking(TenantB, "Заняття в іншій студії", "Confirmed");

        var result = TelegramMiniAppReadEndpoints.ForTenant([theirs], TenantA);

        Assert.Empty(result);
    }

    // «Актуальне» is a commitment feed: a commitment is a CONFIRMED booking. A Requested one was never
    // accepted by the studio, and showing it as a commitment would promise the person a place they do
    // not have.
    [Theory]
    [InlineData("Requested")]
    [InlineData("Cancelled")]
    public void OnlyConfirmedBookingsAreCommitments(string status)
    {
        var booking = Booking(TenantA, "Не підтверджено", status);

        var result = TelegramMiniAppReadEndpoints.ForTenant([booking], TenantA);

        Assert.Empty(result);
    }

    [Fact]
    public void CommitmentsComeBackInTimeOrder()
    {
        var later = Booking(TenantA, "Пізніше", "Confirmed", hoursFromNow: 48);
        var sooner = Booking(TenantA, "Раніше", "Confirmed", hoursFromNow: 2);

        var result = TelegramMiniAppReadEndpoints.ForTenant([later, sooner], TenantA);

        Assert.Equal(["Раніше", "Пізніше"], result.Select(r => r.Title));
    }

    private static EnrichedBookingDto Booking(Guid tenantId, string title, string status, int hoursFromNow = 24)
    {
        var start = DateTimeOffset.UtcNow.AddHours(hoursFromNow);
        return new EnrichedBookingDto(
            BookingId: Guid.NewGuid(),
            TenantId: tenantId,
            TenantName: "Студія",
            SlotId: Guid.NewGuid(),
            SlotTitle: title,
            StartUtc: start,
            EndUtc: start.AddHours(1),
            Status: status,
            ConfirmedAtUtc: null,
            CancelledAtUtc: null,
            CancellationReasonCode: null);
    }
}
