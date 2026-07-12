using Bogus;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Commands;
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
    private const string TenantSlug = "demo-s5";
    public const string TeacherEmail = "s5.teacher@demo.flowos.ua";
    // The studio's own human (#2599). The act's Host part is the SPACE's side of the contract — conditions
    // and safety — and it is a distinct edge from the teacher's (knowledge and practice). Without a host
    // who is not the teacher, a student reflecting on the class would be shown the same person twice.
    public const string HostEmail = "s5.host@demo.flowos.ua";
    public const string Student1Email = "s5.student1@demo.flowos.ua";
    public const string Student2Email = "s5.student2@demo.flowos.ua";
    public const string DemoPassword = "Demo!S5#2026";
    private const string WeightVersion = "neutral-v1";

    public string Name => "demo-teacher-regular-cycle";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenantRepository = services.GetRequiredService<ITenantRepository>();
        if (await tenantRepository.FindBySlugAsync(TenantSlug, cancellationToken).ConfigureAwait(false) is not null)
            return;

        var tenantId = TenantId.New();
        // The studio and its default SPACE, together — a studio with no space can hold no class
        // (#2603): every slot below would throw `schedule.studio_has_no_space`.
        await StudioProvisioning.CreateStudioAsync(
            services, tenantId, "Demo S5 — Постійний цикл", TenantSlug, cancellationToken).ConfigureAwait(false);

        var faker = new Faker("uk") { Random = new Randomizer(20260105) };
        var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();

        var teacher = FlowOSUser.CreateTenantUser(TeacherEmail, tenantId);
        teacher.EmailConfirmed = true;
        ThrowIfFailed(await userManager.CreateAsync(teacher, DemoPassword).ConfigureAwait(false), "S5 teacher");

        var student1 = FlowOSUser.CreatePlatformUser(Student1Email);
        student1.EmailConfirmed = true;
        ThrowIfFailed(await userManager.CreateAsync(student1, DemoPassword).ConfigureAwait(false), "S5 student1");

        var student2 = FlowOSUser.CreatePlatformUser(Student2Email);
        student2.EmailConfirmed = true;
        ThrowIfFailed(await userManager.CreateAsync(student2, DemoPassword).ConfigureAwait(false), "S5 student2");

        var host = FlowOSUser.CreateTenantUser(HostEmail, tenantId);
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

        await services.GetRequiredService<ActivatePractitionerProfileHandler>()
            .HandleAsync(new ActivatePractitionerProfileCommand(new PractitionerProfileId(profileDto.Id)), cancellationToken)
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
        var now = DateTimeOffset.UtcNow;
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
        var conductedSlot = await services.GetRequiredService<CreateScheduleSlotHandler>()
            .HandleAsync(new CreateScheduleSlotCommand(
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
            .HandleAsync(new SealActOccurrenceCommand(tenantId, occurrenceId), cancellationToken)
            .ConfigureAwait(false);
    }

    private static void ThrowIfFailed(IdentityResult result, string label)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Demo seed failed ({label}): {string.Join("; ", result.Errors.Select(e => e.Description))}");
    }
}
