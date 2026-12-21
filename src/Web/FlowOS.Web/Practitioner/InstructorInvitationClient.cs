// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Persistence;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Invitations;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Web.Practitioner;

// #7437 — the Web door onto an instructor's invitation by phone. Every operation resolves its handlers from
// a fresh child scope (ADR-0014): the circuit's DbContext is shared by every component on screen, and an
// invitation sent while the roster behind it is still loading would race on it.
public interface IInstructorInvitationClient
{
    Task<InstructorInvitationIssued> InviteAsync(
        TenantId tenantId, Guid targetStudioInstructorId, string inviteeName, string phone, string inviteLinkBase,
        CancellationToken cancellationToken);

    // #7443 — the instructors (StudioInstructor ids) with an invitation still waiting for an answer.
    Task<IReadOnlySet<Guid>> GetPendingTargetsAsync(TenantId tenantId, CancellationToken cancellationToken);

    Task RevokeAsync(TenantId tenantId, InstructorInvitationId invitationId, CancellationToken cancellationToken);

    Task<InstructorInvitationPreview> PreviewAsync(string token, CancellationToken cancellationToken);

    Task<AcceptedInstructorInvitation> AcceptAsync(string token, PlatformActorId actorId, CancellationToken cancellationToken);
}

internal sealed class InstructorInvitationClient : IInstructorInvitationClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public InstructorInvitationClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<InstructorInvitationIssued> InviteAsync(
        TenantId tenantId, Guid targetStudioInstructorId, string inviteeName, string phone, string inviteLinkBase,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<InviteInstructorByPhoneHandler>()
            .HandleAsync(
                new InviteInstructorByPhoneCommand(tenantId, targetStudioInstructorId, inviteeName, phone, inviteLinkBase),
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlySet<Guid>> GetPendingTargetsAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var targets = await scope.ServiceProvider.GetRequiredService<GetPendingInstructorInvitationsHandler>()
            .HandleAsync(new GetPendingInstructorInvitationsQuery(tenantId), cancellationToken)
            .ConfigureAwait(false);
        return targets.ToHashSet();
    }

    public async Task RevokeAsync(TenantId tenantId, InstructorInvitationId invitationId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<RevokeInstructorInvitationHandler>()
            .HandleAsync(new RevokeInstructorInvitationCommand(tenantId, invitationId), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<InstructorInvitationPreview> PreviewAsync(string token, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GetInstructorInvitationPreviewHandler>()
            .HandleAsync(token, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<AcceptedInstructorInvitation> AcceptAsync(
        string token, PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        try
        {
            return await scope.ServiceProvider.GetRequiredService<AcceptInstructorInvitationHandler>()
                .HandleAsync(new AcceptInstructorInvitationCommand(token, actorId), cancellationToken)
                .ConfigureAwait(false);
        }
        // The row version lost a race with another tap on the same link: report what the winner made true.
        catch (DbUpdateConcurrencyException ex) when (!ex.IsDatabaseAbort())
        {
            throw new InvalidOperationException("practitioner.instructor_invitation_already_accepted");
        }
    }
}
