// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Feeds;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Integrations.Application.Feeds;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Practitioner.Application.Hiding;
using FlowOS.Modules.Scheduling.Application.Hiding;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.Logging;


namespace FlowOS.Web.Scheduling;

public sealed record PublicSlotDetail(
    Guid Id,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int Capacity,
    int Available,
    string StudioName,
    TenantId TenantId,
    // DEC-094 rule 1 (#4544) — who OWNS this class, and therefore who its money settles to. Distinct from
    // TenantId, which says where it happens. Required and positional rather than trailing-optional: a
    // default here would read as "the venue", which is the routing this field exists to end.
    SlotOwner Owner,
    // #2950 — the class price: null = no price row, 0 = free, >0 = kopecks. The booking flow skips the
    // pay step entirely for a free class and uses this amount for the LiqPay checkout otherwise.
    long? PriceKopecks,
    // #3257 — the slot's discipline slug, for per-discipline free-trial eligibility; null = no discipline.
    string? Discipline = null,
    // #3884 — the slot's own cover image, or its hall's photo, or nothing: og:image/twitter:image on
    // BookingPage read this, the same fallback chain GetAvailableSlotsHandler.ImageUrl resolves.
    string? ImageUrl = null,
    // #5446 — the studio's own class blurb, straight off ScheduleSlot.Description; null = no description,
    // and BookingPage renders nothing rather than a placeholder.
    string? Description = null,
    // #5450 — who teaches. Null when the slot names no instructor, or when its roster entry has since
    // been removed: the card then renders no line at all, the same rule AvailableSlotDto.InstructorName
    // states (#3635) — a public page must not invent a name.
    string? InstructorName = null,
    // #5450 — the instructor's public practitioner slug, and ONLY when that profile is Active: the name
    // links to /p/{slug} then and is plain text otherwise, so this page never renders a dead link (the
    // same live rule EventDetail #4801 and the front door's teachers region #3728 hold to).
    string? InstructorProfileSlug = null,
    // #6746 — the teacher's face and the studio's mark for the event card's people rows, as rendered
    // «/media/{ref}» paths. Both are already public (the studio's front door and /p/{slug} draw them), so the
    // booking card widens no disclosure. Null → the row falls back to the initial; never a placeholder image.
    string? InstructorAvatarUrl = null,
    string? StudioLogoUrl = null,
    // #6767 — ScheduleEventType name; BookingPage's fill row says «Індивідуальне» for a one-seat session.
    string EventType = "Class",
    // #7178 / DEC-163 — "InPerson" | "Online"; the booking card's «Місце» row reads «Онлайн». Never the link.
    string Format = "InPerson",
    // #7439, DEC-259 / D52-P4 — the accent of the studio (`#rrggbb`) and the ink its key's text has; the booking sheet paints its main key with it. Null = the studio chose none.
    string? AccentHex = null,
    string? AccentInkHex = null,
    // #9977, DEC-139 — whether the teacher may be NAMED in this page's structured data: false when the person is hidden from the catalogue (or the hiding projection is not seeded); the name on the card is untouched.
    bool InstructorNameableInMarkup = true,
    // #10148 — when the class was published (ScheduleSlot.BookingOpenedAtUtc); null for a class opened before the field existed. Says Offer.validFrom in the page's Event markup.
    DateTimeOffset? BookingOpenedAtUtc = null,
    // #7673 — the leader's confidentiality switch: the Client route of this page refuses a confidential class (R1). Never shown.
    bool Confidential = false,
    // #11751 — ActorSlotBooker.CanBook for this slot: a practitioner's class in this studio's hall is booked as the person's own actor, with no
    // studio client, membership or trial (DEC-276). Never shown.
    bool ActorRoute = false)
{
    public bool IsOnline => Format == nameof(FlowOS.BuildingBlocks.Domain.Online.ClassFormat.Online);
}

// #3794 — the only reason BookingPage needs to tell apart from every other "nothing to book" case
// (missing slot, wrong tenant, booking-gate not yet open, cancelled — all deliberately collapsed by
// #3745's ruling above): a real, still-open slot whose time has passed. Everything else keeps the one
// message the storefront has shown since #3745; only "already started" earns its own sentence, because
// #3747's reporter showed it is the one case a visitor can otherwise be sent to sign in for nothing.
public sealed record PublicSlotLookup(PublicSlotDetail? Detail, bool AlreadyStarted);

// #3745 — IsBookingOpen/BookingOpensAtUtc read the SAME field Tenant.IsBookingOpen decides on: the
// storefront's honest "Запис відкриється <дата>" string and the server refusal cannot drift apart because
// both derive from one value (owner ruling 2026-08-06 — a bool + a separate announcement string is two
// sources of truth, and the text has already outlived the behaviour five times in one day).
public sealed record StudioNapProfile(
    string Name,
    string? StreetAddress,
    string? AddressLocality,
    string? Telephone,
    string? GoogleBusinessProfileUrl,
    // Trailing and defaulted to "open": every construction site that predates the gate (mostly component
    // tests fixturing an address, not the gate) keeps compiling as an ungated tenant, the correct default.
    bool IsBookingOpen = true,
    DateTimeOffset? BookingOpensAtUtc = null,
    // #4086 — the studio's brand mark, as the opaque media ref; the header composes `/media/{ref}`.
    // Trailing and defaulted for the same reason as the gate above.
    string? LogoRef = null,
    // #9977 — what the business markup adds to name, address and phone; one value for both pages that describe the studio.
    FlowOS.Web.SEO.StudioBusinessFacts? Business = null);

// #4087 — a practitioner's own upcoming bookable classes across every studio they teach at, for the
// public profile's "Sessions" list. TenantSlug/StudioName are joined here (not left to the caller) —
// GetPublicOpenSlotsHandler projects only a TenantId, and every other row on this page already needs
// the studio's slug to route into `/s/{slug}/book/{slotId}`.
public sealed record PublicPractitionerSessionDto(
    Guid SlotId,
    // #6676 — null for a studio-less (venue-less) session: no studio to name or route through.
    string? TenantSlug,
    string? StudioName,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    // #4903 — the session's own studio's trial-class offer (spec → Trial offer mark), resolved once
    // per distinct tenant among the batch rather than once per session. Disabled for a studio with no
    // configured policy. Trailing and defaulted so existing construction sites keep compiling.
    TrialClassPolicyResult? Trial = null,
    // #5030 — null = no price row, 0 = free, >0 = kopecks, read straight off PublicSlotDto.PriceKopecks.
    // Trailing and defaulted so existing construction sites keep compiling.
    long? PriceKopecks = null,
    // #10316 — "InPerson" | "Online" | "Hybrid", straight off PublicSlotDto.Format, so the profile's class markup says how the class is attended. Never the meeting link.
    string Format = "InPerson",
    // #10316 — the space's address, so the class's Place in the profile's markup has one (Google lists it for an Event). Null for a venue-less session or a space with none.
    string? StreetAddress = null,
    string? AddressLocality = null)
{
    // #6676 — a studio-less session books through the slug-less door, a studio one through its storefront.
    public string BookingHref => TenantSlug is null ? $"/events/{SlotId}/book" : $"/s/{TenantSlug}/book/{SlotId}";

    // #7319 3b-2 (D52-S3) — on the practitioner's own page a studio class books in the sheet over that page; the
    // studio-less door has its own page and keeps its address.
    public string BookingHrefOver(string profileSlug) =>
        TenantSlug is null ? BookingHref : $"/p/{Uri.EscapeDataString(profileSlug)}?book={SlotId}";
}

public interface IPublicScheduleClient
{
    Task<(string? StudioName, IReadOnlyList<AvailableSlotDto> Slots)> GetPublicClassesAsync(
        string tenantSlug, CancellationToken cancellationToken);

    // #4087 — cross-tenant by construction (GetPublicOpenSlotsHandler is platform-wide discovery, the
    // same read /discover uses): a practitioner's classes are not scoped to one studio.
    Task<IReadOnlyList<PublicPractitionerSessionDto>> GetUpcomingClassesByInstructorAsync(
        Guid instructorActorId, CancellationToken cancellationToken);

    // #2846 — the windowed, all-status public calendar read (agenda/week/month discovery). Unlike
    // GetPublicClassesAsync (available>0 only), returns BookingOpen + Cancelled slots with capacity +
    // booked count, so the view can show every capacity state.
    // #4903 — Trial carries the tenant's trial-class offer (Payments module), read once per page load
    // alongside the slots (spec → Trial offer mark). Disabled for a tenant with no configured policy.
    Task<(string? StudioName, IReadOnlyList<PublicClassSlot> Slots, TrialClassPolicyResult Trial)> GetPublicCalendarAsync(
        string tenantSlug, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    Task<PublicSlotLookup> GetSlotDetailAsync(
        string tenantSlug, Guid slotId, CancellationToken cancellationToken);

    Task<StudioNapProfile?> GetStudioNapProfileAsync(
        string tenantSlug, CancellationToken cancellationToken);

    // #5456 — the studio's own "Subscribe to calendar" link, reusing the Studio feed
    // (TenantFeedToken) the Settings surface already manages (ical-feed-blueprint.md § Public
    // surfacing on the studio discovery page). Deliberately resolves GetTenantFeedTokenForActorHandler
    // directly rather than depending on IPublicCalendarFeedClient (the Settings body's client, which
    // bundles Enable/Regenerate/Disable in the same interface) — an anonymous public page must have no
    // compile-time path to those, not merely an unexercised one. Null when the tenant does not resolve
    // or has not enabled its feed; this method never provisions a token.
    Task<string?> GetStudioFeedSubscribeUrlAsync(
        string tenantSlug, string webhookBaseUrl, CancellationToken cancellationToken);

    // #7573 (DEC-311 item 6, D36-K-P2) — the catalog's WHEN for a whole page of cards in one read: the two nearest bookable classes,
    // «Онлайн», «Є місця сьогодні» and, for a space let by the hour, today's free windows. Composition lives in Web; see CatalogScheduleReader.
    Task<CatalogSchedule> GetCatalogScheduleAsync(CatalogScheduleRequest request, CancellationToken cancellationToken);
}
