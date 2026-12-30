// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Application.Hiding;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Web.Attendance;
using FlowOS.Web.Booking;
using FlowOS.Web.Memberships;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Profile;
using FlowOS.Web.Student;
using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.People;

// SCOPE ISOLATION (ADR-0014, #2453) — every operation resolves its handlers from a fresh DI child scope.
public sealed class MyTeachersClient : IMyTeachersClient
{
    private static readonly string Confirmed = BookingStatus.Confirmed.ToString();

    private readonly IServiceScopeFactory _scopeFactory;

    public MyTeachersClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<MyTeachersDto> GetAsync(PlatformActorId studentId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var teacherIds = await sp.GetRequiredService<GetTeachersWithOpenChannelForStudentHandler>()
            .HandleAsync(new GetTeachersWithOpenChannelForStudentQuery(studentId), cancellationToken).ConfigureAwait(false);
        var profile = await sp.GetRequiredService<GetStudentProfileHandler>()
            .HandleAsync(new GetStudentProfileQuery(studentId), cancellationToken).ConfigureAwait(false);

        // The value is the account's own (DEC-391): AspNetUsers.Id is the platform actor id. A channel is shown only while the
        // student shares it, so «Безпека» is the single place that decides what a teacher can ever be shown.
        var account = await sp.GetRequiredService<UserManager<FlowOSUser>>()
            .FindByIdAsync(studentId.Value.ToString()).ConfigureAwait(false);
        var phone = profile is { ShareContactPhone: true } ? account?.PhoneNumber : null;
        var email = profile is { ShareContactEmail: true } ? account?.Email : null;

        var reads = sp.GetRequiredService<GetStudentContactForTeacherHandler>();
        var practitioners = sp.GetRequiredService<IPractitionerClient>();
        var faces = await sp.GetRequiredService<IPersonAvatarClient>()
            .GetManyAsync([.. teacherIds], cancellationToken).ConfigureAwait(false);

        var now = sp.GetRequiredService<TimeProvider>().GetUtcNow();
        var people = sp.GetRequiredService<IPeopleClient>();
        var teachers = new List<MyTeacherRowDto>(teacherIds.Count);
        foreach (var teacher in teacherIds.DistinctBy(t => t.Value))
        {
            var visible = await reads.HandleAsync(new GetStudentContactForTeacherQuery(teacher, studentId), cancellationToken).ConfigureAwait(false);
            var profileOfTeacher = await practitioners.GetOwnProfileAsync(teacher, cancellationToken).ConfigureAwait(false);
            var next = await people.GetTeacherStudentNextClassAsync(teacher, studentId, now, cancellationToken).ConfigureAwait(false);
            teachers.Add(new MyTeacherRowDto(
                teacher, profileOfTeacher?.DisplayName ?? string.Empty, MediaUrlOf(faces.GetValueOrDefault(teacher.Value)),
                phone, email,
                PhoneVisible: visible.Phone && phone is not null, EmailVisible: visible.Email && email is not null,
                Disciplines: [.. (profileOfTeacher?.Disciplines ?? []).Select(d => d.Name)],
                NextClassUtc: next?.StartUtc, NextClassTitle: next?.Title, NextSlotId: next?.SlotId, NextClassPlace: next?.Place, NextClassOnline: next?.Online ?? false));
        }

        if (sp.GetRequiredService<IReleaseFlagGate>().IsEnabled(ReleaseFlags.FeedNextClass))
            teachers.AddRange(await TaughtInASpaceAsync(sp, studentId, teacherIds, now, cancellationToken).ConfigureAwait(false));

        // A space is listed only where a CRM Client is linked to this person: a booking on a practitioner's own slot
        // creates the teacher's edge and no Client at the place's tenant (DEC-276), so a rented slot shows the teacher.
        var clients = await sp.GetRequiredService<IClientRepository>()
            .GetByLinkedActorAcrossTenantsAsync(studentId, cancellationToken).ConfigureAwait(false);
        var tenants = sp.GetRequiredService<ITenantRepository>();
        var spaces = new List<MySpaceRowDto>();
        foreach (var tenantId in clients.Select(c => c.TenantId).Distinct())
        {
            var tenant = await tenants.FindAsync(tenantId, cancellationToken).ConfigureAwait(false);
            if (tenant is not null)
                spaces.Add(new MySpaceRowDto(tenantId.Value, tenant.Name, tenant.Slug, PlaceOf(tenant, sp.GetService<ICityReference>()), tenant.LogoRef));
        }

        // D52-V1: the same rule a space's client card reads (no profile yet: the phone, as before the switch).
        SpacesSeeDto? spacesSee = null;
        if (sp.GetRequiredService<IReleaseFlagGate>().IsEnabled(ReleaseFlags.AccountSpaceContactSharing))
        {
            var permission = await sp.GetRequiredService<GetStudentContactForSpaceHandler>()
                .HandleAsync(new GetStudentContactForSpaceQuery(studentId), cancellationToken).ConfigureAwait(false);
            spacesSee = new SpacesSeeDto(
                permission.Phone && !string.IsNullOrEmpty(account?.PhoneNumber),
                permission.Email && !string.IsNullOrEmpty(account?.Email));
        }

        // #11449 — the repositories return no order: teachers by the name read on the row, spaces by theirs; a teacher with no profile name last.
        return new MyTeachersDto(
            [.. teachers.ByName(t => t.DisplayName, t => t.ActorId.Value)],
            [.. spaces.ByName(s => s.Name, s => s.TenantId)],
            spacesSee);
    }

    // D52-X108: whoever taught a class the student attended in a space. No link means no contact (DEC-283): the row opens the teacher's public card.
    // A teacher the student has an edge with is left out, open or closed: a closed one was taken off the list by the student.
    private static async Task<IReadOnlyList<MyTeacherRowDto>> TaughtInASpaceAsync(
        IServiceProvider sp, PlatformActorId studentId, IReadOnlyList<PlatformActorId> linked, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var history = await sp.GetRequiredService<IStudentBookingClient>().GetBookingHistoryAsync(studentId, cancellationToken).ConfigureAwait(false);
        var taught = history
            .Where(b => b.Status == Confirmed && !b.SlotCancelled && b.EndUtc <= now && b.InstructorActorId is { } teacher
                && teacher != studentId.Value && linked.All(l => l.Value != teacher))
            .OrderByDescending(b => b.EndUtc)
            .ToList();
        if (taught.Count == 0)
            return [];

        var attended = await sp.GetRequiredService<ISlotAttendanceProjectionClient>().OfAsync(studentId, taught, cancellationToken).ConfigureAwait(false);
        var edges = sp.GetRequiredService<IEdgeRepository>();
        var profiles = sp.GetRequiredService<IPractitionerProfileRepository>();
        var hidden = await HiddenEverywhereAsync(sp, cancellationToken).ConfigureAwait(false);
        var people = sp.GetRequiredService<IPeopleClient>();
        var latest = attended.DistinctBy(b => b.InstructorActorId).ToList();
        var faces = await sp.GetRequiredService<IPersonAvatarClient>()
            .GetManyAsync([.. latest.Select(b => new PlatformActorId(b.InstructorActorId!.Value))], cancellationToken).ConfigureAwait(false);

        var rows = new List<MyTeacherRowDto>(latest.Count);
        foreach (var booking in latest)
        {
            var teacher = new PlatformActorId(booking.InstructorActorId!.Value);
            if (await edges.FindTeacherEdgeAsync(teacher, studentId, cancellationToken).ConfigureAwait(false) is not null)
                continue;

            var page = await PublicPageOfAsync(profiles, hidden, teacher, cancellationToken).ConfigureAwait(false);
            var next = await people.GetTeacherStudentNextClassAsync(teacher, studentId, now, cancellationToken).ConfigureAwait(false);
            rows.Add(new MyTeacherRowDto(
                teacher, page?.DisplayName is { Length: > 0 } name ? name : booking.InstructorDisplayName, MediaUrlOf(faces.GetValueOrDefault(teacher.Value)),
                DisclosedPhone: null, DisclosedEmail: null, PhoneVisible: false, EmailVisible: false,
                Disciplines: [.. (page?.Disciplines ?? []).Select(d => d.Name)],
                NextClassUtc: next?.StartUtc, NextClassTitle: next?.Title, NextSlotId: next?.SlotId, NextClassPlace: next?.Place, NextClassOnline: next?.Online ?? false,
                ViaSpace: booking.TenantName, Slug: page?.Slug.Value));
        }

        return rows;
    }

    // A stored district counts only while it is on the list of the city the address names now.
    private static string? PlaceOf(Tenant tenant, ICityReference? cities)
    {
        if (cities is null || !cities.TryResolveLocality(tenant.AddressLocality, out var city) || !city.TryGetDistrict(tenant.AddressDistrict, out var district))
            return string.IsNullOrWhiteSpace(tenant.AddressLocality) ? null : tenant.AddressLocality;

        return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "uk" ? district.NameUk : district.NameEn ?? district.NameUk;
    }

    public async Task<MyTeacherCardDto> GetCardAsync(PlatformActorId studentId, PlatformActorId teacherId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var acts = await sp.GetRequiredService<GetStudentActsWithTeacherHandler>()
            .HandleAsync(new GetStudentActsWithTeacherQuery(teacherId, studentId), cancellationToken).ConfigureAwait(false);
        var sold = await sp.GetRequiredService<ITeacherMembershipPlansClient>()
            .GetSoldToAsync(teacherId, studentId, cancellationToken).ConfigureAwait(false);

        // The one that is running now: active, not past its end, with a visit left or no limit; the latest end wins when two overlap.
        var now = sp.GetRequiredService<TimeProvider>().GetUtcNow();
        var current = sold
            .Where(m => m.Status == nameof(MembershipStatus.Active) && m.ValidUntil > now && (m.IsUnlimited || m.RemainingVisits > 0))
            .OrderByDescending(m => m.ValidUntil)
            .FirstOrDefault();

        // The public page's slug: the keys «Запит», «Записатися» and «Сторінка викладача» go through it.
        var page = await PublicPageOfAsync(sp.GetRequiredService<IPractitionerProfileRepository>(), await HiddenEverywhereAsync(sp, cancellationToken).ConfigureAwait(false), teacherId, cancellationToken)
            .ConfigureAwait(false);

        return new MyTeacherCardDto(
            acts.Count, acts.LastAt,
            current is null ? null : new MyTeacherAbonementDto(current.PlanName, current.RemainingVisits, current.IsUnlimited, current.ValidUntil),
            page?.Slug.Value);
    }

    private static Task<HiddenActorSet> HiddenEverywhereAsync(IServiceProvider sp, CancellationToken cancellationToken) =>
        sp.GetRequiredService<IPractitionerHiddenActors>().GetAsync(HidingLevels.Everywhere, cancellationToken);

    // #13728 — what a stranger may see: the profile whose page exists and may be linked to. A draft, a phone-shaped address or a locked account has none.
    private static async Task<PractitionerProfile?> PublicPageOfAsync(
        IPractitionerProfileRepository profiles, HiddenActorSet hidden, PlatformActorId teacher, CancellationToken cancellationToken)
    {
        var profile = await profiles.FindByActorAsync(teacher, cancellationToken).ConfigureAwait(false);
        return profile is { IsLinkable: true } && !hidden.Hides(teacher) ? profile : null;
    }

    public async Task SetDisclosureAsync(PlatformActorId studentId, PlatformActorId teacherId, TeacherContactDisclosureKind channel, bool? show, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SetEdgeContactDisclosureHandler>()
            .HandleAsync(new SetEdgeContactDisclosureCommand(studentId, teacherId, channel, show), cancellationToken).ConfigureAwait(false);
    }

    public async Task RemoveAsync(PlatformActorId studentId, PlatformActorId teacherId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<RevokeRelationshipChannelHandler>()
            .HandleAsync(new RevokeRelationshipChannelCommand(studentId, teacherId), cancellationToken).ConfigureAwait(false);
    }

    private static string? MediaUrlOf(string? mediaRef) => string.IsNullOrEmpty(mediaRef) ? null : $"/media/{mediaRef}";
}
