using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Domain;

// #2862 — digest eligibility and the daily-boundary computation.
public sealed class DigestPolicyTests
{
    [Fact]
    public void OnlyLowOperational_IsEligible()
    {
        Assert.True(DigestPolicy.IsEligible(new NotificationClassification(NotificationCategory.Operational, NotificationPriority.Low)));
    }

    [Theory]
    [InlineData(NotificationCategory.Operational, NotificationPriority.Normal)]   // not low
    [InlineData(NotificationCategory.Operational, NotificationPriority.Critical)] // never batched
    [InlineData(NotificationCategory.Transactional, NotificationPriority.Low)]    // transactional delivers individually
    [InlineData(NotificationCategory.Marketing, NotificationPriority.Low)]        // marketing is its own opt-in path
    public void EverythingElse_IsNotEligible(NotificationCategory category, NotificationPriority priority)
    {
        Assert.False(DigestPolicy.IsEligible(new NotificationClassification(category, priority)));
    }

    [Fact]
    public void CadenceOff_NeverBatches()
    {
        Assert.Null(DigestPolicy.NextDeliveryUtc(DigestCadence.Off, DateTimeOffset.UtcNow));
    }

    [Fact]
    public void Daily_BeforeTodaysBoundary_BatchesToday()
    {
        var now = new DateTimeOffset(2026, 1, 1, 3, 0, 0, TimeSpan.Zero); // before 08:00 UTC
        Assert.Equal(
            new DateTimeOffset(2026, 1, 1, DigestPolicy.DailyDeliveryHourUtc, 0, 0, TimeSpan.Zero),
            DigestPolicy.NextDeliveryUtc(DigestCadence.Daily, now));
    }

    [Fact]
    public void Daily_AfterTodaysBoundary_BatchesTomorrow()
    {
        var now = new DateTimeOffset(2026, 1, 1, 20, 0, 0, TimeSpan.Zero); // after 08:00 UTC
        Assert.Equal(
            new DateTimeOffset(2026, 1, 2, DigestPolicy.DailyDeliveryHourUtc, 0, 0, TimeSpan.Zero),
            DigestPolicy.NextDeliveryUtc(DigestCadence.Daily, now));
    }
}
