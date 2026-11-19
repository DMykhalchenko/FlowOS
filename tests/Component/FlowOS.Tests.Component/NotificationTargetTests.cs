using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Feed;
using FlowOS.Web.Notifications;

namespace FlowOS.Tests.Component;

// #4132 — NotificationTarget.Resolve routed by a `Contains("booking")` catch-all written for the
// STUDENT case (#2907). The three host-addressed booking keys were added later and inherited
// `/me/feed` — the recipient's own student surface — by string match rather than by decision.
//
// #4135 — and the null they were given instead was measured against a route that had already been
// retired. The /admin/* fold (epic #2473) made /admin/{schedule,bookings,payments} redirects to a FEED
// GROUP, and FeedGroupPolicy grants those groups to Teacher OR Host alike — so the two people
// BookingHostRecipientResolver picks between do NOT live on different surfaces, and the destination has
// an answer from the key after all. The rule below changed shape accordingly: what makes a route wrong
// for a host is not the `/me/` prefix, it is landing in a cell only a STUDENT can see.
//
// Two shapes of fact here, because fixing the five instances does not close the class: the catch-all is
// still there, and the next host key added will be swept up by it in exactly the same way.
public sealed class NotificationTargetTests
{
    // Every key the product sends. The taxonomy CATALOG is the spine, not a list kept here: a hand-written
    // list only ever catches the next host key if whoever adds it also remembers to add it here, which is
    // the thing this test is supposed to not depend on (Danylo, on #4136).
    //
    // The catalog is not quite the whole set, though, and pretending otherwise would narrow the guard
    // rather than widen it: NotificationTaxonomy's own header says the admin send tool and
    // POST /notifications/request accept arbitrary UNREGISTERED keys, and `telegram.booking.confirmed` is
    // dispatched without a catalog entry. So the extras are unioned in — a literal list is the right shape
    // for "keys that are dispatched but deliberately absent from the registry", because there is no
    // registry to read them from by definition.
    private static readonly IReadOnlyCollection<string> DispatchedKeys =
    [
        .. NotificationTaxonomy.RegisteredKeys,
        "telegram.booking.confirmed",
    ];

    // The groups a person sees with the student facet alone — everything else in a `/me/feed?group=` is
    // reached only by holding Teacher or Host, which is what makes such a route host-addressable.
    private static readonly HashSet<string> StudentOnlyGroups =
        FeedGroupPolicy.Resolve([FlowOSRoles.Student]).Select(g => g.Id).ToHashSet(StringComparer.Ordinal);

    // #4135 — the two payment keys have ONE recipient class (ITenantHostResolver → the tenant's Host
    // account), so the recipient's tenant is the notification's tenant and the tenant-scoped «Оплати»
    // cell is right for whoever received it.
    [Theory]
    [InlineData("payment.host_received")]
    [InlineData("payment.host_over_settled")]
    [InlineData("payment.host_refund_owed")]
    public void PaymentHostKeys_ResolveToThePaymentsCell(string templateKey)
        => Assert.Equal($"/me/feed?group={FeedGroupPolicy.PaymentsId}", NotificationTarget.Resolve(templateKey));

    // #4132/#4135 — the booking trio has no answer FROM THE KEY, and the reason is a SCOPING difference,
    // not a path one: the linked instructor's «Розклад» is actor-scoped across tenants
    // (GetTeacherFeedHandler takes no tenant filter) while «Бронювання» is tenant-scoped from the viewer's
    // own claim, so no single group id serves both people BookingHostRecipientResolver picks between.
    //
    // #4139 — which is why the destination is no longer asked of the key. This stays as the LEGACY case:
    // a row written before #4139 carries no stored target, and null is still the honest answer for it.
    [Theory]
    [InlineData("booking.host_notified")]
    [InlineData("booking.host_cancelled")]
    [InlineData("booking.host_seat_released")]
    public void BookingHostKeys_WithNoStoredTarget_ResolveToNoDestination(string templateKey)
        => Assert.Null(NotificationTarget.Resolve(templateKey));

    // #4139 — the destination dispatch decided WINS over the key, for exactly the keys the key cannot
    // answer. Both branches, because the whole point is that one key produces two different answers.
    [Theory]
    [InlineData("booking.host_notified")]
    [InlineData("booking.host_cancelled")]
    [InlineData("booking.host_seat_released")]
    public void BookingHostKeys_ResolveToTheDestinationDispatchStored(string templateKey)
    {
        var slot = Guid.NewGuid();
        var booking = Guid.NewGuid();

        Assert.Equal(
            $"/me/event/{slot}",
            NotificationTarget.Resolve(templateKey, NotificationTarget.ForBookingHost(BookingHostRecipientKind.LinkedInstructor, slot)));

        Assert.Equal(
            $"/me/feed?group={FeedGroupPolicy.StudioId}&event={slot}",
            NotificationTarget.Resolve(templateKey, NotificationTarget.ForBookingHost(BookingHostRecipientKind.TenantHost, slot)));
    }

    // The tenant host's destination is the class itself over the host's «Розклад» — not the «Бронювання» cell, which no ring holds for a host (#8329, #10828 layer 5).
    [Fact]
    public void TheTenantHostsDestination_IsTheClassOverTheSchedule_NotTheBookingsCell()
    {
        var slot = Guid.NewGuid();

        var target = NotificationTarget.ForBookingHost(BookingHostRecipientKind.TenantHost, slot);

        Assert.Equal($"/me/feed?group={FeedGroupPolicy.StudioId}&event={slot}", target);
        Assert.DoesNotContain(FeedGroupPolicy.BookingsId, target, StringComparison.Ordinal);
    }

    // #6345 — the event a notification is about is stored by the handler that knows the slot, and it wins
    // over the surface-level answer the key gives. The key's own answer stays for rows written before.
    [Theory]
    [InlineData("booking.confirmed")]
    [InlineData("booking.reminder.upcoming")]
    [InlineData("telegram.waitlist.promoted")]
    public void ParticipantKeys_OpenTheEventTheyAreAbout_WhenDispatchStoredIt(string templateKey)
    {
        var slot = Guid.NewGuid();

        Assert.Equal($"/me/event/{slot}", NotificationTarget.Resolve(templateKey, NotificationTarget.ForEvent(slot)));
        Assert.Equal("/me/feed", NotificationTarget.Resolve(templateKey));
    }

    // The collaborating instructor's destination must be reachable WITHOUT a tenant claim, because that
    // recipient's own tenant is not the notification's. The event page qualifies (#6345) — EventDetail
    // loads the slot by id alone — and a feed group can never qualify, since the ring is built from the
    // viewer's tenant.
    [Fact]
    public void TheCollaboratingInstructorsDestination_IsNotTenantScoped()
    {
        var target = NotificationTarget.ForBookingHost(BookingHostRecipientKind.LinkedInstructor, Guid.NewGuid());

        Assert.DoesNotContain("?group=", target, StringComparison.Ordinal);
        Assert.False(IsStudentSurface(target));

        // The control: this assertion must be able to fail. The OTHER branch's route is tenant-scoped, and
        // a predicate that could not tell them apart would pass on both.
        Assert.Contains("?group=", NotificationTarget.ForBookingHost(BookingHostRecipientKind.TenantHost, Guid.NewGuid()), StringComparison.Ordinal);
    }

    // #4139 — a stored target is handed straight to NavigationManager, so anything that is not an
    // app-relative path is refused and the key answers instead. `//evil.example` is the one that looks
    // safe: it starts with '/' and is a protocol-relative URL to another host.
    [Theory]
    [InlineData("https://evil.example/steal")]
    [InlineData("//evil.example/steal")]
    [InlineData("evil.example")]
    [InlineData("/")]
    [InlineData("")]
    [InlineData("   ")]
    public void AnOffSiteStoredTarget_IsRefused(string storedTarget)
    {
        Assert.Null(NotificationTarget.Resolve("booking.host_notified", storedTarget));

        // …and the refusal is of THIS value, not of stored targets in general: the same call with a real
        // one answers. Without this, a Resolve() that ignored the parameter outright would pass every case
        // above.
        Assert.Equal("/practitioner/schedule", NotificationTarget.Resolve("booking.host_notified", "/practitioner/schedule"));
    }

    // Every branch the resolver can take has a destination — asked of the enum rather than of the two
    // values known today, so a third branch cannot ship silently answering nothing. `ForBookingHost`
    // throws on an unmapped value, so this fails loudly rather than by an empty-string assertion.
    [Fact]
    public void EveryRecipientBranch_HasADestination()
    {
        foreach (var kind in Enum.GetValues<BookingHostRecipientKind>())
        {
            var target = NotificationTarget.ForBookingHost(kind, Guid.NewGuid());
            Assert.StartsWith("/", target, StringComparison.Ordinal);
            Assert.Equal(target, NotificationTarget.Resolve("booking.host_notified", target));
        }
    }

    [Fact]
    public void StudentBookingKeys_StillReachTheFeed()
    {
        // The control. Without it, the assertions above pass just as well on a Resolve() whose catch-all
        // someone deleted outright — every student key would go null and nothing here would notice.
        Assert.Equal("/me/feed", NotificationTarget.Resolve("booking.confirmed"));
        Assert.Equal("/me/feed", NotificationTarget.Resolve("telegram.booking.confirmed"));
        Assert.Equal("/me/feed", NotificationTarget.Resolve("telegram.waitlist.promoted"));
    }

    // The class, not the five instances. A host-addressed key must never resolve to a surface the
    // recipient can only reach as a STUDENT — the bare `/me/feed` the catch-all hands out, or a feed
    // group the student facet already carries. This is the fact that will fail on the NEXT `*.host_*`
    // key added above the catch-all, which is how the first three got there.
    [Fact]
    public void NoHostAddressedKey_ResolvesToAStudentSurface()
    {
        var misrouted = DispatchedKeys
            .Where(key => key.Contains("host", StringComparison.Ordinal))
            .Select(key => (key, target: NotificationTarget.Resolve(key)))
            .Where(x => x.target is not null && IsStudentSurface(x.target))
            .Select(x => $"{x.key} → {x.target}")
            .ToList();

        Assert.Empty(misrouted);

        // …and the rule above is only worth its line if the list it scans contains host keys at all. A
        // filter that matched nothing would report "no misroutes" forever.
        Assert.Contains(DispatchedKeys, key => key.Contains("host", StringComparison.Ordinal));

        // The other half of the same guard: IsStudentSurface must be able to say YES. Asserting only the
        // empty list above passes on a predicate that returns false for everything, including one that
        // stopped recognising `/me/feed` — the exact route #4132 was filed about.
        Assert.True(IsStudentSurface("/me/feed"));
        Assert.True(IsStudentSurface($"/me/feed?group={FeedGroupPolicy.ActualId}"));
    }

    // #4135 — the CLASS, driven off the dispatched keys rather than a list of today's five: EVERY key
    // that resolves to a feed group must name one the ring actually builds. A route naming a group
    // nobody is granted — a typo, or a cell that was retired — is a dead link indistinguishable from a
    // working one, and the letter CTA (#4123) cannot be corrected after it is sent.
    [Fact]
    public void EveryResolvedFeedGroup_IsOneThePolicyGrants()
    {
        var known = FeedGroupPolicy
            .Resolve([FlowOSRoles.Student, FlowOSRoles.Teacher, FlowOSRoles.Host])
            .Select(g => g.Id)
            .ToHashSet(StringComparer.Ordinal);

        var dangling = DispatchedKeys
            .Select(key => (key, target: NotificationTarget.Resolve(key)))
            .Where(x => x.target is not null && x.target.Contains("?group=", StringComparison.Ordinal))
            .Select(x => (x.key, group: x.target!.Split("?group=")[1]))
            .Where(x => !known.Contains(x.group))
            .Select(x => $"{x.key} → ?group={x.group}")
            .ToList();

        Assert.Empty(dangling);

        // The control: the scan must have found group routes at all, and `known` must be able to reject.
        Assert.Contains(DispatchedKeys, key => NotificationTarget.Resolve(key)?.Contains("?group=", StringComparison.Ordinal) == true);
        Assert.DoesNotContain("no-such-cell", known);
    }

    // The payments cell must be reachable by the ONE facet its recipient can hold. Host, specifically:
    // ITenantHostResolver returns the tenant's Host-role account.
    [Fact]
    public void ThePaymentsCell_IsGrantedToItsRecipientsFacet()
        => Assert.Contains(
            FeedGroupPolicy.PaymentsId,
            FeedGroupPolicy.Resolve([FlowOSRoles.Student, FlowOSRoles.Host]).Select(g => g.Id));

    // #4139 — the same question for the Host branch's cell. A route naming a group its own recipient is
    // not granted is a dead link that looks exactly like a working one.
    [Fact]
    public void TheBookingsCell_IsGrantedToTheTeacherFacet_AndNotTheHosts()
    {
        Assert.Contains(
            FeedGroupPolicy.BookingsId,
            FeedGroupPolicy.Resolve([FlowOSRoles.Student, FlowOSRoles.Teacher]).Select(g => g.Id));
        Assert.DoesNotContain(
            FeedGroupPolicy.BookingsId,
            FeedGroupPolicy.Resolve([FlowOSRoles.Student, FlowOSRoles.Host]).Select(g => g.Id));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("something.unmapped")]
    public void UnknownOrEmptyKeys_ResolveToNoDestination(string templateKey)
        => Assert.Null(NotificationTarget.Resolve(templateKey));

    private static bool IsStudentSurface(string target)
    {
        // #6345 — the event page is every role's view of one class: EventDetail decides from the viewer
        // (the host of its studio, the person teaching it, a participant), not from the route.
        if (!target.StartsWith("/me/", StringComparison.Ordinal) || target.StartsWith("/me/event/", StringComparison.Ordinal))
            return false;

        return NotificationTarget.FeedGroupOf(target) is not { } group || StudentOnlyGroups.Contains(group);
    }
}
