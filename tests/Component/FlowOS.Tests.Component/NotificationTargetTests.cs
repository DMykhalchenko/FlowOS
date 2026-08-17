using FlowOS.Web.Notifications;

namespace FlowOS.Tests.Component;

// #4132 — NotificationTarget.Resolve routed by a `Contains("booking")` catch-all written for the
// STUDENT case (#2907). The three host-addressed booking keys were added later and inherited
// `/me/feed` — the recipient's own student surface — by string match rather than by decision.
//
// Two shapes of fact here, because fixing the three instances does not close the class: the catch-all
// is still there, and the next host key added will be swept up by it in exactly the same way.
public sealed class NotificationTargetTests
{
    // The keys the app can actually dispatch. Kept as literals rather than read from the handler
    // constants: the point of the audience rule below is that the STRING carries the audience, and a
    // test that imported the same constant as the code would agree with it by construction.
    private static readonly string[] DispatchedKeys =
    [
        "booking.confirmed", "booking.host_notified", "booking.host_cancelled", "booking.host_seat_released",
        "telegram.booking.confirmed", "telegram.waitlist.promoted",
        "payment.host_received", "payment.host_over_settled",
        "collaboration.invited", "attendance.class.closed",
    ];

    [Theory]
    [InlineData("booking.host_notified")]
    [InlineData("booking.host_cancelled")]
    [InlineData("booking.host_seat_released")]
    public void HostBookingKeys_ResolveToNoDestination(string templateKey)
    {
        // Null, not a host route: BookingHostRecipientResolver sends these to EITHER the slot's linked
        // instructor OR the tenant's Host account, per slot, and the two live on different surfaces —
        // so no single static route is right for whoever actually received it.
        Assert.Null(NotificationTarget.Resolve(templateKey));
    }

    [Fact]
    public void StudentBookingKeys_StillReachTheFeed()
    {
        // The control. Without it, the assertion above passes just as well on a Resolve() that returns
        // null for everything — including a catch-all someone deleted outright.
        Assert.Equal("/me/feed", NotificationTarget.Resolve("booking.confirmed"));
        Assert.Equal("/me/feed", NotificationTarget.Resolve("telegram.booking.confirmed"));
        Assert.Equal("/me/feed", NotificationTarget.Resolve("telegram.waitlist.promoted"));
    }

    // The class, not the three instances. A `/me/*` route is a STUDENT surface by definition, so a key
    // addressed to the host can never correctly resolve to one — whatever catch-all happens to match it.
    // This is the fact that will fail on the NEXT `*.host_*` key added above the catch-all, which is how
    // these three got there.
    [Fact]
    public void NoHostAddressedKey_ResolvesToAStudentSurface()
    {
        var misrouted = DispatchedKeys
            .Where(key => key.Contains("host", StringComparison.Ordinal))
            .Select(key => (key, target: NotificationTarget.Resolve(key)))
            .Where(x => x.target is not null && x.target.StartsWith("/me/", StringComparison.Ordinal))
            .Select(x => $"{x.key} → {x.target}")
            .ToList();

        Assert.Empty(misrouted);

        // …and the rule above is only worth its line if the list it scans is non-empty and contains
        // host keys at all. A filter that matched nothing would report "no misroutes" forever.
        Assert.NotEmpty(DispatchedKeys.Where(key => key.Contains("host", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("something.unmapped")]
    public void UnknownOrEmptyKeys_ResolveToNoDestination(string templateKey)
        => Assert.Null(NotificationTarget.Resolve(templateKey));
}
