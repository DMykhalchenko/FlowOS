// SPDX-License-Identifier: Apache-2.0
using Bogus;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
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

namespace FlowOS.Web.Seeding;

// S3 — Учень (returning) / Повернення (TRC-VERIFY-SCENARIOS-001)
// Seeds a returning student with 3 AttendanceConfirmed trust acts (balance=3, SaturationStep=1
// → trust-light on), a teacher, and an upcoming open slot so the "next step" has a target.
// Trust-light threshold: SaturationThresholds[1]=3m; 3 acts × delta 1.0 = balance 3.
// Idempotent: skips entirely if the demo-s3 tenant already exists.
internal sealed class DemoStudentReturningScenario : ISeedScenario
{
    internal const string TenantSlug = "demo-s3";
    public const string StudentEmail = "s3.student@demo.flowos.ua";
    public const string TeacherEmail = "s3.teacher@demo.flowos.ua";
    public const string DemoPassword = "Demo!S3#2026";
    private const string WeightVersion = "neutral-v1";

    public string Name => "demo-student-returning";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenantRepository = services.GetRequiredService<ITenantRepository>();
        if (await tenantRepository.FindBySlugAsync(TenantSlug, cancellationToken).ConfigureAwait(false) is not null)
            return;

        var tenantId = TenantId.New();
        // The studio and its default SPACE, together — a studio with no space can hold no class
        // (#2603): every slot below would throw `schedule.studio_has_no_space`.
        await StudioProvisioning.CreateStudioAsync(
            services, tenantId, "Demo S3 — Повернення", TenantSlug, cancellationToken).ConfigureAwait(false);

        var faker = new Faker("uk") { Random = new Randomizer(20260103) };
        var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();

        var student = FlowOSUser.CreatePlatformUser(SeedPhones.For(StudentEmail), StudentEmail);
        student.EmailConfirmed = true;
        ThrowIfFailed(await userManager.CreateAsync(student, DemoPassword).ConfigureAwait(false), "S3 student");

        var teacher = FlowOSUser.CreateTenantUser(SeedPhones.For(TeacherEmail), tenantId, TeacherEmail);
        teacher.EmailConfirmed = true;
        ThrowIfFailed(await userManager.CreateAsync(teacher, DemoPassword).ConfigureAwait(false), "S3 teacher");

        var roleManager = services.GetRequiredService<RoleManager<FlowOSRole>>();
        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Teacher))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Teacher)).ConfigureAwait(false);
        await userManager.AddToRoleAsync(teacher, FlowOSRoles.Teacher).ConfigureAwait(false);

        var studentActorId = new PlatformActorId(student.Id);
        var teacherActorId = new PlatformActorId(teacher.Id);

        // Teacher profile — needed as the shared-act co-participant.
        var profileDto = await services.GetRequiredService<CreatePractitionerProfileHandler>()
            .HandleAsync(new CreatePractitionerProfileCommand(teacherActorId, faker.Name.FullName()), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<AddDisciplineHandler>()
            .HandleAsync(new AddDisciplineCommand(new PractitionerProfileId(profileDto.Id), "Yin", "Yoga"), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<ActivatePractitionerProfileHandler>()
            .HandleAsync(new ActivatePractitionerProfileCommand(new PractitionerProfileId(profileDto.Id)), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<OpenTrustLedgerHandler>()
            .HandleAsync(new OpenTrustLedgerCommand(teacherActorId), cancellationToken)
            .ConfigureAwait(false);

        // Student trust ledger — required before AppendActEntry.
        await services.GetRequiredService<OpenTrustLedgerHandler>()
            .HandleAsync(new OpenTrustLedgerCommand(studentActorId), cancellationToken)
            .ConfigureAwait(false);

        // 3 × AttendanceConfirmed → balance = 3 → SaturationStep = 1 → trust-light on.
        var appendAct = services.GetRequiredService<AppendActEntryHandler>();
        var studentRef = TrustSubjectRef.From(studentActorId);
        var teacherRef = TrustSubjectRef.From(teacherActorId);
        var version = new WeightConfigVersion(WeightVersion);
        IReadOnlyList<TrustSubjectRef> subjects = [studentRef, teacherRef];

        for (var i = 0; i < 3; i++)
        {
            await appendAct.HandleAsync(
                new AppendActEntryCommand(
                    studentActorId,
                    TrustActType.AttendanceConfirmed,
                    studentRef,
                    subjects,
                    version,
                    DisciplineName: "Yin",
                    Role: ActRole.Student),
                cancellationToken).ConfigureAwait(false);
        }

        var instructorDto = await services.GetRequiredService<CreateStudioInstructorHandler>()
            .HandleAsync(new CreateStudioInstructorCommand(tenantId, faker.Name.FullName()), cancellationToken)
            .ConfigureAwait(false);
        await services.GetRequiredService<LinkInstructorActorHandler>()
            .HandleAsync(new LinkInstructorActorCommand(tenantId, new StudioInstructorId(instructorDto.Id), teacherActorId), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<ProvisionStudentProfileHandler>()
            .HandleAsync(new ProvisionStudentProfileCommand(studentActorId, faker.Name.FullName()), cancellationToken)
            .ConfigureAwait(false);
        await services.GetRequiredService<SetStudentDisciplinePreferencesHandler>()
            .HandleAsync(new SetStudentDisciplinePreferencesCommand(studentActorId, ["Yin"]), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<FollowActorHandler>()
            .HandleAsync(new FollowActorCommand(studentActorId, teacherActorId), cancellationToken)
            .ConfigureAwait(false);

        // Upcoming slot — the "next step" the returning student navigates to.
        var now = SeedClock.Now(services);
        var slotDto = await services.GetRequiredService<CreateScheduleSlotHandler>()
            .HandleAsync(new CreateScheduleSlotCommand(
                tenantId,
                faker.Lorem.Sentence(3),
                now.AddDays(2),
                now.AddDays(2).AddHours(1),
                8,
                "Yin",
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
