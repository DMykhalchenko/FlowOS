using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Adapters;

// #3145 — requests the class-closed notification for each participant. Lives in the Web host because it
// is the only layer that may see Attendance and Notifications at once (#1904), the same shape as
// SealedVisitConsumptionAdapter (#3120).
internal sealed class ClassClosedNotificationAdapter : IClassClosedNotificationPort
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ClassClosedNotificationAdapter> _logger;

    // A fresh child scope per call (ADR-0014): the host seal runs on a Blazor circuit and the timeout seal
    // on a background service, so resolving the notification handler from a fresh scope keeps this off any
    // shared DbContext either way.
    public ClassClosedNotificationAdapter(
        IServiceScopeFactory scopeFactory, ILogger<ClassClosedNotificationAdapter> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task NotifyClosedAsync(
        TenantId tenantId, Guid occurrenceId, IReadOnlyList<Guid> participantActorIds, CancellationToken cancellationToken)
    {
        if (participantActorIds.Count == 0)
            return;

        await using var scope = _scopeFactory.CreateAsyncScope();
        var request = scope.ServiceProvider.GetRequiredService<RequestNotificationHandler>();

        foreach (var actorId in participantActorIds)
        {
            try
            {
                // Email, addressed to the PERSON's own account (actor:<id>) — where /me/close lives; Telegram
                // refuses any recipient that is not a studio's client (#2671), and a participant here is a
                // human, not a client row. Correlation = the occurrence, so a re-seal or repeat timeout sweep
                // collides with the row the first attempt wrote (RequestNotification's unique index) rather
                // than re-notifying — the same idempotency BookingConfirmedNotificationHandler relies on.
                await request.HandleAsync(
                    new RequestNotificationCommand(
                        tenantId,
                        NotificationChannel.Email,
                        "attendance.class.closed",
                        $"actor:{actorId}",
                        occurrenceId.ToString()),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
            {
                // Already prompted for this occurrence — the correct outcome of a re-seal, not an error.
            }
            // #2708 — any OTHER domain rejection is permanent for this participant (the channel is not
            // configured, the recipient names nobody, a rule refuses): logged and skipped, never bubbled to
            // fail the already-durable seal. Same shape as BookingConfirmedNotificationHandler.
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                _logger.LogWarning(
                    ex, "Class-closed notification refused for actor {ActorId} on occurrence {OccurrenceId}.",
                    actorId, occurrenceId);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The seal is already durable; one participant's notification failing must not fail it, nor
                // stop the others. Logged, not swallowed silently — a class nobody was told closed about is a
                // real thing to see.
                _logger.LogWarning(
                    ex, "Class-closed notification failed for actor {ActorId} on occurrence {OccurrenceId}.",
                    actorId, occurrenceId);
            }
        }
    }
}
