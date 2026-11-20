// SPDX-License-Identifier: Apache-2.0
using Bogus;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Studios;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Seeding;

// S2 — Учень (new) / Перше бронювання (TRC-VERIFY-SCENARIOS-001)
// Seeds a verified student and an open bookable slot so the Activation walkthrough can
// exercise the verification-gate checkpoint (browse open; booking requires verified contact).
// The student does NOT book here — the walkthrough completes the booking.
// Idempotent: skips entirely if the demo-s2 tenant already exists.
internal sealed class DemoStudentFirstBookingScenario : ISeedScenario
{
    internal const string TenantSlug = "demo-s2";
    public const string StudentEmail = "s2.student@demo.flowos.ua";
    public const string TeacherEmail = "s2.teacher@demo.flowos.ua";
    public const string DemoPassword = "Demo!S2#2026";

    public string Name => "demo-student-first-booking";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenantRepository = services.GetRequiredService<ITenantRepository>();
        if (await tenantRepository.FindBySlugAsync(TenantSlug, cancellationToken).ConfigureAwait(false) is not null)
            return;

        var tenantId = TenantId.New();
        // The studio and its default SPACE, together — a studio with no space can hold no class
        // (#2603): every slot below would throw `schedule.studio_has_no_space`.
        await StudioProvisioning.CreateStudioAsync(
            services, tenantId, "Demo S2 — Перше бронювання", TenantSlug, cancellationToken).ConfigureAwait(false);

        var faker = new Faker("uk") { Random = new Randomizer(20260102) };
        var userManager = services.GetRequiredService<UserManager<FlowOSUser>>();

        // Verified student — past the gate, ready to book.
        var student = FlowOSUser.CreatePlatformUser(SeedPhones.For(StudentEmail), StudentEmail);
        student.EmailConfirmed = true;
        ThrowIfFailed(await userManager.CreateAsync(student, DemoPassword).ConfigureAwait(false), "S2 student");

        // Teacher with an open bookable slot.
        var teacher = FlowOSUser.CreateTenantUser(SeedPhones.For(TeacherEmail), tenantId, TeacherEmail);
        teacher.EmailConfirmed = true;
        ThrowIfFailed(await userManager.CreateAsync(teacher, DemoPassword).ConfigureAwait(false), "S2 teacher");

        var roleManager = services.GetRequiredService<RoleManager<FlowOSRole>>();
        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Teacher))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Teacher)).ConfigureAwait(false);
        await userManager.AddToRoleAsync(teacher, FlowOSRoles.Teacher).ConfigureAwait(false);

        var teacherActorId = new PlatformActorId(teacher.Id);

        var profileDto = await services.GetRequiredService<CreatePractitionerProfileHandler>()
            .HandleAsync(new CreatePractitionerProfileCommand(teacherActorId, faker.Name.FullName()), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<AddDisciplineHandler>()
            .HandleAsync(new AddDisciplineCommand(new PractitionerProfileId(profileDto.Id), "Vinyasa", "Yoga"), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<ActivatePractitionerProfileHandler>()
            .HandleAsync(new ActivatePractitionerProfileCommand(new PractitionerProfileId(profileDto.Id)), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<OpenTrustLedgerHandler>()
            .HandleAsync(new OpenTrustLedgerCommand(teacherActorId), cancellationToken)
            .ConfigureAwait(false);

        var instructorDto = await services.GetRequiredService<CreateStudioInstructorHandler>()
            .HandleAsync(new CreateStudioInstructorCommand(tenantId, faker.Name.FullName()), cancellationToken)
            .ConfigureAwait(false);
        await services.GetRequiredService<LinkInstructorActorHandler>()
            .HandleAsync(new LinkInstructorActorCommand(tenantId, new StudioInstructorId(instructorDto.Id), teacherActorId), cancellationToken)
            .ConfigureAwait(false);

        var studentActorId = new PlatformActorId(student.Id);

        await services.GetRequiredService<ProvisionStudentProfileHandler>()
            .HandleAsync(new ProvisionStudentProfileCommand(studentActorId, faker.Name.FullName()), cancellationToken)
            .ConfigureAwait(false);
        await services.GetRequiredService<SetStudentDisciplinePreferencesHandler>()
            .HandleAsync(new SetStudentDisciplinePreferencesCommand(studentActorId, ["Vinyasa"]), cancellationToken)
            .ConfigureAwait(false);

        await services.GetRequiredService<FollowActorHandler>()
            .HandleAsync(new FollowActorCommand(studentActorId, teacherActorId), cancellationToken)
            .ConfigureAwait(false);

        var now = SeedClock.Now(services);
        var slotDto = await services.GetRequiredService<CreateScheduleSlotHandler>()
            .HandleAsync(new CreateScheduleSlotCommand(
                tenantId,
                faker.Lorem.Sentence(3),
                now.AddDays(4),
                now.AddDays(4).AddHours(1),
                10,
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
