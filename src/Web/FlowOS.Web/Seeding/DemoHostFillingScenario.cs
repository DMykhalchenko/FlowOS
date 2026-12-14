// SPDX-License-Identifier: Apache-2.0
using Bogus;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Studios;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Seeding;

// S8 — Хост / Заповнення (TRC-VERIFY-SCENARIOS-001)
// Seeds a host with a HostFacetActivation self-confirmed (1/2) and a practitioner ready to
// confirm (2/2). The walkthrough exercises: practitioner confirms → IsPresenceConfirmed=true.
// RES-010: mutual confirmation requires ≥2 distinct people.
// Idempotent: skips entirely if the demo-s8 tenant already exists.
internal sealed class DemoHostFillingScenario : ISeedScenario
{
    internal const string TenantSlug = "demo-s8";
    public const string HostEmail = "s8.host@demo.flowos.ua";
    public const string PractitionerEmail = "s8.practitioner@demo.flowos.ua";
    // The three student bookers the scenario makes; the catalogue owns them so a reset archives them with the host (FlowOS#11048).
    internal static readonly string[] StudentEmails = ["s8.student1@demo.flowos.ua", "s8.student2@demo.flowos.ua", "s8.student3@demo.flowos.ua"];
    public const string DemoPassword = "Demo!S8#2026";

    public string Name => "demo-host-filling";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenantRepository = services.GetRequiredService<ITenantRepository>();
        if (await tenantRepository.FindBySlugAsync(TenantSlug, cancellationToken).ConfigureAwait(false) is not null)
            return;

        var tenantId = TenantId.New();
        // The studio and its default SPACE, together — a studio with no space can hold no class
        // (#2603): every slot below would throw `schedule.studio_has_no_space`.
        await StudioProvisioning.CreateStudioAsync(
            services, tenantId, "Demo S8 — Заповнення слоту", TenantSlug, cancellationToken).ConfigureAwait(false);

        var faker = new Faker("uk") { Random = new Randomizer(20260108) };
        var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();

        var host = FlowOSUser.CreateTenantUser(SeedPhones.For(HostEmail), tenantId, HostEmail);
        host.EmailConfirmed = true;
        ThrowIfFailed(await userManager.CreateAsync(host, DemoPassword).ConfigureAwait(false), "S8 host");

        var practitioner = FlowOSUser.CreateTenantUser(SeedPhones.For(PractitionerEmail), tenantId, PractitionerEmail);
        practitioner.EmailConfirmed = true;
        ThrowIfFailed(await userManager.CreateAsync(practitioner, DemoPassword).ConfigureAwait(false), "S8 practitioner");

        var hostActorId = new PlatformActorId(host.Id);
        var practitionerActorId = new PlatformActorId(practitioner.Id);

        var roleManager = services.GetRequiredService<RoleManager<FlowOSRole>>();
        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Teacher))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Teacher)).ConfigureAwait(false);
        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Host))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Host)).ConfigureAwait(false);
        await userManager.AddToRoleAsync(host, FlowOSRoles.Teacher).ConfigureAwait(false);
        await userManager.AddToRoleAsync(host, FlowOSRoles.Host).ConfigureAwait(false);
        await userManager.AddToRoleAsync(practitioner, FlowOSRoles.Teacher).ConfigureAwait(false);

        // Host profile
        var hostProfileDto = await services.GetRequiredService<CreatePractitionerProfileHandler>()
            .HandleAsync(new CreatePractitionerProfileCommand(hostActorId, faker.Name.FullName()), cancellationToken)
            .ConfigureAwait(false);
        await services.GetRequiredService<AddDisciplineHandler>()
            .HandleAsync(new AddDisciplineCommand(new PractitionerProfileId(hostProfileDto.Id), "Somatics", "Yoga"), cancellationToken)
            .ConfigureAwait(false);
        await services.GetRequiredService<ActivatePractitionerProfileHandler>()
            .HandleAsync(new ActivatePractitionerProfileCommand(new PractitionerProfileId(hostProfileDto.Id)), cancellationToken)
            .ConfigureAwait(false);
        await services.GetRequiredService<OpenTrustLedgerHandler>()
            .HandleAsync(new OpenTrustLedgerCommand(hostActorId), cancellationToken)
            .ConfigureAwait(false);

        // Practitioner profile — the one who will confirm the host's activation during walkthrough.
        var practProfileDto = await services.GetRequiredService<CreatePractitionerProfileHandler>()
            .HandleAsync(new CreatePractitionerProfileCommand(practitionerActorId, faker.Name.FullName()), cancellationToken)
            .ConfigureAwait(false);
        await services.GetRequiredService<AddDisciplineHandler>()
            .HandleAsync(new AddDisciplineCommand(new PractitionerProfileId(practProfileDto.Id), "Flow", "Yoga"), cancellationToken)
            .ConfigureAwait(false);
        await services.GetRequiredService<ActivatePractitionerProfileHandler>()
            .HandleAsync(new ActivatePractitionerProfileCommand(new PractitionerProfileId(practProfileDto.Id)), cancellationToken)
            .ConfigureAwait(false);
        await services.GetRequiredService<OpenTrustLedgerHandler>()
            .HandleAsync(new OpenTrustLedgerCommand(practitionerActorId), cancellationToken)
            .ConfigureAwait(false);

        // Host opens activation and self-confirms (1/2).
        var activationId = await services.GetRequiredService<ActivateHostFacetForEventHandler>()
            .HandleAsync(new ActivateHostFacetForEventCommand(hostActorId, Location: null), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<RecordHostFacetConfirmationHandler>()
            .HandleAsync(new RecordHostFacetConfirmationCommand(activationId, hostActorId), cancellationToken)
            .ConfigureAwait(false);

        // Published slot — the practitioner can claim it during the walkthrough.
        var now = SeedClock.Now(services);
        var slotDto = await services.GetRequiredService<CreateScheduleSlotHandler>()
            .HandleAsync(new CreateScheduleSlotCommand(
                tenantId,
                faker.Lorem.Sentence(3),
                now.AddDays(7),
                now.AddDays(7).AddHours(1.5),
                20,
                "Vinyasa"), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<OpenSlotForBookingHandler>()
            .HandleAsync(new OpenSlotForBookingCommand(tenantId, new ScheduleSlotId(slotDto.Id)), cancellationToken)
            .ConfigureAwait(false);

        // #2922 — a spread of CONFIRMED bookings so the PUBLIC calendar (/s/demo-s8/classes, #2846) shows
        // the real capacity states (Spots left / Filling up / Full), and a booking-dependent live
        // click-through (reschedule, #2847) has data to act on. The demo previously seeded ZERO confirmed
        // bookings, so those surfaces couldn't be verified on demo data at all. Booking goes through the
        // SAME path the public book endpoint uses: resolve/create the actor's linked CRM client
        // (DEC-032/ADR-0016 — a PlatformActorId, never a raw AspNetUsers.Id), then CreateBookingCommand,
        // which confirms once capacity is checked.
        var createSlot = services.GetRequiredService<CreateScheduleSlotHandler>();
        var openBooking = services.GetRequiredService<OpenSlotForBookingHandler>();
        var resolveClient = services.GetRequiredService<ResolveOrCreateLinkedClientHandler>();
        var createBooking = services.GetRequiredService<CreateBookingHandler>();

        // Three student bookers (platform users, past the gate). Reused across slots — a client may book
        // several distinct slots, and ResolveOrCreateLinkedClient is idempotent per (tenant, actor).
        var students = new List<(PlatformActorId ActorId, string Email)>();
        foreach (var studentEmail in StudentEmails)
        {
            var studentUser = FlowOSUser.CreatePlatformUser(SeedPhones.For(studentEmail), studentEmail);
            studentUser.EmailConfirmed = true;
            ThrowIfFailed(await userManager.CreateAsync(studentUser, DemoPassword).ConfigureAwait(false), $"S8 {studentEmail}");
            students.Add((new PlatformActorId(studentUser.Id), studentEmail));
        }

        // Small capacities so a handful of bookings produce each visible state: 2/6 → Spots left,
        // 3/4 → Filling up (1 left, warm), 3/3 → Full · join waitlist.
        var demoSlots = new[]
        {
            (Capacity: 6, Booked: 2, Title: "Ранкова Віньяса", DayOffset: 2),
            (Capacity: 4, Booked: 3, Title: "Вечірній Флоу", DayOffset: 3),
            (Capacity: 3, Booked: 3, Title: "Камерна практика", DayOffset: 5),
        };

        foreach (var d in demoSlots)
        {
            var demoSlot = await createSlot.HandleAsync(new CreateScheduleSlotCommand(
                tenantId, d.Title, now.AddDays(d.DayOffset), now.AddDays(d.DayOffset).AddHours(1), d.Capacity, "Vinyasa"), cancellationToken)
                .ConfigureAwait(false);
            await openBooking.HandleAsync(new OpenSlotForBookingCommand(tenantId, new ScheduleSlotId(demoSlot.Id)), cancellationToken)
                .ConfigureAwait(false);

            foreach (var student in students.Take(d.Booked))
            {
                var crmClientId = await resolveClient.HandleAsync(
                    new ResolveOrCreateLinkedClientCommand(tenantId, student.ActorId, student.Email), cancellationToken)
                    .ConfigureAwait(false);
                await createBooking.HandleAsync(
                    // #3006 — false is a fact here, not a shortcut: these slots are created with no
                    // instructor assigned, and the bookers are seeded students, never the host.
                    // #3067 — these slots are seeded at now+3/+5 days, so the past-class guard is satisfied
                    // by construction. The historical class the demo profile also seeds (a conducted and
                    // sealed occurrence two hours ago) does NOT come through here: it is modelled in
                    // Attendance, not Booking — a booking is a forward commitment, attendance is the record
                    // of what happened. Worth stating, because "the seed creates past classes" is true and
                    // would otherwise look like this guard's first casualty.
                    new CreateBookingCommand(tenantId, new ClientId(crmClientId.Value), new SlotId(demoSlot.Id), d.Capacity, TenantSuspended: false,
                        BookerIsSlotInstructor: false, SlotStartUtc: now.AddDays(d.DayOffset),
                        // #4343 — true, stated rather than defaulted: openBooking.HandleAsync ran above, so
                        // this slot is BookingOpen by construction.
                        SlotStatusIsBookingOpen: true,
                        // #3096 — stated, not omitted: the seed holds no memberships, so it books pay-per-class.
                        MembershipId: null)
                    { Author = BookingAuthor.Person },
                    cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static void ThrowIfFailed(IdentityResult result, string label)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Demo seed failed ({label}): {string.Join("; ", result.Errors.Select(e => e.Description))}");
    }
}
