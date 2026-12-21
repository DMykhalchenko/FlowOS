// SPDX-License-Identifier: Apache-2.0
using Bogus;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.LearningPaths.Application.Commands;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Web.Studios;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Seeding;

// #6764 — a studio's own learning plan with students enrolled at each point of the road: finished,
// part-way, and withdrawn. Studio-owned plans enrol the studio's CLIENT (the CRM record), where a
// teacher's own plan enrols the person (DEC-146 (item 5 is DEC-154's)) — the teacher half lives in DemoSoloTeacherScenario.
// Idempotent: skips entirely if the demo-plans tenant already exists.
internal sealed class DemoLearningPlansScenario : ISeedScenario
{
    internal const string TenantSlug = "demo-plans";
    public const string HostEmail = "plans.host@demo.flowos.ua";
    public const string FinishedStudentEmail = "plans.finished@demo.flowos.ua";
    public const string ProgressStudentEmail = "plans.progress@demo.flowos.ua";
    public const string WithdrawnStudentEmail = "plans.withdrawn@demo.flowos.ua";

    // The first two echo the studio's own plan, «Хатха для початківців», so the page and the plan tell one story.
    private static readonly IReadOnlyList<DemoPeople.ClassSpec> Classes =
    [
        new(2, 10, "Хатха для початківців", "Hatha", 12, "cover-3.jpg"),
        new(5, 10, "Хатха для початківців", "Hatha", 12, "cover-3.jpg"),
        new(7, 19, "Vinyasa Flow", "Vinyasa", 14, "cover-4.jpg"),
        new(11, 10, "Хатха для початківців", "Hatha", 12, "cover-3.jpg"),
    ];

    public string Name => "demo-learning-plans";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenants = services.GetRequiredService<ITenantRepository>();
        if (await tenants.FindBySlugAsync(TenantSlug, cancellationToken).ConfigureAwait(false) is { } existing)
        {
            var existingId = new TenantId(existing.Id.Value);
            await DemoPeople.EnsureStudioAddressAsync(services, TenantSlug, DemoPeople.KyivPodil, cancellationToken).ConfigureAwait(false);
            var existingInstructor = await DemoPeople.EnsureHostOnRosterAsync(services, existingId, HostEmail, SeedImages.TeacherAvatars[2], cancellationToken)
                .ConfigureAwait(false);
            await DemoPeople.TopUpStudioClassesAsync(services, existingId, existingInstructor, Classes, cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        var tenantId = TenantId.New();
        await StudioProvisioning.CreateStudioAsync(
            services, tenantId, "Plans Studio — Київ", TenantSlug, cancellationToken, ["Hatha", "Vinyasa"])
            .ConfigureAwait(false);

        var faker = new Faker("uk") { Random = new Randomizer(20261003) };
        await DemoPeople.CreatePractitionerAsync(
            services, HostEmail, faker.Name.FullName(), Classes.Select(c => c.Discipline).Distinct().ToList(), tenantId, avatarFile: null, galleryFiles: [], cancellationToken)
            .ConfigureAwait(false);

        await DemoPeople.EnsureStudioAddressAsync(services, TenantSlug, DemoPeople.KyivPodil, cancellationToken).ConfigureAwait(false);
        var instructor = await DemoPeople.EnsureHostOnRosterAsync(services, tenantId, HostEmail, SeedImages.TeacherAvatars[2], cancellationToken)
            .ConfigureAwait(false);
        await DemoPeople.TopUpStudioClassesAsync(services, tenantId, instructor, Classes, cancellationToken).ConfigureAwait(false);

        var owner = PlanOwner.Studio(tenantId);
        var plan = await DemoLearningPlans.CreatePublishedAsync(
            services, owner, "hatha-for-beginners", "Хатха для початківців",
            ["Дихання та постава", "Базові асани", "Послідовність Сур'я Намаскар", "Закріплення практики"],
            cancellationToken).ConfigureAwait(false);

        var enrol = services.GetRequiredService<EnrolStudentHandler>();
        var markComplete = services.GetRequiredService<MarkStepCompleteHandler>();

        var finished = await EnrolledClientAsync(services, tenantId, faker, FinishedStudentEmail, 0, cancellationToken).ConfigureAwait(false);
        var finishedEnrollment = await enrol
            .HandleAsync(new EnrolStudentCommand(owner, plan.Id, finished), cancellationToken).ConfigureAwait(false);
        foreach (var step in plan.Steps)
            await markComplete
                .HandleAsync(new MarkStepCompleteCommand(owner, new EnrollmentId(finishedEnrollment.EnrollmentId), step), cancellationToken)
                .ConfigureAwait(false);

        var progress = await EnrolledClientAsync(services, tenantId, faker, ProgressStudentEmail, 1, cancellationToken).ConfigureAwait(false);
        var progressEnrollment = await enrol
            .HandleAsync(new EnrolStudentCommand(owner, plan.Id, progress), cancellationToken).ConfigureAwait(false);
        foreach (var step in plan.Steps.Take(2))
            await markComplete
                .HandleAsync(new MarkStepCompleteCommand(owner, new EnrollmentId(progressEnrollment.EnrollmentId), step), cancellationToken)
                .ConfigureAwait(false);

        var withdrawn = await EnrolledClientAsync(services, tenantId, faker, WithdrawnStudentEmail, 2, cancellationToken).ConfigureAwait(false);
        var withdrawnEnrollment = await enrol
            .HandleAsync(new EnrolStudentCommand(owner, plan.Id, withdrawn), cancellationToken).ConfigureAwait(false);
        await services.GetRequiredService<WithdrawEnrollmentHandler>()
            .HandleAsync(new WithdrawEnrollmentCommand(owner, new EnrollmentId(withdrawnEnrollment.EnrollmentId)), cancellationToken)
            .ConfigureAwait(false);
    }

    private static async Task<EnrollmentSubject> EnrolledClientAsync(
        IServiceProvider services, TenantId tenantId, Faker faker, string email, int index, CancellationToken cancellationToken)
    {
        var actorId = await DemoPeople.CreateStudentAsync(
            services, email, faker.Name.FullName(), SeedImages.StudentAvatars[index], cancellationToken).ConfigureAwait(false);
        var clientId = await services.GetRequiredService<ResolveOrCreateLinkedClientHandler>()
            .HandleAsync(new ResolveOrCreateLinkedClientCommand(tenantId, actorId, email), cancellationToken)
            .ConfigureAwait(false);
        return EnrollmentSubject.OfClient(clientId.Value);
    }
}
