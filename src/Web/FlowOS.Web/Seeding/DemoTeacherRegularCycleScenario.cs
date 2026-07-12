using Bogus;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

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
        await tenantRepository.AddAsync(
            Tenant.Create(tenantId, "Demo S5 — Постійний цикл", TenantSlug),
            cancellationToken).ConfigureAwait(false);
        await tenantRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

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

        var teacherActorId = new PlatformActorId(teacher.Id);
        var student1ActorId = new PlatformActorId(student1.Id);
        var student2ActorId = new PlatformActorId(student2.Id);

        var roleManager = services.GetRequiredService<RoleManager<FlowOSRole>>();
        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Teacher))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Teacher)).ConfigureAwait(false);
        await userManager.AddToRoleAsync(teacher, FlowOSRoles.Teacher).ConfigureAwait(false);

        var profileDto = await services.GetRequiredService<CreatePractitionerProfileHandler>()
            .HandleAsync(new CreatePractitionerProfileCommand(teacherActorId, faker.Name.FullName()), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<AddDisciplineHandler>()
            .HandleAsync(new AddDisciplineCommand(new PractitionerProfileId(profileDto.Id), "Pilates", "Yoga"), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<ActivatePractitionerProfileHandler>()
            .HandleAsync(new ActivatePractitionerProfileCommand(new PractitionerProfileId(profileDto.Id)), cancellationToken)
            .ConfigureAwait(false);

        var openLedger = services.GetRequiredService<OpenTrustLedgerHandler>();
        await openLedger.HandleAsync(new OpenTrustLedgerCommand(teacherActorId), cancellationToken).ConfigureAwait(false);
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
    }

    private static void ThrowIfFailed(IdentityResult result, string label)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Demo seed failed ({label}): {string.Join("; ", result.Errors.Select(e => e.Description))}");
    }
}
