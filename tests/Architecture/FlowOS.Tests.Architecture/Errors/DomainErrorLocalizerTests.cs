using FlowOS.BuildingBlocks.Application.Errors;

namespace FlowOS.Tests.Architecture.Errors;

public sealed class DomainErrorLocalizerTests
{
    [Theory]
    [InlineData(DomainErrorCodes.Booking.ClassIsFull, "uk-UA")]
    [InlineData(DomainErrorCodes.Booking.ClassIsFull, "en")]
    [InlineData(DomainErrorCodes.Booking.ClassIsFull, null)]
    [InlineData(DomainErrorCodes.Crm.ClientNotFound, "uk-UA")]
    [InlineData(DomainErrorCodes.Schedule.SlotNotFound, "uk")]
    [InlineData(DomainErrorCodes.Tenant.Suspended, "uk-UA")]
    public void Localize_KnownCode_ReturnsNonEmptyMessage(string code, string? culture)
    {
        var message = DomainErrorLocalizer.Localize(code, culture);
        Assert.False(string.IsNullOrWhiteSpace(message));
        Assert.DoesNotContain("Error:", message);
    }

    [Fact]
    public void Localize_UnknownCode_ReturnsFallbackWithCode()
    {
        var message = DomainErrorLocalizer.Localize("unknown.error_code");
        Assert.Contains("unknown.error_code", message);
    }

    [Fact]
    public void Localize_UkCulture_ReturnsDifferentMessageFromEn()
    {
        var uk = DomainErrorLocalizer.Localize(DomainErrorCodes.Booking.ClassIsFull, "uk-UA");
        var en = DomainErrorLocalizer.Localize(DomainErrorCodes.Booking.ClassIsFull, "en");
        Assert.NotEqual(uk, en);
    }

    [Theory]
    [InlineData(DomainErrorCodes.Tenant.Suspended, 403)]
    [InlineData(DomainErrorCodes.Tenant.ContextRequired, 401)]
    [InlineData(DomainErrorCodes.Booking.NotFound, 404)]
    [InlineData(DomainErrorCodes.Crm.ClientNotFound, 404)]
    [InlineData(DomainErrorCodes.Schedule.SlotNotFound, 404)]
    [InlineData(DomainErrorCodes.Booking.ClassIsFull, 422)]
    [InlineData(DomainErrorCodes.Booking.CancellationWindowExpired, 422)]
    [InlineData(DomainErrorCodes.Attendance.InvalidStateTransition, 422)]
    public void HttpStatusFor_KnownCode_ReturnsExpectedStatus(string code, int expectedStatus)
    {
        Assert.Equal(expectedStatus, DomainErrorLocalizer.HttpStatusFor(code));
    }

    [Fact]
    public void AllDomainErrorCodes_HaveEnTranslation()
    {
        var codes = new[]
        {
            DomainErrorCodes.Tenant.Suspended, DomainErrorCodes.Tenant.ContextRequired,
            DomainErrorCodes.Schedule.SlotInvalidTimeRange, DomainErrorCodes.Schedule.CapacityInvalid,
            DomainErrorCodes.Schedule.ClassCancelled, DomainErrorCodes.Schedule.SlotNotFound,
            DomainErrorCodes.Booking.ClassIsFull, DomainErrorCodes.Booking.DuplicateActiveBooking,
            DomainErrorCodes.Booking.InvalidTransition, DomainErrorCodes.Booking.CancellationWindowExpired,
            DomainErrorCodes.Booking.NotFound,
            DomainErrorCodes.Crm.ClientNameRequired, DomainErrorCodes.Crm.ClientEmailRequired,
            DomainErrorCodes.Crm.ClientBlocked, DomainErrorCodes.Crm.ClientNotFound,
            DomainErrorCodes.Attendance.InvalidStateTransition,
            DomainErrorCodes.Notification.ChannelNotConfigured, DomainErrorCodes.Notification.DuplicateRequest,
        };

        foreach (var code in codes)
        {
            var msg = DomainErrorLocalizer.Localize(code, "en");
            Assert.False(msg.StartsWith("Error:"), $"Missing en translation for: {code}");
        }
    }

    [Fact]
    public void AllDomainErrorCodes_HaveUkTranslation()
    {
        var codes = new[]
        {
            DomainErrorCodes.Tenant.Suspended, DomainErrorCodes.Tenant.ContextRequired,
            DomainErrorCodes.Schedule.SlotInvalidTimeRange, DomainErrorCodes.Schedule.CapacityInvalid,
            DomainErrorCodes.Schedule.ClassCancelled, DomainErrorCodes.Schedule.SlotNotFound,
            DomainErrorCodes.Booking.ClassIsFull, DomainErrorCodes.Booking.DuplicateActiveBooking,
            DomainErrorCodes.Booking.InvalidTransition, DomainErrorCodes.Booking.CancellationWindowExpired,
            DomainErrorCodes.Booking.NotFound,
            DomainErrorCodes.Crm.ClientNameRequired, DomainErrorCodes.Crm.ClientEmailRequired,
            DomainErrorCodes.Crm.ClientBlocked, DomainErrorCodes.Crm.ClientNotFound,
            DomainErrorCodes.Attendance.InvalidStateTransition,
            DomainErrorCodes.Notification.ChannelNotConfigured, DomainErrorCodes.Notification.DuplicateRequest,
        };

        foreach (var code in codes)
        {
            var msg = DomainErrorLocalizer.Localize(code, "uk-UA");
            Assert.False(msg.StartsWith("Error:"), $"Missing uk-UA translation for: {code}");
        }
    }
}
