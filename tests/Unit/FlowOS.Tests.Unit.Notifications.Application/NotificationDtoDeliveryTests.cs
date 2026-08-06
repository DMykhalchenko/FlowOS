using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Application;

// #3672 — the personal notification centre showed a delivery that had failed for good as an ordinary
// notification, captioned with the name of the channel that failed to carry it. Seven dead
// booking.confirmed rows sat unnoticed in one database because the surface carried nothing to notice
// them with.
//
// These pin the DISTINCTION, not the wording: `Status == Failed` is set on every failed attempt, so it
// cannot answer "is this delivery over?". A surface that read it as terminal would tell someone their
// notification never arrived while a retry was seconds away — the same defect mirrored.
public sealed class NotificationDtoDeliveryTests
{
    [Fact]
    public void AFailedDeliveryWithNoRetryLeft_ReadsAsFailedForGood()
    {
        var dto = NotificationDto.From(Failed(willRetry: false));

        Assert.True(dto.DeliveryFailedForGood);
        Assert.False(dto.DeliveryRetrying);
        Assert.False(dto.DeliveryConfirmed);
    }

    // The case that makes the pair meaningful: identical Status, opposite verdict. Without this, a DTO
    // that simply returned `Status == "Failed"` would pass the test above and still be wrong.
    [Fact]
    public void AFailedAttemptThatWillBeRetried_IsNotReportedAsFailedForGood()
    {
        var dto = NotificationDto.From(Failed(willRetry: true));

        Assert.Equal(nameof(NotificationDeliveryStatus.Failed), dto.Status);
        Assert.False(dto.DeliveryFailedForGood);
        Assert.True(dto.DeliveryRetrying);
    }

    [Fact]
    public void ADeliveredNotification_IsConfirmed_AndNeitherFailedNorRetrying()
    {
        var request = NewRequest();
        request.MarkSent("attempt-1", "provider-message-1", DateTimeOffset.UtcNow);

        var dto = NotificationDto.From(request);

        Assert.True(dto.DeliveryConfirmed);
        Assert.False(dto.DeliveryFailedForGood);
        Assert.False(dto.DeliveryRetrying);
    }

    // A record no dispatcher has reported on yet must not read as failed — the page says "sending", and
    // answering an unknown with a confident verdict in either direction is the defect this fixes.
    [Fact]
    public void AFreshRequest_IsNeitherConfirmedNorFailed()
    {
        var dto = NotificationDto.From(NewRequest());

        Assert.False(dto.DeliveryConfirmed);
        Assert.False(dto.DeliveryFailedForGood);
        Assert.False(dto.DeliveryRetrying);
    }

    // The reason a delivery died is carried through, so an operator reading the centre (or a support
    // conversation) can tell "we have no address for you" from "the provider refused".
    [Fact]
    public void TheFailureReason_SurvivesIntoTheDto()
    {
        var dto = NotificationDto.From(Failed(willRetry: false));

        Assert.Equal("notification.recipient_not_resolved", dto.FailureCode);
    }

    private static NotificationRequest Failed(bool willRetry)
    {
        var request = NewRequest();
        request.MarkFailed("attempt-1", "notification.recipient_not_resolved", DateTimeOffset.UtcNow, willRetry);
        return request;
    }

    private static NotificationRequest NewRequest() => NotificationRequest.Create(
        TenantId.New(),
        NotificationChannel.Telegram,
        "booking.confirmed",
        "client:7",
        "booking:7:telegram",
        channelConfigured: true,
        duplicateRequest: false);
}
