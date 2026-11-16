using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Domain;

// DEC-281 / D28-B3, B4 — a booking made at the public page or the widget stores the platform terms and policy versions in force, the time and the door.
public sealed class BookingConsentTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 16, 9, 0, 0, TimeSpan.Zero);

    private static BookingAggregate ABooking() =>
        BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(), false, false, true, Now.AddHours(2), Now);

    [Fact]
    public void ABookingStartsWithNoConsent()
        => Assert.Null(ABooking().Consent);

    [Theory]
    [InlineData(ConsentChannel.PublicPage)]
    [InlineData(ConsentChannel.Widget)]
    [InlineData(ConsentChannel.SignIn)]
    public void RecordConsent_StoresVersionsTimeAndChannel_ForEachDoor(ConsentChannel channel)
    {
        var booking = ABooking();

        booking.RecordConsent(new ConsentRecord(3, 2, Now, channel));

        Assert.Equal(3, booking.Consent!.TermsVersion);
        Assert.Equal(2, booking.Consent.PolicyVersion);
        Assert.Equal(Now, booking.Consent.AtUtc);
        Assert.Equal(channel, booking.Consent.Channel);
    }

    [Fact]
    public void RecordConsent_Twice_IsRefused_BecauseItWouldRewriteWhatWasAgreed()
    {
        var booking = ABooking();
        booking.RecordConsent(new ConsentRecord(1, 1, Now, ConsentChannel.Widget));

        var ex = Assert.Throws<InvalidOperationException>(() => booking.RecordConsent(new ConsentRecord(2, 2, Now, ConsentChannel.Widget)));

        Assert.Equal("booking.consent_already_recorded", ex.Message);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    [InlineData(-1, 1)]
    public void ConsentRecord_RefusesAVersionBelowOne(int terms, int policy)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new ConsentRecord(terms, policy, Now, ConsentChannel.PublicPage));

        Assert.Equal("booking.consent_version_invalid", ex.Message);
    }

    [Fact]
    public void ConsentRecord_RefusesAnUnknownChannel()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new ConsentRecord(1, 1, Now, (ConsentChannel)99));

        Assert.Equal("booking.consent_channel_invalid", ex.Message);
    }

    [Fact]
    public void ThePersistedChannelNumbers_AreAppendOnly()
    {
        Assert.Equal(1, (int)ConsentChannel.PublicPage);
        Assert.Equal(2, (int)ConsentChannel.Widget);
        Assert.Equal(3, (int)ConsentChannel.SignIn);
    }

    [Fact]
    public void TheRecordSurvivesTheJsonRoundTripThePersistenceUses()
    {
        var record = new ConsentRecord(4, 5, Now, ConsentChannel.Widget);

        var back = System.Text.Json.JsonSerializer.Deserialize<ConsentRecord>(System.Text.Json.JsonSerializer.Serialize(record, (System.Text.Json.JsonSerializerOptions?)null), (System.Text.Json.JsonSerializerOptions?)null);

        Assert.Equal(record, back);
    }
}
