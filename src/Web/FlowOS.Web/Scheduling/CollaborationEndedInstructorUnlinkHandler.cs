// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Scheduling;

// #4390 — StudioCollaboration.End() has raised CollaborationEnded since it was written, with zero
// consumers: a StudioInstructor roster row stayed LinkedActorId-set (selectable/bookable on the
// create-class form) indefinitely after the collaboration that consented to the link actually ended.
// #4377 is what made that link functionally real for the first time, so this staleness only became a
// live problem once that PR shipped.
//
// Lives in the Web layer for the same reason CollaborationActivatedInstructorRosterHandler does:
// Practitioner must not reference Scheduling (AGENTS.md), and Web is the composition root.
public sealed class CollaborationEndedInstructorUnlinkHandler : IOutboxEventHandler
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<CollaborationEndedInstructorUnlinkHandler> _logger;

    public CollaborationEndedInstructorUnlinkHandler(
        IServiceScopeFactory scopeFactory,
        ILogger<CollaborationEndedInstructorUnlinkHandler> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public string EventType => typeof(FlowOS.Modules.Practitioner.Domain.Events.CollaborationEnded).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<CollaborationEndedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.collaboration_ended_unreadable");

        using var scope = _scopeFactory.CreateScope();
        var instructors = scope.ServiceProvider.GetRequiredService<IStudioInstructorRepository>();

        // Idempotency, scoped by actor+tenant like the Activated handler's own check — a redelivered
        // message, or one arriving after the row was already unlinked by some other path, must be a
        // no-op rather than call Unlink() on a row with nothing to unlink (which throws).
        var linked = await instructors.GetByLinkedActorIdsAsync([payload.PractitionerActorId], cancellationToken).ConfigureAwait(false);
        var instructor = linked.FirstOrDefault(i => i.TenantId == payload.TenantId);
        if (instructor is null)
        {
            _logger.LogDebug(
                "No StudioInstructor row linked to actor {ActorId} in tenant {TenantId}; nothing to unlink.",
                payload.PractitionerActorId.Value, payload.TenantId.Value);
            return;
        }

        instructor.Unlink();

        // #6792 — an unlinked row is a faceless placeholder, and the studio's public page lists every row
        // by name, so a departed collaborator would stay on it as a current teacher. Remove it when
        // nothing references it. The delete handler reads the SAME tracked row (one scope, one DbContext)
        // and saves, so the unlink and the removal commit together. A referenced row — the teacher's
        // classes are history — is refused by the handler and stays, unlinked; only the unlink is saved.
        var delete = scope.ServiceProvider.GetRequiredService<DeleteStudioInstructorHandler>();
        try
        {
            await delete.HandleAsync(new DeleteStudioInstructorCommand(payload.TenantId, instructor.Id), cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message == "scheduling.instructor_delete_referenced")
        {
            await instructors.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private sealed record CollaborationEndedPayload(TenantId TenantId, PlatformActorId PractitionerActorId);
}
