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

// #10061 — the verification stand: one studio whose collaborations stand in EVERY state a board
// verification needs to measure, so a pass over a route does not first have to make its own data by hand
// (the pass of #10039 stopped on exactly that). Beyond what demo-collaboration seeds it adds the PAUSED
// state, in both directions, because PausedBy decides which side may resume.
//
// Test data by construction: the tenant slug is Slug and every account lives under EmailDomain, so
// anything this scenario made is found by those two names and by nothing else. That is the marker the
// cleanup layer of the stack keys on; do not give this tenant an address or a real phone. Its classes are made by verification-stand-classes (#10134), under the same marker.
// Idempotent: skips entirely if the tenant already exists.
internal sealed class VerificationStandScenario : ISeedScenario
{
    public const string Slug = "vstand";
    public const string EmailDomain = "vstand.flowos.ua";
    public const string HostEmail = "vstand.host@" + EmailDomain;
    public const string ActiveTeacherEmail = "vstand.active@" + EmailDomain;
    public const string InvitedTeacherEmail = "vstand.invited@" + EmailDomain;
    public const string RequestingTeacherEmail = "vstand.requested@" + EmailDomain;
    public const string PausedByStudioTeacherEmail = "vstand.paused-by-studio@" + EmailDomain;
    public const string PausedByTeacherTeacherEmail = "vstand.paused-by-teacher@" + EmailDomain;
    public const string EndedTeacherEmail = "vstand.ended@" + EmailDomain;

    public string Name => "verification-stand";

    public async Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var tenants = services.GetRequiredService<ITenantRepository>();
        if (await tenants.FindBySlugAsync(Slug, cancellationToken).ConfigureAwait(false) is not null)
            return;

        var tenantId = TenantId.New();
        await StudioProvisioning.CreateStudioAsync(
            services, tenantId, "Verification Stand", Slug, cancellationToken, ["Hatha"])
            .ConfigureAwait(false);

        var faker = new Faker("uk") { Random = new Randomizer(20261110) };

        await DemoPeople.CreatePractitionerAsync(
            services, HostEmail, faker.Name.FullName(), ["Hatha"], tenantId, avatarFile: null, galleryFiles: [], cancellationToken)
            .ConfigureAwait(false);

        var studio = CollaborationParty.Studio(tenantId);

        var active = await CreateTeacherAsync(services, faker, ActiveTeacherEmail, cancellationToken).ConfigureAwait(false);
        await AcceptedAsync(services, tenantId, active, studio, cancellationToken).ConfigureAwait(false);

        var invited = await CreateTeacherAsync(services, faker, InvitedTeacherEmail, cancellationToken).ConfigureAwait(false);
        await InviteAsync(services, tenantId, invited, studio, cancellationToken).ConfigureAwait(false);

        var requesting = await CreateTeacherAsync(services, faker, RequestingTeacherEmail, cancellationToken).ConfigureAwait(false);
        await InviteAsync(services, tenantId, requesting, CollaborationParty.Practitioner(requesting.ActorId), cancellationToken)
            .ConfigureAwait(false);

        var pausedByStudio = await CreateTeacherAsync(services, faker, PausedByStudioTeacherEmail, cancellationToken).ConfigureAwait(false);
        var pausedByStudioId = await AcceptedAsync(services, tenantId, pausedByStudio, studio, cancellationToken).ConfigureAwait(false);
        await services.GetRequiredService<PauseCollaborationHandler>()
            .HandleAsync(new PauseCollaborationCommand(pausedByStudioId, studio), cancellationToken)
            .ConfigureAwait(false);

        var pausedByTeacher = await CreateTeacherAsync(services, faker, PausedByTeacherTeacherEmail, cancellationToken).ConfigureAwait(false);
        var pausedByTeacherId = await AcceptedAsync(services, tenantId, pausedByTeacher, studio, cancellationToken).ConfigureAwait(false);
        await services.GetRequiredService<PauseCollaborationHandler>()
            .HandleAsync(
                new PauseCollaborationCommand(pausedByTeacherId, CollaborationParty.Practitioner(pausedByTeacher.ActorId)),
                cancellationToken)
            .ConfigureAwait(false);

        var ended = await CreateTeacherAsync(services, faker, EndedTeacherEmail, cancellationToken).ConfigureAwait(false);
        var endedId = await AcceptedAsync(services, tenantId, ended, studio, cancellationToken).ConfigureAwait(false);
        await services.GetRequiredService<EndCollaborationHandler>()
            .HandleAsync(new EndCollaborationCommand(endedId, StudioCollaborationEndReasons.ScheduleChanged, studio), cancellationToken)
            .ConfigureAwait(false);
    }

    private static Task<DemoPeople.Practitioner> CreateTeacherAsync(
        IServiceProvider services, Faker faker, string email, CancellationToken cancellationToken) =>
        DemoPeople.CreatePractitionerAsync(
            services, email, faker.Name.FullName(), ["Hatha"], hostTenantId: null,
            avatarFile: null, galleryFiles: [], cancellationToken);

    private static async Task<CollaborationId> InviteAsync(
        IServiceProvider services, TenantId tenantId, DemoPeople.Practitioner teacher, CollaborationParty invitedBy,
        CancellationToken cancellationToken)
    {
        var dto = await services.GetRequiredService<InviteCollaborationHandler>()
            .HandleAsync(new InviteCollaborationCommand(tenantId, teacher.ActorId, teacher.ProfileId, invitedBy), cancellationToken)
            .ConfigureAwait(false);
        return CollaborationId.From(dto.Id);
    }

    private static async Task<CollaborationId> AcceptedAsync(
        IServiceProvider services, TenantId tenantId, DemoPeople.Practitioner teacher, CollaborationParty studio,
        CancellationToken cancellationToken)
    {
        var id = await InviteAsync(services, tenantId, teacher, studio, cancellationToken).ConfigureAwait(false);
        await services.GetRequiredService<AcceptCollaborationHandler>()
            .HandleAsync(new AcceptCollaborationCommand(id, CollaborationParty.Practitioner(teacher.ActorId)), cancellationToken)
            .ConfigureAwait(false);
        return id;
    }
}
