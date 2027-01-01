// SPDX-License-Identifier: Apache-2.0
using System.Text.Json.Serialization;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Scheduling.Application.Hiding;
using FlowOS.Modules.Scheduling.Application.Queries;

namespace FlowOS.Web.Scheduling;

// #3629 — the read model behind `/s/{Slug}`, the studio's public front door.
//
// It is assembled HERE, in the Web layer, and not in a module: the page needs Platform (the tenant's
// name, locality, phone) and Scheduling (its teachers and nearest open classes) in one view, and those
// two must not meet at the database level — the same rule `/p/{slug}` obeys and the reason
// PublicScheduleClient exists at all (#1904).
//
// #3728 — ProfileSlug is Practitioner's, resolved here for the same reason: a teacher only links to
// `/p/{slug}` when their profile is Active (discoverable), same gate `GetPublicProfileBySlugQuery`
// enforces — a Draft/Suspended profile stays a plain name, exactly like an unlinked instructor.
public sealed record StudioPublicTeacher(Guid Id, string DisplayName, Guid? LinkedActorId, string? AvatarUrl, string? ProfileSlug);

// #3745 — IsBookingOpen/BookingOpensAtUtc, same pair PublicScheduleClient's StudioNapProfile carries: one
// field behind the front door's honest string and its dropped booking links, so a moved gate date cannot
// leave the two disagreeing.
// #3740 — Абонементи. MembershipPlanDto (Memberships.Application) reused as-is, the same composition-root
// posture as AvailableSlotDto/StudioPublicTeacher above — this record already carries exactly what
// page-canon §6d's row grammar shows (Name, VisitCount, IsUnlimited, ValidityDays, PriceKopecks) and
// nothing this page must not show (no copy field, no recommended-plan notion — spec → Абонементи).
public sealed record StudioPublicHome(
    string Name,
    string Slug,
    string? StreetAddress,
    string? AddressLocality,
    string? Telephone,
    string? GoogleBusinessProfileUrl,
    IReadOnlyList<AvailableSlotDto> UpcomingSlots,
    IReadOnlyList<StudioPublicTeacher> Teachers,
    IReadOnlyList<MembershipPlanDto> Plans,
    bool IsBookingOpen = true,
    DateTimeOffset? BookingOpensAtUtc = null,
    // #4086 — the studio's brand mark, as the opaque media ref. Null is the ordinary case and renders the
    // generated initial disc; the page composes `/media/{ref}` at the render boundary. Appended with a
    // default at the tail, per this file's own convention, so existing construction sites keep compiling.
    string? LogoRef = null,
    // #4903 — the tenant's trial-class offer (Payments module), composed here rather than joined at the
    // database level, same posture as Plans/Teachers above. Null (the default, so existing construction
    // sites keep compiling) reads the same as a disabled policy — a tenant that never configured one, or
    // a construction site that never asked — GetTrialClassPolicyQuery's own remark: absence means no
    // offer, not "ask again".
    TrialClassPolicyResult? Trial = null,
    // #5447 — the studio's own words about what this place is (`Tenant.About`). Null is the ordinary
    // state and renders no region at all; appended with a default at the tail, per this file's own
    // convention, so existing construction sites keep compiling.
    string? About = null,
    // #5453/#5501 — the studio's own published images (spec → Gallery). Two sources, concatenated:
    // `Tenant.Gallery` (the studio's own curated photos, added #5501 because a one-hall studio was
    // structurally capped at ONE image when `Hall.PhotoUrl` was the only source) first, then
    // `Hall.PhotoUrl` — the real rooms the front door's own language asks for ("the real room, the
    // real people, the real schedule"), already a render-ready "/media/{ref}" src (#3328), the same
    // shape GetAvailableSlotsQuery.HallPhotoUrlsAsync composes for slot cards. One entry per hall that
    // has a photo; a hall with none contributes nothing, and a studio with neither a curated gallery
    // nor a photographed hall renders no region — same absence rule every other optional region on
    // this page follows. Nullable, not an empty-default list, to match this record's own convention
    // for a trailing optional (About, Trial, LogoRef above) — a positional default must be a
    // compile-time constant, which a collection literal is not.
    IReadOnlyList<string>? GalleryImages = null,
    // #5499 — the studio's own accounts elsewhere (Hero region, spec → Соцмережі). Empty for every
    // tenant until it sets one; appended with a default at the tail, per this record's own convention,
    // so existing construction sites keep compiling.
    IReadOnlyList<StudioPublicSocialLink>? SocialLinks = null,
    // #6668 — the tenant's id, so the page can offer «Стежити» (the studio-follow moved here from EventDetail's
    // header). Appended with a default at the tail, per this record's own convention; it is the same id every
    // other public read of the studio already resolves, and exposes nothing the slug did not.
    Guid? TenantId = null,
    // #6793 — teachers who rent one of this studio's halls under a LIVE HostLease, shown beside its own
    // teachers. A display rule, not roster membership (DEC-094/#6678): none of these is a StudioInstructor.
    // Id is the renter's PlatformActorId. Appended with a default at the tail, per this record's own
    // convention, so existing construction sites keep compiling.
    IReadOnlyList<StudioPublicTeacher>? RentingTeachers = null,
    // #7666 / D48-A6 — the studio's amenities as the visitor reads them. Null (the default, so existing
    // construction sites keep compiling) and a studio that declared nothing both draw no region.
    StudioPublicConditions? Conditions = null,
    // #8390 — «Поруч» of the «Умови» sheet (D19-R5). Null reads as nothing declared, so existing construction sites keep compiling.
    IReadOnlyList<StudioPublicNearby>? Nearby = null,
    // #8485 — the halls the studio offers for rent, as the visitor reads them (board SpaceHalls). Null reads as none, so existing
    // construction sites keep compiling.
    IReadOnlyList<StudioPublicHall>? Halls = null,
    // #7439, DEC-259 / D52-P4 — the accent of the space (`#rrggbb`) and the ink its key's text has (`#f8f3ea` or `#181712`, whichever holds AA on it). Null = the space chose none, and the
    // page keeps the colours it has; it paints only the main booking key. Appended with a default at the tail, per this record's own convention.
    string? AccentHex = null,
    string? AccentInkHex = null,
    // D52-P8, #7444 — «Уточнення» of the address (floor, yard, entrance), shown after the address on the space's public lines; null is none.
    string? AddressNote = null,
    // #9977 — what the business markup adds to name, address and phone; the same value /s/{slug}/classes carries, so one business is one entity on both pages.
    FlowOS.Web.SEO.StudioBusinessFacts? Business = null,
    // #7406, DEC-238 item 11 — how the space works (D19-S1) and, for a space that lets hours, what is free today and from what price (D19-S7). Null `Rental` is «no halls to let», or an own-schedule space.
    OperatingMode OperatingMode = OperatingMode.Rental,
    CatalogRental? Rental = null,
    // D19-S3, #10444 — the keys of the line under the name of the space, in the order the host chose; null reads as none chosen.
    IReadOnlyList<string>? UnderNameKeys = null,
    // D52-G1, DEC-424 — where the cover (the FIRST of GalleryImages) is cropped around. It is the point of the space's OWN first photo: with an empty gallery the first image is a hall's photo, which has no point, so the centre stands.
    double CoverFocusX = 0.5,
    double CoverFocusY = 0.5,
    // #14026 — the space has goods on its public shelf, so its page leads to /s/{slug}/shop (boards SpacePublicShop, DeskSpacePublicShop). The shelf is the one the shop page draws.
    bool HasShop = false)
{
    [JsonIgnore] public IReadOnlyList<string> UnderNameKeysOrEmpty => UnderNameKeys ?? [];

    // The counters of the tiles. Each is zero-safe, and a tile is drawn only when its section has something (D19-S2).
    [JsonIgnore] public int PlanCount => Plans.Count;
    [JsonIgnore] public int HallCount => HallsOrEmpty.Count;
    [JsonIgnore] public int TeacherCount => Teachers.Count + RentingTeachersOrEmpty.Count;

    [JsonIgnore] public IReadOnlyList<StudioPublicHall> HallsOrEmpty => Halls ?? [];

    // The «Зали в оренду» sheet and its tile exist when at least one hall is offered for rent.
    [JsonIgnore] public bool HasHallsSheet => HallsOrEmpty.Count > 0;

    [JsonIgnore] public IReadOnlyList<StudioPublicTeacher> RentingTeachersOrEmpty => RentingTeachers ?? [];
    [JsonIgnore] public IReadOnlyList<StudioPublicNearby> NearbyOrEmpty => Nearby ?? [];

    // The «Умови» sheet and its tile exist when the studio declared amenities or something near it.
    [JsonIgnore] public bool HasConditionsSheet => Conditions is { Groups.Count: > 0 } || NearbyOrEmpty.Count > 0;
    [JsonIgnore] public IReadOnlyList<string> GalleryImagesOrEmpty => GalleryImages ?? [];
    [JsonIgnore] public IReadOnlyList<StudioPublicSocialLink> SocialLinksOrEmpty => SocialLinks ?? [];
}

// #5499 — `Network` is the SocialNetwork member NAME, not its ordinal, same reason the stored column is:
// the canon order this list arrives in may gain a member without renumbering what is already stored.
public sealed record StudioPublicSocialLink(string Network, string Url);

// #7666 / D48-A6 — the «Умови» region. `Name` is already the viewer's-culture name from the catalogue (or the
// owner's own text); Detail* are the owner's values, rendered by the page with its own words.
public sealed record StudioPublicConditionItem(
    string Key,
    string Name,
    bool IsOwn,
    int? Hours = null,
    int? Floor = null,
    string? Choice = null,
    string? ShelterWhere = null,
    int? ShelterMinutes = null,
    // D16-S4 (DEC-359) — what the space does with a class when an alarm sounds: the outcome by NAME and, for
    // «Пауза й укриття» only, the threshold after which the class is moved. The «Умови» sheet draws them.
    string? ShelterOutcome = null,
    int? ShelterTransferAfterMinutes = null,
    // The owner's own words for the alarm (up to 300 characters, DEC-359) — drawn under the rule on the «Умови» sheet.
    string? ShelterNote = null);

// #8485 — one hall a studio offers for rent: what its public sheet draws (SpaceHalls). The terms are the ones a rental request is held to
// (ListOfferedHallsHandler decides which halls are offered); nothing here says who rents it or why an hour is busy.
public sealed record StudioPublicHall(
    Guid HallId,
    string Name,
    int Seats,
    long HourPriceKopecks,
    long EveningPriceKopecks,
    ConfirmationMode Confirmation,
    int FreeCancelHours,
    string? PhotoUrl = null)
{
    // Halls that are offered, in the studio's own hall order, each with its name and seats; an offered id the studio no longer lists is dropped.
    public static IReadOnlyList<StudioPublicHall> Compose(IReadOnlyList<HallDto> halls, IReadOnlyList<OfferedHall> offered)
    {
        var byId = offered.ToDictionary(o => o.HallId);
        return
        [
            .. halls
                .Where(h => byId.ContainsKey(h.Id))
                .Select(h => (Hall: h, Terms: byId[h.Id]))
                .Select(x => new StudioPublicHall(
                    x.Hall.Id, x.Hall.Name, x.Hall.Capacity, x.Terms.HourPriceKopecks, x.Terms.EveningPriceKopecks,
                    x.Terms.Confirmation, x.Terms.FreeCancelHours, x.Hall.PhotoUrl)),
        ];
    }
}

// D16-S3 / DEC-371 — one external place near the studio, by the kind's NAME. Only the metro today; a distance in metres.
public sealed record StudioPublicNearby(string Kind, int Metres);

public sealed record StudioPublicConditionGroup(
    string Key,
    string Name,
    IReadOnlyList<StudioPublicConditionItem> Items,
    IReadOnlyList<string> Missing);

public sealed record StudioPublicConditions(IReadOnlyList<StudioPublicConditionGroup> Groups);

/// <summary>
/// D32-K-E3 (DEC-292, #7532) — what a visitor is told about a SUSPENDED space: its name and the contacts the home already shows to anyone. Never the reason, never anything of the owner or the money.
/// </summary>
public sealed record PublicSpaceStatus(string Name, string? Telephone, string? StreetAddress, string? AddressLocality, string? AddressNote);

public interface IStudioPublicHomeClient
{
    // D32-K-E3 (#7532): the one exception to the single null below — a space whose status is Suspended is told to its visitor on its home. Null for every other case (an active space is read by GetAsync;
    // a deactivated one, an unknown slug and a withheld review account stay the public 404).
    Task<PublicSpaceStatus?> GetSpaceStatusAsync(string tenantSlug, CancellationToken cancellationToken) => Task.FromResult<PublicSpaceStatus?>(null);

    // Returns null for every reason a visitor is not owed a page — no such slug, suspended, deactivated.
    // ONE null, deliberately: the spec's required-states table makes the studio 404 a *public* 404, so the
    // caller cannot tell "no such studio" from "a studio that is not there right now", and neither can a
    // stranger probing slugs.
    Task<StudioPublicHome?> GetAsync(string tenantSlug, CancellationToken cancellationToken);
}
