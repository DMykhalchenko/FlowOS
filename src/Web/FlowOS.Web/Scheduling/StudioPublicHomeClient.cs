// SPDX-License-Identifier: Apache-2.0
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
using FlowOS.Web.Profile;
using Microsoft.Extensions.DependencyInjection;
using FlowOS.Web.People;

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
    double CoverFocusY = 0.5)
{
    public IReadOnlyList<string> UnderNameKeysOrEmpty => UnderNameKeys ?? [];

    // The counters of the tiles. Each is zero-safe, and a tile is drawn only when its section has something (D19-S2).
    public int PlanCount => Plans.Count;
    public int HallCount => HallsOrEmpty.Count;
    public int TeacherCount => Teachers.Count + RentingTeachersOrEmpty.Count;

    public IReadOnlyList<StudioPublicHall> HallsOrEmpty => Halls ?? [];

    // The «Зали в оренду» sheet and its tile exist when at least one hall is offered for rent.
    public bool HasHallsSheet => HallsOrEmpty.Count > 0;

    public IReadOnlyList<StudioPublicTeacher> RentingTeachersOrEmpty => RentingTeachers ?? [];
    public IReadOnlyList<StudioPublicNearby> NearbyOrEmpty => Nearby ?? [];

    // The «Умови» sheet and its tile exist when the studio declared amenities or something near it.
    public bool HasConditionsSheet => Conditions is { Groups.Count: > 0 } || NearbyOrEmpty.Count > 0;
    public IReadOnlyList<string> GalleryImagesOrEmpty => GalleryImages ?? [];
    public IReadOnlyList<StudioPublicSocialLink> SocialLinksOrEmpty => SocialLinks ?? [];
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

public sealed class StudioPublicHomeClient : IStudioPublicHomeClient
{
    // The window the "nearest" rows are drawn from. Same 14 days GetPublicClassesAsync uses, so the front
    // door and the class list cannot disagree about what "open right now" means.
    private static readonly TimeSpan UpcomingWindow = TimeSpan.FromDays(14);

    // ADR-0014 (#2454/#3152): one child scope per operation, never constructor-injected repositories —
    // a Blazor circuit shares one DbContext across every component on screen, and overlapping reads on it
    // throw (#2453). Everything this call composes resolves from the SAME scope, so the tenant lookup and
    // the reads that follow it share one context within the call.
    private readonly IServiceScopeFactory _scopeFactory;

    public StudioPublicHomeClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<PublicSpaceStatus?> GetSpaceStatusAsync(string tenantSlug, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(tenantSlug))
            return null;

        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var tenant = await sp.GetRequiredService<ITenantRepository>()
            .FindBySlugAsync(tenantSlug, cancellationToken).ConfigureAwait(false);
        if (tenant is not { Status: TenantStatus.Suspended })
            return null;

        // A review account's studio does not exist for anybody but that account (DEC-401), suspended or not.
        if (await sp.GetRequiredService<FlowOS.Modules.Platform.Application.Tenants.IWithheldTenants>().IsWithheldAsync(tenant.Id, cancellationToken).ConfigureAwait(false))
            return null;

        return new PublicSpaceStatus(tenant.Name, tenant.Telephone, tenant.StreetAddress, tenant.AddressLocality, tenant.AddressNote);
    }

    public async Task<StudioPublicHome?> GetAsync(string tenantSlug, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(tenantSlug))
            return null;

        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var tenant = await sp.GetRequiredService<ITenantRepository>()
            .FindBySlugAsync(tenantSlug, cancellationToken).ConfigureAwait(false);

        // Anything but Active is the public 404 above. Reading this as "show a maintenance page" would
        // disclose that the tenant exists, which is exactly what the one-message rule forbids.
        if (tenant is null || tenant.Status != TenantStatus.Active)
            return null;

        var bookings = sp.GetRequiredService<IBookingRepository>();
        var now = DateTimeOffset.UtcNow;

        var slots = await sp.GetRequiredService<GetAvailableSlotsHandler>().HandleAsync(
            new GetAvailableSlotsQuery(tenant.Id, now, now + UpcomingWindow),
            id => bookings.CountConfirmedForSlotAsync(tenant.Id, new SlotId(id), cancellationToken),
            cancellationToken).ConfigureAwait(false);

        var teachers = await sp.GetRequiredService<GetStudioInstructorsHandler>()
            .HandleAsync(new GetStudioInstructorsQuery(tenant.Id), cancellationToken).ConfigureAwait(false);

        // #9975, DEC-139 — a teacher hidden everywhere (an account lock) is on no public teacher list. A roster person with no linked account has no actor to hide and stays; a projection that is not seeded
        // hides every linked person (fail closed).
        var hiddenEverywhere = await sp.GetRequiredService<ISchedulingHiddenActors>()
            .GetAsync(HidingLevels.Everywhere, cancellationToken).ConfigureAwait(false);
        teachers = [.. teachers.Where(t => t.LinkedActorId is not { } linked || !hiddenEverywhere.Hides(new PlatformActorId(linked)))];

        // #7406, DEC-238 item 9 / DEC-258 — «Викладачі» names a person with an account, and a roster person without one only when the host switched «Показувати на сторінці» on; an instructor is a name, never a link.
        teachers = [.. teachers.Where(t => t.LinkedActorId is not null || t.ShowOnPublicPage)];

        var practitioners = sp.GetRequiredService<IPractitionerProfileRepository>();

        // #5537 — a LINKED instructor's face is the PERSON'S (FlowOSUser.AvatarRef, #2681 "одне
        // обличчя"), and this row had no source for it: it passed StudioInstructor.AvatarUrl straight
        // through, which is the photo a studio uploads BY HAND for a placeholder — someone on the roster
        // with no FlowOS account (#3336). So a real teacher who had uploaded their own photo showed the
        // generated initial disc here while /p/{slug} showed their face, and the only way to fix it from
        // the studio side was to upload a SECOND, tenant-side copy — which is exactly the parallel face
        // #2681 removed.
        //
        // Resolved in the Web layer by actor id, the same seam and the same reason
        // PractitionerPublicProfilePage uses (Scheduling does not reference Platform, and this client is
        // already where the two are allowed to meet). GetManyAsync, not one call per row: #2681 added it
        // for precisely this shape.
        var linkedActorIds = teachers
            .Where(t => t.LinkedActorId is not null)
            .Select(t => new PlatformActorId(t.LinkedActorId!.Value))
            .ToList();

        var personAvatars = linkedActorIds.Count == 0
            ? new Dictionary<Guid, string>()
            : (IReadOnlyDictionary<Guid, string>)await sp.GetRequiredService<IPersonAvatarClient>()
                .GetManyAsync(linkedActorIds, cancellationToken).ConfigureAwait(false);

        var publicTeachers = new List<StudioPublicTeacher>(teachers.Count);
        foreach (var t in teachers)
        {
            string? profileSlug = null;
            if (t.LinkedActorId is { } linkedActorId)
            {
                var profile = await practitioners
                    .FindByActorAsync(new PlatformActorId(linkedActorId), cancellationToken).ConfigureAwait(false);
                if (profile is { IsLinkable: true })
                    profileSlug = profile.Slug.Value;
            }

            // The person's own face WINS over a tenant-side one when both exist — that is what "one
            // face" means, and a studio's older upload for someone who has since joined must not
            // outrank the face that person maintains. A placeholder keeps AvatarUrl, unchanged: it has
            // no person to have a face. Both fall back to the generated initial disc, which is a
            // complete rendering rather than a slot awaiting an upload.
            //
            // GetManyAsync returns a media REF; this DTO carries a rendered path, per the canon note
            // (docs/ui/pages/s/[Slug]/spec.md → «the avatar slot»: "no ref-to-URL composition happens"
            // in the page). So the composition happens here, where AvatarUrl's own already did.
            var avatarUrl = t.LinkedActorId is { } actorId && personAvatars.TryGetValue(actorId, out var personRef)
                ? $"/media/{personRef}"
                : t.AvatarUrl;

            publicTeachers.Add(new StudioPublicTeacher(t.Id, t.DisplayName, t.LinkedActorId, avatarUrl, profileSlug));
        }

        // #6793 — the teachers who RENT a hall here, and the names of rented classes. Both come from
        // practitioner profiles by actor id; only an Active profile is public, so only an Active one names
        // anybody (the same gate the own-teacher link above uses).
        var ownTeacherActorIds = teachers
            .Where(t => t.LinkedActorId is not null)
            .Select(t => t.LinkedActorId!.Value)
            .ToHashSet();

        var liveRenterActorIds = (await sp.GetRequiredService<IHostLeaseRepository>()
                .ListForStudioAsync(tenant.Id, cancellationToken).ConfigureAwait(false))
            .Where(l => l.IsLiveAt(now))
            .Select(l => l.GranteeActorId.Value)
            .Distinct()
            .ToList();

        // #9278 — no row cap: the seven-day strip and the «Розклад» count read their days from this list, so a cap at five
        // left every day after the fifth class empty. The full list stays on /s/{Slug}/classes; here the window bounds it.
        var shownSlots = slots.OrderBy(s => s.StartUtc).ThenBy(s => s.Id).ToList(); // #11449 — the id keeps classes of one start in one order

        var practitionerOwnerIds = shownSlots
            .Where(s => s.InstructorName is null && s.PractitionerOwnerId is not null)
            .Select(s => s.PractitionerOwnerId!.Value);

        var profilesByActor = new Dictionary<Guid, PractitionerProfile>();
        foreach (var actorId in liveRenterActorIds.Concat(practitionerOwnerIds).Distinct())
        {
            var profile = await practitioners
                .FindByActorAsync(new PlatformActorId(actorId), cancellationToken).ConfigureAwait(false);
            if (profile is { IsLinkable: true } && !hiddenEverywhere.Hides(new PlatformActorId(actorId)))
                profilesByActor[actorId] = profile;
        }

        // A renter who is ALSO a linked roster instructor is the studio's own teacher and is listed once, there.
        var renterActorIds = liveRenterActorIds
            .Where(id => profilesByActor.ContainsKey(id) && !ownTeacherActorIds.Contains(id))
            .ToList();

        var renterAvatars = renterActorIds.Count == 0
            ? new Dictionary<Guid, string>()
            : (IReadOnlyDictionary<Guid, string>)await sp.GetRequiredService<IPersonAvatarClient>()
                .GetManyAsync(renterActorIds.Select(id => new PlatformActorId(id)).ToList(), cancellationToken)
                .ConfigureAwait(false);

        var rentingTeachers = renterActorIds
            .Select(id => profilesByActor[id])
            .ByName(p => p.DisplayName, p => p.ActorId.Value) // #11449 — a teacher with no name last; two of one name keep one order
            .Select(p => new StudioPublicTeacher(
                p.ActorId.Value, p.DisplayName, p.ActorId.Value,
                renterAvatars.TryGetValue(p.ActorId.Value, out var avatarRef) ? $"/media/{avatarRef}" : null,
                p.Slug.Value))
            .ToList();

        // #3730 — unpaged, deliberately: a plan catalog is authored, not unbounded like the schedule, so
        // this region takes no Take(n) (spec → Абонементи, "Bounded by authorship, not by a page size").
        var plans = await sp.GetRequiredService<GetMembershipPlansHandler>().HandleAsync(
            new GetMembershipPlansQuery(tenant.Id, ActiveOnly: true), cancellationToken).ConfigureAwait(false);

        // #4903 — the trial-class offer mark (spec → Розклад addendum). Read once for the whole page,
        // same "one tenant, one lookup" shape the class-card surface uses.
        var trial = await sp.GetRequiredService<GetTrialClassPolicyQueryHandler>().HandleAsync(
            new GetTrialClassPolicyQuery(tenant.Id), cancellationToken).ConfigureAwait(false);

        // #5453/#5501 — the Gallery region. The studio's own curated photos (Tenant.Gallery) come
        // first, then each hall's own photo — see the GalleryImages doc comment above for why both
        // sources are composed rather than one replacing the other.
        var halls = await sp.GetRequiredService<GetHallsHandler>().HandleAsync(
            new GetHallsQuery(tenant.Id), cancellationToken).ConfigureAwait(false);
        var galleryImages = tenant.Gallery.Select(g => $"/media/{g.Key}")
            .Concat(halls.Where(h => h.PhotoUrl is not null).Select(h => h.PhotoUrl!))
            .ToList();

        var conditionsRead = await ComposeConditionsAsync(sp, tenant.Id, cancellationToken).ConfigureAwait(false);

        return new StudioPublicHome(
            tenant.Name,
            tenant.Slug,
            tenant.StreetAddress,
            tenant.AddressLocality,
            tenant.Telephone,
            tenant.GoogleBusinessProfileUrl,
            shownSlots
                .Select(s => s.InstructorName is null && s.PractitionerOwnerId is { } owner && profilesByActor.TryGetValue(owner, out var ownerProfile)
                    ? s with { InstructorName = ownerProfile.DisplayName }
                    : s)
                .ToList(),
            publicTeachers,
            plans,
            tenant.IsBookingOpen(now),
            tenant.BookingOpensAtUtc,
            tenant.LogoRef,
            trial,
            tenant.About?.Text,
            galleryImages,
            tenant.SocialLinks.Select(l => new StudioPublicSocialLink(l.Network.ToString(), l.Url)).ToList(),
            tenant.Id.Value,
            rentingTeachers,
            conditionsRead.Conditions,
            await ComposeNearbyAsync(sp, tenant.Id, cancellationToken).ConfigureAwait(false),
            await ComposeHallsAsync(sp, tenant.Id, halls, cancellationToken).ConfigureAwait(false),
            tenant.Accent?.Hex,
            tenant.Accent?.InkHex,
            tenant.AddressNote,
            await FlowOS.Web.SEO.StudioBusinessFacts.ReadAsync(sp, tenant, cancellationToken).ConfigureAwait(false),
            tenant.OperatingMode,
            await CatalogScheduleReader.RentalOfAsync(sp, tenant, now, cancellationToken).ConfigureAwait(false),
            conditionsRead.UnderNameKeys,
            tenant.Gallery.Count > 0 ? tenant.CoverFocusX : 0.5,
            tenant.Gallery.Count > 0 ? tenant.CoverFocusY : 0.5);
    }

    // #8485 — the halls for rent. The searcher is nobody (an anonymous visitor): «безкоштовно для мене» is not drawn on the public page.
    private static async Task<IReadOnlyList<StudioPublicHall>> ComposeHallsAsync(
        IServiceProvider sp, TenantId tenantId, IReadOnlyList<HallDto> halls, CancellationToken cancellationToken)
    {
        var offered = await sp.GetRequiredService<ListOfferedHallsHandler>()
            .HandleAsync(new ListOfferedHallsQuery(tenantId, PlatformActorId.From(Guid.Empty)), cancellationToken).ConfigureAwait(false);
        return StudioPublicHall.Compose(halls, offered);
    }

    // DEC-371 — «Поруч» holds only external places; a row naming a kind that no longer exists was dropped when it was read.
    private static async Task<IReadOnlyList<StudioPublicNearby>> ComposeNearbyAsync(
        IServiceProvider sp, TenantId tenantId, CancellationToken cancellationToken)
    {
        var nearby = await sp.GetRequiredService<GetPlaceNearbyHandler>()
            .HandleAsync(new GetPlaceNearbyQuery(tenantId), cancellationToken).ConfigureAwait(false);

        return nearby.Nearby
            .Where(n => n.Metres is not null)
            .Select(n => new StudioPublicNearby(n.Kind, n.Metres!.Value))
            .ToList();
    }

    // D48-A6 — grouped as the catalogue declares them. The catalogue names the system entries; an owner's own
    // entry is text and carries a small «своє» label in the page. «Немає» is computed only for «Доступність»
    // and only when the owner declared at least one accessibility item (system or own): a studio that ticked
    // only «Душ» has said nothing about access, and «немає: ліфт» would be a claim it never made.
    // One resolver for «Умови» and for the class sheet's badges: GetPlaceConditionsHandler (Application) does the
    // grouping, the culture, «немає:» and the own-amenity fallback; this only maps its values to the page's types.
    private static async Task<(StudioPublicConditions? Conditions, IReadOnlyList<string> UnderNameKeys)> ComposeConditionsAsync(
        IServiceProvider sp, TenantId tenantId, CancellationToken cancellationToken)
    {
        var conditions = await sp.GetRequiredService<GetPlaceConditionsHandler>()
            .HandleAsync(
                new GetPlaceConditionsQuery(
                    tenantId, System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName),
                cancellationToken).ConfigureAwait(false);

        var underNameKeys = conditions.UnderNameKeys ?? [];
        var groups = conditions.Groups.Count == 0
            ? null
            : new StudioPublicConditions(conditions.Groups
                .Select(g => new StudioPublicConditionGroup(
                    g.Key,
                    g.Name,
                    g.Items.Select(i => new StudioPublicConditionItem(
                        i.Key, i.Name, i.IsOwn, i.Hours, i.Floor, i.Choice, i.ShelterWhere, i.ShelterMinutes,
                        i.ShelterOutcome, i.ShelterTransferAfterMinutes, i.ShelterNote)).ToList(),
                    g.Missing))
                .ToList());
        return (groups, underNameKeys);
    }
}
