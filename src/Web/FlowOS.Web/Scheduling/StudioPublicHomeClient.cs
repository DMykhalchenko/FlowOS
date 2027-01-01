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
            await FlowOS.Web.SEO.StudioBusinessFactsReader.ReadAsync(sp, tenant, cancellationToken).ConfigureAwait(false),
            tenant.OperatingMode,
            await CatalogScheduleReader.RentalOfAsync(sp, tenant, now, cancellationToken).ConfigureAwait(false),
            conditionsRead.UnderNameKeys,
            tenant.Gallery.Count > 0 ? tenant.CoverFocusX : 0.5,
            tenant.Gallery.Count > 0 ? tenant.CoverFocusY : 0.5,
            (await FlowOS.Web.Shop.PublicShopClient.ShelfAsync(sp, tenant.Id, cancellationToken).ConfigureAwait(false)).Count > 0);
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
