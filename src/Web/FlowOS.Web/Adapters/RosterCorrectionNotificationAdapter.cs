// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Adapters;

// DEC-390 (#9161) — tells a person their mark on an already-closed class was added or withdrawn. Same shape as
// ClassClosedNotificationAdapter: a fresh child scope per call (ADR-0014), an email addressed to the PERSON's own
// account (actor:<id>), best-effort, because the correction is already durable.
//
// Correlation is occurrence + kind, so the same correction repeated collides with the row the first one wrote rather than
// sending twice; a person added, removed and added again is told once of each, which is what happened.
internal sealed class RosterCorrectionNotificationAdapter : IRosterCorrectionNotificationPort
{
    private const string AddedTemplate = "attendance.participant_added_after_close";
    private const string RemovedTemplate = "attendance.participant_removed_after_close";

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<RosterCorrectionNotificationAdapter> _logger;

    public RosterCorrectionNotificationAdapter(IServiceScopeFactory scopeFactory, ILogger<RosterCorrectionNotificationAdapter> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task NotifyAsync(TenantId? tenantId, Guid occurrenceId, Guid actorId, RosterCorrectionKind kind, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var request = scope.ServiceProvider.GetRequiredService<RequestNotificationHandler>();
        var template = kind == RosterCorrectionKind.Added ? AddedTemplate : RemovedTemplate;
        var parameters = new Dictionary<string, string> { [NotificationParameterKeys.TargetRoute] = $"/me/close/{occurrenceId}" };

        try
        {
            await request.HandleAsync(
                new RequestNotificationCommand(
                    tenantId, NotificationChannel.Email, template, $"actor:{actorId}", $"{occurrenceId}:{kind}", parameters),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
        {
            // Already told of this very correction — the correct outcome of a repeat, not an error.
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            _logger.LogWarning(ex, "Roster-correction notification refused for actor {ActorId} on occurrence {OccurrenceId}.", actorId, occurrenceId);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Roster-correction notification failed for actor {ActorId} on occurrence {OccurrenceId}.", actorId, occurrenceId);
        }

        // D52-X25 — the affected participant is pushed too when they have a device. Best-effort like the e-mail: the correction is already durable.
        try
        {
            await scope.ServiceProvider.GetRequiredService<HostPushRequester>().RequestAsync(
                tenantId, template, EventRelation.Attends, new PlatformActorId(actorId), $"{occurrenceId}:{kind}", parameters, isRequeue: false, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Roster-correction push failed for actor {ActorId} on occurrence {OccurrenceId}.", actorId, occurrenceId);
        }
    }
}
