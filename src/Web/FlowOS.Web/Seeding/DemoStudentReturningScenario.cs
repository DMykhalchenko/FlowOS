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
// The student is booked on one class and the studio proposes to move that booking to another: the row «Простір пропонує перенести запис» of the help article «Коли щось чекає на вашу відповідь» (#10626).
// The action item is the product's own, opened from the event, so the outbox is drained at the end.
// Idempotent: skips entirely if the demo-s3 tenant already exists.
internal sealed class DemoStudentReturningScenario : ISeedScenario
{
    internal const string TenantSlug = "demo-s3";
    public const string StudentEmail = "s3.student@demo.flowos.ua";
    public const string TeacherEmail = "s3.teacher@demo.flowos.ua";
    public const string HostEmail = "s3.host@demo.flowos.ua";
    public const string DemoPassword = "Demo!S3#2026";
    internal const string BookedClassTitle = "Інь-йога для початківців";
    internal const string ProposedClassTitle = "Інь-йога, вечірня група";
    internal const int BookedClassInDays = 2;
    internal const int ProposedClassInDays = 4;
    private const string HostDisplayName = "Олена Гнатюк";
    private const string WeightVersion = "neutral-v1";
    private const int ClassHourUtc = 16;
    private const int Capacity = 8;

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
        // A reset runs only this state's scenario, so the synthetic number is confirmed here: an account without a confirmed phone is held on «Безпека».
        student.PhoneNumberConfirmed = SeedPhones.IsSynthetic(student.PhoneNumber);
        ThrowIfFailed(await userManager.CreateAsync(student, DemoPassword).ConfigureAwait(false), "S3 student");

        var teacher = FlowOSUser.CreateTenantUser(SeedPhones.For(TeacherEmail), tenantId, TeacherEmail);
        teacher.EmailConfirmed = true;
        teacher.PhoneNumberConfirmed = SeedPhones.IsSynthetic(teacher.PhoneNumber);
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

        var host = await DemoPeople.CreatePractitionerAsync(
            services, HostEmail, HostDisplayName, ["Yin"], tenantId, avatarFile: null, galleryFiles: [], cancellationToken).ConfigureAwait(false);
        var clientId = await services.GetRequiredService<ResolveOrCreateLinkedClientHandler>()
            .HandleAsync(new ResolveOrCreateLinkedClientCommand(tenantId, studentActorId, StudentEmail), cancellationToken)
            .ConfigureAwait(false);

        var watermark = await DemoPeople.OutboxWatermarkAsync(services, cancellationToken).ConfigureAwait(false);

        // Upcoming slot — the "next step" the returning student navigates to.
        var today = new DateTimeOffset(SeedClock.Now(services).UtcDateTime.Date, TimeSpan.Zero);
        var bookedStart = today.AddDays(BookedClassInDays).AddHours(ClassHourUtc);
        var proposedStart = today.AddDays(ProposedClassInDays).AddHours(ClassHourUtc);
        var instructorId = new StudioInstructorId(instructorDto.Id);
        var bookedSlot = await OpenClassAsync(services, tenantId, BookedClassTitle, bookedStart, instructorId, cancellationToken).ConfigureAwait(false);
        var proposedSlot = await OpenClassAsync(services, tenantId, ProposedClassTitle, proposedStart, instructorId, cancellationToken).ConfigureAwait(false);

        var booking = await services.GetRequiredService<CreateBookingHandler>().HandleAsync(
            new CreateBookingCommand(
                tenantId, new ClientId(clientId.Value), bookedSlot, Capacity,
                TenantSuspended: false, BookerIsSlotInstructor: false, SlotStartUtc: bookedStart,
                SlotStatusIsBookingOpen: true, MembershipId: null)
            { Author = BookingAuthor.Person },
            cancellationToken).ConfigureAwait(false);

        await services.GetRequiredService<ProposeBookingTransferHandler>().HandleAsync(
            new ProposeBookingTransferCommand(
                host.ActorId, studentActorId, new BookingId(booking.Id), bookedStart, tenantId, proposedSlot, Capacity,
                AnswerIsNewSlotInstructor: false, NewSlotStatusIsBookingOpen: true, NewSlotStartUtc: proposedStart),
            cancellationToken).ConfigureAwait(false);

        await DemoPeople.DrainOutboxAsync(services, watermark, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<SlotId> OpenClassAsync(
        IServiceProvider services, TenantId tenantId, string title, DateTimeOffset start, StudioInstructorId instructorId, CancellationToken cancellationToken)
    {
        var slot = await services.GetRequiredService<CreateScheduleSlotHandler>()
            .HandleAsync(new CreateScheduleSlotCommand(tenantId, title, start, start.AddHours(1), Capacity, "Yin", InstructorId: instructorId), cancellationToken)
            .ConfigureAwait(false);
        await services.GetRequiredService<OpenSlotForBookingHandler>()
            .HandleAsync(new OpenSlotForBookingCommand(tenantId, new ScheduleSlotId(slot.Id)), cancellationToken)
            .ConfigureAwait(false);
        return new SlotId(slot.Id);
    }

    private static void ThrowIfFailed(IdentityResult result, string label)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException(
                $"Demo seed failed ({label}): {string.Join("; ", result.Errors.Select(e => e.Description))}");
    }
}
