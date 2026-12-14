// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Studios;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

using ActCommitKind = FlowOS.Modules.Attendance.Domain.ValueObjects.CommitKind;
using ActOccurrenceId = FlowOS.Modules.Attendance.Domain.ValueObjects.ActOccurrenceId;
using ActSlotId = FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId;
using ActSubject = FlowOS.Modules.Attendance.Domain.ValueObjects.TrustSubjectRef;

namespace FlowOS.Web.Seeding;

// S9 — Абонемент / Списання візиту (#3127)
//
// The money path — book on a membership, mark present, seal, draw the visit — was unreachable from
// the seed in a way no single missing field explains. It was a scissor:
//
//   the only SEALED occurrence (demo-s5, `now-2h`) had ZERO bookings — its roster comes from the
//   pre-signed contract, never from CreateBookingHandler — while the only BOOKED slots (demo-s8,
//   `now+2/3/5d`) were never opened as occurrences and never sealed.
//
// So SealedVisitConsumptionAdapter always found an empty booking set and logged "no confirmed
// booking — no visit consumed" for every present student, on every seed, forever. No membership was
// seeded anywhere either. That is much of why #3114 and #3120 survived as long as they did: both
// were defects on this path, and the environment could not execute it even by accident.
//
// This scenario closes the scissor in one place: ONE slot that is booked AND sealed, with a
// membership behind one of the two bookings.
//
// Idempotent: skips entirely if the demo-s9 tenant already exists.
internal sealed class DemoMembershipConsumptionScenario : ISeedScenario
{
    internal const string TenantSlug = "demo-s9";
    public const string HostEmail = "s9.host@demo.flowos.ua";
    public const string TeacherEmail = "s9.teacher@demo.flowos.ua";
    public const string MemberStudentEmail = "s9.student.member@demo.flowos.ua";
    public const string DropInStudentEmail = "s9.student.dropin@demo.flowos.ua";
    public const string DemoPassword = "Demo!S9#2026";

    private const string PlanName = "Абонемент 8 занять";
    private const int PlanVisits = 8;

    public string Name => "demo-membership-consumption";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenantRepository = services.GetRequiredService<ITenantRepository>();
        if (await tenantRepository.FindBySlugAsync(TenantSlug, cancellationToken).ConfigureAwait(false) is not null)
            return;

        var tenantId = TenantId.New();
        await StudioProvisioning.CreateStudioAsync(
            services, tenantId, "Demo S9 — Абонемент", TenantSlug, cancellationToken).ConfigureAwait(false);

        var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();
        var roleManager = services.GetRequiredService<RoleManager<FlowOSRole>>();

        var host = await CreateTenantUserAsync(userManager, HostEmail, tenantId, "S9 host").ConfigureAwait(false);
        var teacher = await CreateTenantUserAsync(userManager, TeacherEmail, tenantId, "S9 teacher").ConfigureAwait(false);

        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Teacher))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Teacher)).ConfigureAwait(false);
        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Host))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Host)).ConfigureAwait(false);
        await userManager.AddToRoleAsync(host, FlowOSRoles.Host).ConfigureAwait(false);
        await userManager.AddToRoleAsync(host, FlowOSRoles.Teacher).ConfigureAwait(false);
        await userManager.AddToRoleAsync(teacher, FlowOSRoles.Teacher).ConfigureAwait(false);

        var memberStudent = await CreatePlatformUserAsync(userManager, MemberStudentEmail, "S9 member student").ConfigureAwait(false);
        var dropInStudent = await CreatePlatformUserAsync(userManager, DropInStudentEmail, "S9 drop-in student").ConfigureAwait(false);

        var hostActorId = new PlatformActorId(host.Id);
        var teacherActorId = new PlatformActorId(teacher.Id);
        var memberActorId = new PlatformActorId(memberStudent.Id);
        var dropInActorId = new PlatformActorId(dropInStudent.Id);

        // DEC-032/ADR-0016 — a booking names a CRM client, never a raw actor. Resolve both students to
        // linked clients through the same handler the public book endpoint uses, so the consumption
        // adapter can walk booking -> client -> LinkedActorId -> subject and find them.
        var resolveClient = services.GetRequiredService<ResolveOrCreateLinkedClientHandler>();
        var memberClientId = await resolveClient
            .HandleAsync(new ResolveOrCreateLinkedClientCommand(tenantId, memberActorId, MemberStudentEmail), cancellationToken)
            .ConfigureAwait(false);
        var dropInClientId = await resolveClient
            .HandleAsync(new ResolveOrCreateLinkedClientCommand(tenantId, dropInActorId, DropInStudentEmail), cancellationToken)
            .ConfigureAwait(false);

        // Validity spans the slot generously in both directions: the draw checks the STUDIO's today
        // (Membership.TryConsumeVisit -> IsValidOn), not the slot's UTC instant, so a window that only
        // just covers the slot would turn a timezone into a flaky seed.
        var now = SeedClock.Now(services);
        var membership = await services.GetRequiredService<CreateMembershipHandler>()
            .HandleAsync(
                new CreateMembershipCommand(
                    tenantId,
                    new MembershipClientId(memberClientId.Value),
                    PlanName,
                    PlanVisits,
                    now.AddDays(-7),
                    now.AddDays(30)),
                cancellationToken)
            .ConfigureAwait(false);

        // The class sits in the FUTURE — two hours out — and is nonetheless conducted and sealed below.
        //
        // That is deliberate and it is the one unavoidable oddity here. Booking.Create refuses
        // `nowUtc >= slotStartUtc` (booking.class_already_started, #3067), so a class that has already
        // ended CANNOT be booked; and consumption is driven from confirmed BOOKINGS on the sealed slot.
        // A past class therefore cannot carry the bookings this path needs, and a future class must be
        // sealed early to exercise the seal. Seal itself has no "the class must have ended" guard — it
        // proves every expected part was recorded, which is a statement about completeness, not the
        // clock — so sealing early is permitted rather than smuggled past a check.
        //
        // demo-s5's conducted class stays as it is: it models the reflection window, which genuinely
        // needs a class in the past. The two scenarios answer different questions.
        var slotStart = now.AddHours(2);
        var slot = await services.GetRequiredService<CreateScheduleSlotHandler>()
            .HandleAsync(new CreateScheduleSlotCommand(
                tenantId,
                "Практика за абонементом",
                slotStart,
                slotStart.AddHours(1),
                4,
                "Hatha"), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<OpenSlotForBookingHandler>()
            .HandleAsync(new OpenSlotForBookingCommand(tenantId, new ScheduleSlotId(slot.Id)), cancellationToken)
            .ConfigureAwait(false);

        // TWO bookings, differing in exactly one field, so the seed exercises both outcomes of the only
        // branch that decides whether money moves (SealedVisitConsumptionAdapter: `MembershipId is not
        // { }` -> skip). Without the drop-in control, a change that started charging EVERY attendee
        // would consume one visit here and look correct.
        var createBooking = services.GetRequiredService<CreateBookingHandler>();
        await createBooking.HandleAsync(
            new CreateBookingCommand(
                tenantId, new ClientId(memberClientId.Value), new SlotId(slot.Id), 4,
                TenantSuspended: false, BookerIsSlotInstructor: false, SlotStartUtc: slotStart,
                // #4343 — true, stated rather than defaulted: OpenSlotForBookingCommand ran above, so this
                // slot is BookingOpen by construction.
                SlotStatusIsBookingOpen: true,
                MembershipId: membership.Id)
            { Author = BookingAuthor.Person },
            cancellationToken).ConfigureAwait(false);

        await createBooking.HandleAsync(
            new CreateBookingCommand(
                tenantId, new ClientId(dropInClientId.Value), new SlotId(slot.Id), 4,
                TenantSuspended: false, BookerIsSlotInstructor: false, SlotStartUtc: slotStart,
                SlotStatusIsBookingOpen: true,
                // Pay-per-class, and stated rather than defaulted: this booking is the control.
                MembershipId: null)
            { Author = BookingAuthor.Person },
            cancellationToken).ConfigureAwait(false);

        await ConductAndSealAsync(
            services, tenantId, slot.Id, slot.EndUtc,
            hostActorId, teacherActorId, [memberActorId, dropInActorId], cancellationToken).ConfigureAwait(false);
    }

    // Conducted through the real domain path the host's roster screen uses — Open -> record each part
    // Present -> Seal — never by writing rows behind the aggregate's back. Sealing is what triggers
    // ISealedVisitConsumptionPort, so a seed that wrote the occurrence directly would leave the very
    // mechanism this scenario exists to make reachable untouched.
    private static async Task ConductAndSealAsync(
        IServiceProvider services,
        TenantId tenantId,
        Guid slotId,
        DateTimeOffset expectedEndAt,
        PlatformActorId hostActorId,
        PlatformActorId teacherActorId,
        IReadOnlyList<PlatformActorId> studentActorIds,
        CancellationToken cancellationToken)
    {
        var hostSubject = ActSubject.From(hostActorId);
        var teacherSubject = ActSubject.From(teacherActorId);
        var studentSubjects = studentActorIds.Select(ActSubject.From).ToList();

        var occurrence = await services.GetRequiredService<OpenActOccurrenceHandler>()
            .HandleAsync(
                new OpenActOccurrenceCommand(
                    tenantId,
                    new ActSlotId(slotId),
                    hostSubject,
                    expectedEndAt,
                    "Hatha",
                    teacherSubject,
                    studentSubjects),
                cancellationToken)
            .ConfigureAwait(false);

        var occurrenceId = new ActOccurrenceId(occurrence.OccurrenceId);

        await services.GetRequiredService<RecordTeacherPresentHandler>()
            .HandleAsync(new RecordTeacherPresentCommand(tenantId, occurrenceId, teacherSubject, hostSubject), cancellationToken)
            .ConfigureAwait(false);

        var recordStudent = services.GetRequiredService<RecordStudentPresentHandler>();
        foreach (var student in studentSubjects)
        {
            await recordStudent
                .HandleAsync(new RecordStudentPresentCommand(tenantId, occurrenceId, student, hostSubject, ActCommitKind.Booked), cancellationToken)
                .ConfigureAwait(false);
        }

        await services.GetRequiredService<SealActOccurrenceHandler>()
            .HandleAsync(new SealActOccurrenceCommand(tenantId, occurrenceId, hostSubject), cancellationToken)
            .ConfigureAwait(false);
    }

    private static async Task<FlowOSUser> CreateTenantUserAsync(
        UserManager<FlowOSUser> userManager, string email, TenantId tenantId, string label)
    {
        var user = FlowOSUser.CreateTenantUser(SeedPhones.For(email), tenantId, email);
        user.EmailConfirmed = true;
        ThrowIfFailed(await userManager.CreateAsync(user, DemoPassword).ConfigureAwait(false), label);
        return user;
    }

    private static async Task<FlowOSUser> CreatePlatformUserAsync(
        UserManager<FlowOSUser> userManager, string email, string label)
    {
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For(email), email);
        user.EmailConfirmed = true;
        ThrowIfFailed(await userManager.CreateAsync(user, DemoPassword).ConfigureAwait(false), label);
        return user;
    }

    private static void ThrowIfFailed(IdentityResult result, string label)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Demo seed failed ({label}): {string.Join("; ", result.Errors.Select(e => e.Description))}");
    }
}
