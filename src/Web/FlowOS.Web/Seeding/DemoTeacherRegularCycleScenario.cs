// SPDX-License-Identifier: Apache-2.0
using Bogus;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Studios;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

// Attendance and Practitioner each define their OWN TrustSubjectRef and ActRole, and that separation is
// the module boundary the architecture tests enforce — the same person is named independently by the act
// that happened and by the ledger that scores it. This file speaks to both, so Attendance's types are
// aliased rather than imported wholesale; the unqualified names below stay Practitioner's, as before.
using ActCommitKind = FlowOS.Modules.Attendance.Domain.ValueObjects.CommitKind;
using ActOccurrenceId = FlowOS.Modules.Attendance.Domain.ValueObjects.ActOccurrenceId;
using ActSlotId = FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId;
using ActSubject = FlowOS.Modules.Attendance.Domain.ValueObjects.TrustSubjectRef;

namespace FlowOS.Web.Seeding;

// S5 — Учитель / Постійний цикл (TRC-VERIFY-SCENARIOS-001)
// Seeds an active teacher + two students with 2 SessionCompleted trust acts (teacher balance=2).
// One open slot lets the walkthrough run the third cycle and observe mastery +1.
//
// TRC-TRUST-3CONTRIB-001 (confirmed v3): full trust-mutability requires THREE distinct contribution
// NATURES — Умови (Host) · Знання (Teacher) · Допитливість (Student, independent). The domain
// natures-gate is not yet implemented; AppendActEntry records ActRole as a tag, no eligibility
// check on distinct natures. Balance=2 here; walkthrough adds act 3. Trust-light pending
// natures-gate domain implementation (TRC-TRUST-3CONTRIB-001 impl flags 1–4).
// Idempotent: skips entirely if the demo-s5 tenant already exists.
internal sealed class DemoTeacherRegularCycleScenario : ISeedScenario
{
    internal const string TenantSlug = "demo-s5";
    public const string TeacherEmail = "s5.teacher@demo.flowos.ua";
    // The studio's own human (#2599). The act's Host part is the SPACE's side of the contract — conditions
    // and safety — and it is a distinct edge from the teacher's (knowledge and practice). Without a host
    // who is not the teacher, a student reflecting on the class would be shown the same person twice.
    public const string HostEmail = "s5.host@demo.flowos.ua";
    public const string Student1Email = "s5.student1@demo.flowos.ua";
    public const string Student2Email = "s5.student2@demo.flowos.ua";
    public const string DemoPassword = "Demo!S5#2026";
    internal const string OwnAbonementName = "4 заняття";
    internal const long OwnAbonementPriceKopecks = 120_000;
    private const string WeightVersion = "neutral-v1";

    public string Name => "demo-teacher-regular-cycle";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenantRepository = services.GetRequiredService<ITenantRepository>();
        var existing = await tenantRepository.FindBySlugAsync(TenantSlug, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
        {
            // #2726 — the guard used to stop here, and that quietly killed what this scenario exists for.
            // Everything above is durable (a studio, four people, a ledger); the ACT is not. Its reflection
            // window is 24 hours, so a day after the first seed every pending reflection is gone — and a
            // guard that asks «does the tenant exist» happily answers «yes, seeded» forever, while the only
            // surfaces the product is actually about are missing. A guard must promise the STATE it exists
            // to produce, not merely record that it once ran.
            await EnsureConductedActAsync(services, existing.Id, cancellationToken).ConfigureAwait(false);
            return;
        }

        var tenantId = TenantId.New();
        // The studio and its default SPACE, together — a studio with no space can hold no class
        // (#2603): every slot below would throw `schedule.studio_has_no_space`.
        await StudioProvisioning.CreateStudioAsync(
            services, tenantId, "Demo S5 — Постійний цикл", TenantSlug, cancellationToken).ConfigureAwait(false);

        var faker = new Faker("uk") { Random = new Randomizer(20260105) };
        var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();

        var teacher = FlowOSUser.CreateTenantUser(SeedPhones.For(TeacherEmail), tenantId, TeacherEmail);
        teacher.EmailConfirmed = true;
        ThrowIfFailed(await userManager.CreateAsync(teacher, DemoPassword).ConfigureAwait(false), "S5 teacher");

        var student1 = FlowOSUser.CreatePlatformUser(SeedPhones.For(Student1Email), Student1Email);
        student1.EmailConfirmed = true;
        ThrowIfFailed(await userManager.CreateAsync(student1, DemoPassword).ConfigureAwait(false), "S5 student1");

        var student2 = FlowOSUser.CreatePlatformUser(SeedPhones.For(Student2Email), Student2Email);
        student2.EmailConfirmed = true;
        ThrowIfFailed(await userManager.CreateAsync(student2, DemoPassword).ConfigureAwait(false), "S5 student2");

        var host = FlowOSUser.CreateTenantUser(SeedPhones.For(HostEmail), tenantId, HostEmail);
        host.EmailConfirmed = true;
        ThrowIfFailed(await userManager.CreateAsync(host, DemoPassword).ConfigureAwait(false), "S5 host");

        var teacherActorId = new PlatformActorId(teacher.Id);
        var hostActorId = new PlatformActorId(host.Id);
        var student1ActorId = new PlatformActorId(student1.Id);
        var student2ActorId = new PlatformActorId(student2.Id);

        var roleManager = services.GetRequiredService<RoleManager<FlowOSRole>>();
        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Teacher))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Teacher)).ConfigureAwait(false);
        await userManager.AddToRoleAsync(teacher, FlowOSRoles.Teacher).ConfigureAwait(false);

        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Host))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Host)).ConfigureAwait(false);
        await userManager.AddToRoleAsync(host, FlowOSRoles.Host).ConfigureAwait(false);

        var profileDto = await services.GetRequiredService<CreatePractitionerProfileHandler>()
            .HandleAsync(new CreatePractitionerProfileCommand(teacherActorId, faker.Name.FullName()), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<AddDisciplineHandler>()
            .HandleAsync(new AddDisciplineCommand(new PractitionerProfileId(profileDto.Id), "Pilates", "Yoga"), cancellationToken)
            .ConfigureAwait(false);

        // The upcoming class below is a Vinyasa one, and a class takes its discipline from its leader's own list (#13243).
        await services.GetRequiredService<AddDisciplineHandler>()
            .HandleAsync(new AddDisciplineCommand(new PractitionerProfileId(profileDto.Id), "Vinyasa", "Yoga"), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<ActivatePractitionerProfileHandler>()
            .HandleAsync(new ActivatePractitionerProfileCommand(new PractitionerProfileId(profileDto.Id)), cancellationToken)
            .ConfigureAwait(false);

        // #3071 — a city, so the Discover hero has both of its meta items on ONE card. This scenario's
        // teacher is the only seeded practitioner who is the Teacher of a SEALED act (below), which is
        // what the conducted-classes tally counts; without a location the same card showed one item and
        // the enriched hero could not be exercised without editing the database by hand.
        //
        // No seeder called SetPractitionerLocation at all — `CreatePractitionerProfileCommand` takes a
        // name and nothing else, so EVERY seeded profile had an empty location. That is why #2818 was
        // verified against a hand-set value: the check passed, and the seed it was supposed to prove
        // remained unable to produce the state.
        await services.GetRequiredService<SetPractitionerLocationHandler>()
            .HandleAsync(new SetPractitionerLocationCommand(teacherActorId, "Київ"), cancellationToken)
            .ConfigureAwait(false);

        // Both demo students get a student profile and a declared discipline (#2599). Without them, a
        // student lands in the disciplines HARD GATE on every route and can never reach the feed, let
        // alone the reflection form — so "the demo student lands on a real reflection form" would still
        // have been false with the act seeded. The gate is correct; a demo student who cannot pass it is
        // not.
        var provisionStudent = services.GetRequiredService<ProvisionStudentProfileHandler>();
        var setPreferences = services.GetRequiredService<SetStudentDisciplinePreferencesHandler>();
        foreach (var studentActorId in new[] { student1ActorId, student2ActorId })
        {
            await provisionStudent
                .HandleAsync(new ProvisionStudentProfileCommand(studentActorId, faker.Name.FullName()), cancellationToken)
                .ConfigureAwait(false);
            await setPreferences
                .HandleAsync(new SetStudentDisciplinePreferencesCommand(studentActorId, ["Pilates"]), cancellationToken)
                .ConfigureAwait(false);
        }

        var openLedger = services.GetRequiredService<OpenTrustLedgerHandler>();
        await openLedger.HandleAsync(new OpenTrustLedgerCommand(teacherActorId), cancellationToken).ConfigureAwait(false);
        await openLedger.HandleAsync(new OpenTrustLedgerCommand(hostActorId), cancellationToken).ConfigureAwait(false);
        await openLedger.HandleAsync(new OpenTrustLedgerCommand(student1ActorId), cancellationToken).ConfigureAwait(false);
        await openLedger.HandleAsync(new OpenTrustLedgerCommand(student2ActorId), cancellationToken).ConfigureAwait(false);

        // 2 × SessionCompleted → teacher balance=2 (below gate of 3). Walkthrough adds the 3rd.
        var appendAct = services.GetRequiredService<AppendActEntryHandler>();
        var teacherRef = TrustSubjectRef.From(teacherActorId);
        var student1Ref = TrustSubjectRef.From(student1ActorId);
        var student2Ref = TrustSubjectRef.From(student2ActorId);
        var version = new WeightConfigVersion(WeightVersion);

        await appendAct.HandleAsync(
            new AppendActEntryCommand(
                teacherActorId,
                TrustActType.SessionCompleted,
                teacherRef,
                [teacherRef, student1Ref],
                version,
                DisciplineName: "Pilates",
                Role: ActRole.Teacher),
            cancellationToken).ConfigureAwait(false);

        await appendAct.HandleAsync(
            new AppendActEntryCommand(
                teacherActorId,
                TrustActType.SessionCompleted,
                teacherRef,
                [teacherRef, student2Ref],
                version,
                DisciplineName: "Pilates",
                Role: ActRole.Teacher),
            cancellationToken).ConfigureAwait(false);

        var instructorDto = await services.GetRequiredService<CreateStudioInstructorHandler>()
            .HandleAsync(new CreateStudioInstructorCommand(tenantId, faker.Name.FullName()), cancellationToken)
            .ConfigureAwait(false);
        await services.GetRequiredService<LinkInstructorActorHandler>()
            .HandleAsync(new LinkInstructorActorCommand(tenantId, new StudioInstructorId(instructorDto.Id), teacherActorId), cancellationToken)
            .ConfigureAwait(false);

        // Upcoming slot — the third cycle that opens the gate during the walkthrough.
        var now = SeedClock.Now(services);
        var slotDto = await services.GetRequiredService<CreateScheduleSlotHandler>()
            .HandleAsync(new CreateScheduleSlotCommand(
                tenantId,
                faker.Lorem.Sentence(3),
                now.AddDays(1),
                now.AddDays(1).AddHours(1),
                6,
                "Vinyasa",
                InstructorId: new StudioInstructorId(instructorDto.Id)), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<OpenSlotForBookingHandler>()
            .HandleAsync(new OpenSlotForBookingCommand(tenantId, new ScheduleSlotId(slotDto.Id)), cancellationToken)
            .ConfigureAwait(false);

        await ConductYesterdaysClassAsync(
            services, tenantId, faker, instructorDto.Id, hostActorId, teacherActorId,
            [student1ActorId, student2ActorId], now, cancellationToken).ConfigureAwait(false);

        await SeedOwnAbonementAsync(services, teacherActorId, student2ActorId, student1ActorId, now, cancellationToken).ConfigureAwait(false);
    }

    // «Як продати абонемент своєму учневі» (#10626) walks all three: the teacher's own abonement on sale, the student's card that offers it, and a sale that waits for its money.
    private static async Task SeedOwnAbonementAsync(
        IServiceProvider services, PlatformActorId teacher, PlatformActorId buyer, PlatformActorId invited, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // The teacher sees a student's name, and so their row and card, only once the student has opened the channel: this one accepted an invitation.
        var token = await services.GetRequiredService<InviteStudentAsTeacherHandler>()
            .HandleAsync(new InviteStudentAsTeacherCommand(teacher, "Учень", Student1Email), cancellationToken)
            .ConfigureAwait(false);
        await services.GetRequiredService<AcceptTeacherStudentInvitationHandler>()
            .HandleAsync(new AcceptTeacherStudentInvitationCommand(token, invited), cancellationToken)
            .ConfigureAwait(false);

        var plan = await services.GetRequiredService<CreateTeacherMembershipPlanHandler>()
            .HandleAsync(new CreateTeacherMembershipPlanCommand(teacher, OwnAbonementName, VisitCount: 4, IsUnlimited: false, ValidityDays: 30, PriceKopecks: OwnAbonementPriceKopecks), cancellationToken)
            .ConfigureAwait(false);
        await services.GetRequiredService<SellTeacherMembershipHandler>()
            .HandleAsync(new SellTeacherMembershipCommand(teacher, new MembershipPlanId(plan.Id), buyer, DateOnly.FromDateTime(now.UtcDateTime)), cancellationToken)
            .ConfigureAwait(false);
    }

    // #2599 — THE DEMO NEVER CONDUCTED A CLASS. It created studios, teachers, slots and bookings, and
    // `attendance.act_occurrences` stayed empty (0 rows, verified). An ActOccurrence is what a conducted
    // class PRODUCES, and it is the precondition for BOTH trust surfaces: the reflection form exists only
    // for a sealed act you were present at, and a practitioner's ledger fills from the signals those
    // reflections write. With no occurrence, neither surface exists for anyone exploring the demo — they
    // were not broken there, they were absent. That is a large part of why the owner had never seen the
    // trust forms (#2489): in the only environment anyone actually looks at, there was no path to them.
    //
    // Trust is the load-bearing idea of this product. A demo that shows the whole product except the thing
    // it is about quietly says the thing is not there.
    //
    // So: one class that ALREADY HAPPENED (ended an hour ago), conducted through the real domain path the
    // host's roster screen uses — Open → record each part Present → Seal — never by writing rows behind the
    // aggregate's back. Sealing now puts the act inside the 24h reflection window, so a demo student lands
    // on a REAL reflection form for a class they were really in.
    private static async Task ConductYesterdaysClassAsync(
        IServiceProvider services,
        TenantId tenantId,
        Faker faker,
        Guid instructorId,
        PlatformActorId hostActorId,
        PlatformActorId teacherActorId,
        IReadOnlyList<PlatformActorId> studentActorIds,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        // #3351 — a live create refuses a past start; this seed needs one anyway (a class that already
        // happened, to hang attendance/reflection on), so it goes through the seed-only historical route.
        var conductedSlot = await services.GetRequiredService<CreateHistoricalScheduleSlotHandler>()
            .HandleAsync(new CreateHistoricalScheduleSlotCommand(
                tenantId,
                faker.Lorem.Sentence(3),
                now.AddHours(-2),
                now.AddHours(-1),
                6,
                "Pilates",
                InstructorId: new StudioInstructorId(instructorId)), cancellationToken)
            .ConfigureAwait(false);

        var hostSubject = ActSubject.From(hostActorId);
        var teacherSubject = ActSubject.From(teacherActorId);
        var studentSubjects = studentActorIds.Select(ActSubject.From).ToList();

        // Open lays the Host part itself (CommitKind.HostAnchor) and pre-populates the roster from the
        // pre-signed contract — the expected teacher and the expected students — exactly as
        // AttendanceAdminClient.OpenOccurrenceForSlotAsync does from the host's screen.
        var occurrence = await services.GetRequiredService<OpenActOccurrenceHandler>()
            .HandleAsync(
                new OpenActOccurrenceCommand(
                    tenantId,
                    new ActSlotId(conductedSlot.Id),
                    hostSubject,
                    conductedSlot.EndUtc,
                    "Pilates",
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

        // Seal runs the presence proof and closes the act. It REFUSES an act with a still-Pending part, so
        // every expected part above must have been recorded present first — the guard is the point, not an
        // obstacle: an act is sealed only when it is a complete account of who was there.
        await services.GetRequiredService<SealActOccurrenceHandler>()
            .HandleAsync(new SealActOccurrenceCommand(tenantId, occurrenceId, hostSubject), cancellationToken)
            .ConfigureAwait(false);
    }

    // Re-conducts the class when no sealed act sits inside the reflection window for this studio's students.
    // Idempotent in the only sense that matters here: it does nothing while a live act is still askable, and
    // restores one the moment there is none. Answering a reflection does NOT count as "still there" — an act
    // whose edges are all answered stops asking, which is exactly the state a demo needs refreshed.
    private static async Task EnsureConductedActAsync(
        IServiceProvider services, TenantId tenantId, CancellationToken cancellationToken)
    {
        var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();
        var teacher = await userManager.FindByEmailAsync(TeacherEmail).ConfigureAwait(false);
        var host = await userManager.FindByEmailAsync(HostEmail).ConfigureAwait(false);
        var student1 = await userManager.FindByEmailAsync(Student1Email).ConfigureAwait(false);
        var student2 = await userManager.FindByEmailAsync(Student2Email).ConfigureAwait(false);
        if (teacher is null || host is null || student1 is null || student2 is null)
            return;

        // A reflection nobody can reach is not a reflection. Both S5 students must clear the disciplines
        // hard-gate, or they never see a feed at all — and this database is the proof that the scenario's
        // own earlier lines cannot be assumed to have run: its demo-s5 tenant had users, no preferences and
        // no instructor. The scenario died partway, the tenant survived, and the guard said «seeded» ever
        // after. Repair what is missing; setting a preference that is already set costs nothing.
        var repairFaker = new Faker("uk") { Random = new Randomizer(20260105) };
        var provisionStudent = services.GetRequiredService<ProvisionStudentProfileHandler>();
        var setPreferences = services.GetRequiredService<SetStudentDisciplinePreferencesHandler>();
        foreach (var student in new[] { student1, student2 })
        {
            // Provision FIRST: SetStudentDisciplinePreferences throws student.profile_not_found without a
            // profile, and SeedRunner catches per-scenario, so a repair that assumed the profile existed
            // would abort this scenario and log — quietly, exactly like the failure it was written to undo.
            var actorId = new PlatformActorId(student.Id);
            await provisionStudent
                .HandleAsync(new ProvisionStudentProfileCommand(actorId, repairFaker.Name.FullName()), cancellationToken)
                .ConfigureAwait(false);
            await setPreferences
                .HandleAsync(new SetStudentDisciplinePreferencesCommand(actorId, ["Pilates"]), cancellationToken)
                .ConfigureAwait(false);
        }

        var faker = new Faker("uk") { Random = new Randomizer(20260105) };

        // The class must hang on the teacher's OWN roster entry, or the act would credit a stranger. Resolve
        // or create it: this database proves why. Its demo-s5 tenant exists with NO instructor at all — the
        // scenario once died partway through, the tenant survived, and the tenant-guard has reported «seeded»
        // ever since. A repair path that only repairs what it assumed was intact repairs nothing.
        var instructors = await services.GetRequiredService<IStudioInstructorRepository>()
            .GetByLinkedActorIdsAsync([new PlatformActorId(teacher.Id)], cancellationToken)
            .ConfigureAwait(false);
        var instructorId = instructors.FirstOrDefault(i => i.TenantId == tenantId)?.Id.Value;
        if (instructorId is null)
        {
            var created = await services.GetRequiredService<CreateStudioInstructorHandler>()
                .HandleAsync(new CreateStudioInstructorCommand(tenantId, faker.Name.FullName()), cancellationToken)
                .ConfigureAwait(false);
            await services.GetRequiredService<LinkInstructorActorHandler>()
                .HandleAsync(new LinkInstructorActorCommand(tenantId, new StudioInstructorId(created.Id), new PlatformActorId(teacher.Id)), cancellationToken)
                .ConfigureAwait(false);
            instructorId = created.Id;
        }

        // #2728 — the scenario promises TWO classes: the one it conducted (the reflection) and an upcoming
        // one the walkthrough can act on. The repair used to restore only the first, so the only teacher in
        // the demo who actually teaches opened «Розклад» — a forward-looking cell — and found nothing.
        var upcoming = await services.GetRequiredService<GetPublicOpenSlotsHandler>()
            .HandleAsync(new GetPublicOpenSlotsQuery(SeedClock.Now(services), SeedClock.Now(services).AddDays(7)), cancellationToken)
            .ConfigureAwait(false);
        if (!upcoming.Any(slot => slot.InstructorActorId == teacher.Id))
        {
            // Outside the 24h cancellation window (#2735). At exactly +1 day the class can be booked and
            // then never cancelled — Booking.Cancel refuses inside the window, correctly — so a fixture
            // sitting on the boundary hands every book→cancel walkthrough (and the claim that guards it)
            // a refusal that looks like a defect.
            var soon = SeedClock.Now(services).AddDays(3);
            var created = await services.GetRequiredService<CreateScheduleSlotHandler>()
                .HandleAsync(new CreateScheduleSlotCommand(
                    tenantId,
                    faker.Lorem.Sentence(3),
                    soon,
                    soon.AddHours(1),
                    8,
                    "Pilates",
                    InstructorId: new StudioInstructorId(instructorId.Value)), cancellationToken)
                .ConfigureAwait(false);

            // A class is created as a DRAFT, and «Розклад» shows only booking-open classes with an
            // instructor — so a repair that stopped at Create would have restored a class that the teacher
            // still cannot see. The main path opens booking here too; a repair that does less repairs less.
            await services.GetRequiredService<OpenSlotForBookingHandler>()
                .HandleAsync(new OpenSlotForBookingCommand(tenantId, new ScheduleSlotId(created.Id)), cancellationToken)
                .ConfigureAwait(false);
        }

        var student1Subject = ActSubject.From(new PlatformActorId(student1.Id));
        var pending = await services.GetRequiredService<GetPendingReflectionsForSubjectQueryHandler>()
            .HandleAsync(new GetPendingReflectionsForSubjectQuery(student1Subject, SeedClock.Now(services)), cancellationToken)
            .ConfigureAwait(false);
        if (pending.Count > 0)
            return;



        await ConductYesterdaysClassAsync(
            services,
            tenantId,
            faker,
            instructorId.Value,
            new PlatformActorId(host.Id),
            new PlatformActorId(teacher.Id),
            [new PlatformActorId(student1.Id), new PlatformActorId(student2.Id)],
            SeedClock.Now(services),
            cancellationToken).ConfigureAwait(false);
    }

    private static void ThrowIfFailed(IdentityResult result, string label)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Demo seed failed ({label}): {string.Join("; ", result.Errors.Select(e => e.Description))}");
    }
}
