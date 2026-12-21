// SPDX-License-Identifier: Apache-2.0
using Bogus;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Studios;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Seeding;

// #6764 — a studio and the four teachers who stand in each collaboration state a person can be shown:
// working with it, invited and not yet answered, having asked it themselves and not yet been answered,
// and having left. The states are the ones the host row, the relationship section and the status-gated
// dock keys branch on (#6420), so one studio is enough to walk all of them.
// Idempotent: skips entirely if the demo-collab tenant already exists.
internal sealed class DemoCollaborationScenario : ISeedScenario
{
    internal const string TenantSlug = "demo-collab";
    public const string HostEmail = "collab.host@demo.flowos.ua";
    public const string ActiveTeacherEmail = "collab.active@demo.flowos.ua";
    public const string InvitedTeacherEmail = "collab.invited@demo.flowos.ua";
    public const string RequestingTeacherEmail = "collab.requested@demo.flowos.ua";
    public const string EndedTeacherEmail = "collab.ended@demo.flowos.ua";

    private static readonly IReadOnlyList<DemoPeople.ClassSpec> Classes =
    [
        new(1, 9, "Хатха для всіх", "Hatha", 14, "cover-1.jpg"),
        new(3, 18, "Вечірня Виньяса", "Vinyasa", 16, "cover-2.jpg"),
        new(6, 9, "Хатха для всіх", "Hatha", 14, "cover-1.jpg"),
        new(9, 18, "Вечірня Виньяса", "Vinyasa", 16, "cover-2.jpg"),
    ];

    public string Name => "demo-collaboration";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenants = services.GetRequiredService<ITenantRepository>();
        if (await tenants.FindBySlugAsync(TenantSlug, cancellationToken).ConfigureAwait(false) is { } existing)
        {
            var existingId = new TenantId(existing.Id.Value);
            await DemoPeople.EnsureStudioAddressAsync(services, TenantSlug, DemoPeople.Kyiv, cancellationToken).ConfigureAwait(false);
            var existingInstructor = await DemoPeople.EnsureHostOnRosterAsync(services, existingId, HostEmail, SeedImages.TeacherAvatars[0], cancellationToken)
                .ConfigureAwait(false);
            await DemoPeople.TopUpStudioClassesAsync(services, existingId, existingInstructor, Classes, cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        var tenantId = TenantId.New();
        await StudioProvisioning.CreateStudioAsync(
            services, tenantId, "Collab Studio — Київ", TenantSlug, cancellationToken, ["Hatha", "Vinyasa"])
            .ConfigureAwait(false);

        var faker = new Faker("uk") { Random = new Randomizer(20261001) };

        await DemoPeople.CreatePractitionerAsync(
            services, HostEmail, faker.Name.FullName(), Classes.Select(c => c.Discipline).Distinct().ToList(), tenantId, avatarFile: null, galleryFiles: [], cancellationToken)
            .ConfigureAwait(false);

        await DemoPeople.EnsureStudioAddressAsync(services, TenantSlug, DemoPeople.Kyiv, cancellationToken).ConfigureAwait(false);
        var instructor = await DemoPeople.EnsureHostOnRosterAsync(services, tenantId, HostEmail, SeedImages.TeacherAvatars[0], cancellationToken)
            .ConfigureAwait(false);
        await DemoPeople.TopUpStudioClassesAsync(services, tenantId, instructor, Classes, cancellationToken).ConfigureAwait(false);

        var studio = CollaborationParty.Studio(tenantId);

        var active = await CreateCollaboratorAsync(services, faker, ActiveTeacherEmail, 0, ["Hatha", "Yin"], cancellationToken)
            .ConfigureAwait(false);
        var activeInvite = await Invite(services, tenantId, active, studio, cancellationToken).ConfigureAwait(false);
        await services.GetRequiredService<AcceptCollaborationHandler>()
            .HandleAsync(new AcceptCollaborationCommand(
                CollaborationId.From(activeInvite.Id), CollaborationParty.Practitioner(active.ActorId)), cancellationToken)
            .ConfigureAwait(false);

        var invited = await CreateCollaboratorAsync(services, faker, InvitedTeacherEmail, 1, ["Vinyasa"], cancellationToken)
            .ConfigureAwait(false);
        await Invite(services, tenantId, invited, studio, cancellationToken).ConfigureAwait(false);

        // The teacher asking the studio — since #4785 an invitation travels in both directions, and the
        // record remembers who started it, so this row waits on the STUDIO where the one above waits on
        // the teacher.
        var requesting = await CreateCollaboratorAsync(services, faker, RequestingTeacherEmail, 2, ["Pilates"], cancellationToken)
            .ConfigureAwait(false);
        await Invite(services, tenantId, requesting, CollaborationParty.Practitioner(requesting.ActorId), cancellationToken)
            .ConfigureAwait(false);

        var ended = await CreateCollaboratorAsync(services, faker, EndedTeacherEmail, 3, ["Ashtanga"], cancellationToken)
            .ConfigureAwait(false);
        var endedInvite = await Invite(services, tenantId, ended, studio, cancellationToken).ConfigureAwait(false);
        var endedId = CollaborationId.From(endedInvite.Id);
        await services.GetRequiredService<AcceptCollaborationHandler>()
            .HandleAsync(new AcceptCollaborationCommand(endedId, CollaborationParty.Practitioner(ended.ActorId)), cancellationToken)
            .ConfigureAwait(false);
        await services.GetRequiredService<EndCollaborationHandler>()
            .HandleAsync(new EndCollaborationCommand(endedId, StudioCollaborationEndReasons.ScheduleChanged, studio), cancellationToken)
            .ConfigureAwait(false);
    }

    private static Task<DemoPeople.Practitioner> CreateCollaboratorAsync(
        IServiceProvider services, Faker faker, string email, int index, string[] disciplines, CancellationToken cancellationToken) =>
        DemoPeople.CreatePractitionerAsync(
            services, email, faker.Name.FullName(), disciplines, hostTenantId: null,
            SeedImages.CollaboratorAvatars[index], SeedImages.GallerySlice(index, 4), cancellationToken);

    private static Task<FlowOS.Modules.Practitioner.Application.Queries.CollaborationDto> Invite(
        IServiceProvider services, TenantId tenantId, DemoPeople.Practitioner teacher, CollaborationParty invitedBy,
        CancellationToken cancellationToken) =>
        services.GetRequiredService<InviteCollaborationHandler>()
            .HandleAsync(new InviteCollaborationCommand(tenantId, teacher.ActorId, teacher.ProfileId, invitedBy), cancellationToken);
}
