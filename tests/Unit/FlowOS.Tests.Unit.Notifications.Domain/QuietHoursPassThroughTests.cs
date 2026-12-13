using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Domain;

// DEC-267 — «Пропускати в тихі години»: a kind in the set is delivered inside the window, the rest are held,
// and the category (Mandatory) is never read.
public sealed class QuietHoursPassThroughTests
{
    private static readonly QuietHoursWindow Window = QuietHoursWindow.Create(new TimeOnly(9, 0), new TimeOnly(17, 0), "UTC");
    private static readonly DateTimeOffset Inside = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset WindowEnd = new(2026, 1, 1, 17, 0, 0, TimeSpan.Zero);

    private static DateTimeOffset? Defer(string key, QuietHoursPassThrough passThrough) =>
        QuietHoursPolicy.DeferUntil(Window, NotificationTaxonomy.Classify(key).Priority, Inside, passThrough, key);

    [Theory]
    [InlineData("booking.reminder.upcoming", QuietHoursPassThrough.ClassStart)]
    [InlineData("booking.leader_replaced", QuietHoursPassThrough.ClassChange)]
    [InlineData("booking.class_new_time", QuietHoursPassThrough.ClassChange)]
    [InlineData("booking.participant_cancelled", QuietHoursPassThrough.ClassChange)]
    [InlineData("class.cancelled_min_bookings", QuietHoursPassThrough.ClassChange)]
    [InlineData("class.low_attendance", QuietHoursPassThrough.ClassChange)]
    [InlineData("lease.proposed", QuietHoursPassThrough.DeadlineReply)]
    [InlineData("collaboration.invited", QuietHoursPassThrough.DeadlineReply)]
    [InlineData("conversations.message_received", QuietHoursPassThrough.Message)]
    [InlineData("conversations.team_mention", QuietHoursPassThrough.Message)]
    public void AKindInTheSet_IsDeliveredInsideTheWindow(string key, QuietHoursPassThrough kind)
    {
        Assert.Equal(kind, QuietHoursPassThroughMap.KindOf(key));
        Assert.Null(Defer(key, kind));
    }

    [Theory]
    [InlineData("booking.reminder.upcoming", QuietHoursPassThrough.Message)]
    [InlineData("booking.leader_replaced", QuietHoursPassThrough.ClassStart)]
    [InlineData("lease.proposed", QuietHoursPassThrough.ClassChange)]
    [InlineData("conversations.message_received", QuietHoursPassThrough.DeadlineReply)]
    public void AKindOutsideTheSet_IsStillHeld(string key, QuietHoursPassThrough chosen)
    {
        Assert.Equal(WindowEnd, Defer(key, chosen));
    }

    [Fact]
    public void ByDefaultNothingPasses_EveryMappedKeyIsHeld()
    {
        foreach (var key in QuietHoursPassThroughMap.Keys)
            Assert.Equal(WindowEnd, Defer(key, QuietHoursPassThrough.None));
    }

    [Fact]
    public void AKeyInNoKind_IsHeldEvenWithEverythingChosen()
    {
        Assert.Equal(QuietHoursPassThrough.None, QuietHoursPassThroughMap.KindOf("payment.host_received"));
        Assert.Equal(WindowEnd, Defer("payment.host_received", QuietHoursPassThrough.All));
    }

    [Fact]
    public void EveryMappedKeyIsInTheTaxonomy()
    {
        foreach (var key in QuietHoursPassThroughMap.Keys)
            Assert.Contains(key, NotificationTaxonomy.RegisteredKeys);
    }

    // The current behaviour for Transactional, documented: the category plays no part in the window — only
    // Critical bypasses — so a Transactional/Normal receipt is held like any other Normal type.
    [Fact]
    public void Transactional_IsHeldByTheWindowToday_LikeAnyNormalType()
    {
        var classification = NotificationTaxonomy.Classify("booking.confirmed");

        Assert.Equal(NotificationCategory.Transactional, classification.Category);
        Assert.Equal(NotificationPriority.Normal, classification.Priority);
        Assert.Equal(WindowEnd, Defer("booking.confirmed", QuietHoursPassThrough.None));
    }

    // An exception only moves the moment of delivery: the category and the right to switch a type off are
    // read from the taxonomy, which the pass-through never touches.
    [Fact]
    public void APassThrough_DoesNotChangeTheClassification()
    {
        var before = NotificationTaxonomy.Classify("booking.leader_replaced");

        Assert.Null(Defer("booking.leader_replaced", QuietHoursPassThrough.All));

        Assert.Equal(before, NotificationTaxonomy.Classify("booking.leader_replaced"));
        Assert.False(before.IsOptOutable);
    }

    [Fact]
    public void SetPassThrough_StoresTheSet_AndRejectsAnUnknownBit()
    {
        var quietHours = PlatformQuietHours.Create(new PlatformActorId(Guid.NewGuid()), true, new TimeOnly(22, 0), new TimeOnly(7, 0), "UTC");
        Assert.Equal(QuietHoursPassThrough.None, quietHours.PassThrough);

        quietHours.SetPassThrough(QuietHoursPassThrough.ClassStart | QuietHoursPassThrough.Message);
        Assert.Equal(QuietHoursPassThrough.ClassStart | QuietHoursPassThrough.Message, quietHours.PassThrough);

        var ex = Assert.Throws<InvalidOperationException>(() => quietHours.SetPassThrough((QuietHoursPassThrough)64));
        Assert.Equal("notification.quiet_hours_unknown_pass_through", ex.Message);
    }

    [Fact]
    public void PersistedNumbers_AreAppendOnly()
    {
        Assert.Equal(1, (int)QuietHoursPassThrough.ClassStart);
        Assert.Equal(2, (int)QuietHoursPassThrough.ClassChange);
        Assert.Equal(4, (int)QuietHoursPassThrough.DeadlineReply);
        Assert.Equal(8, (int)QuietHoursPassThrough.Message);
    }
}
