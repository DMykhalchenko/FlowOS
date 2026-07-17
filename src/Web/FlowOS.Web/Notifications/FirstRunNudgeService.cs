using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Notifications;

// #2876 — on first login per facet, seed that facet's first-run "next step" nudges into the person's
// notification centre, exactly once. Called from MainLayout after the active facet resolves, so it must
// NOT hold the circuit's DbContext: it opens its own scope per invocation (ADR-0014 / #2453), the same
// pattern as PersonalNotificationsClient.
//
// "Exactly once, ever" needs no first-run marker table: a nudge is requested on the Messenger channel,
// which has no external dispatcher, so its NotificationRequest never leaves status Requested — and the
// pending-correlation unique index (tenant, recipient, correlation, channel, template, filtered WHERE
// status = Requested) therefore dedups it PERMANENTLY, not just while a delivery is pending. Every login
// re-attempts the set; the database refuses the ones that already exist (DuplicateRequest, swallowed), and
// the handler's fast-path existence check keeps the repeat cheap. A nudge belongs to the platform, not a
// studio (a student has no home tenant), so it is filed under TenantId.Platform and addressed to the actor.
public sealed class FirstRunNudgeService
{
    // The nudge is in-app only. Messenger is the one channel with no dispatch worker, so a request on it
    // is recorded in the centre and never attempts external delivery — and never leaves status Requested,
    // which is what makes the pending-correlation index a permanent dedup (see class remark).
    private const NotificationChannel InAppChannel = NotificationChannel.Messenger;

    // Stable, non-blank correlation for every nudge. The unique index already includes the template key
    // (distinct per nudge), so one constant here dedups per (actor, nudge) without ever colliding across
    // different nudges. There is no source aggregate to borrow an id from, unlike a booking notification.
    private const string Correlation = "first-run";

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<FirstRunNudgeService> _logger;

    public FirstRunNudgeService(IServiceScopeFactory scopeFactory, ILogger<FirstRunNudgeService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task EnsureAsync(Guid actorId, AppFacet facet, CancellationToken ct = default)
    {
        var keys = FirstRunNudges.ForFacet(facet);
        if (keys.Count == 0 || actorId == Guid.Empty)
            return;

        var recipient = RecipientRef.ForActor(actorId).ToString();

        // Best-effort and fire-and-forget from the hot MainLayout: seeding a nudge must NEVER break a
        // person's first screen, so nothing here is allowed to escape. Domain rejections are handled
        // per-nudge below; any other fault (e.g. a misconfigured dependency) is logged, not thrown.
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var requestNotification = scope.ServiceProvider.GetRequiredService<RequestNotificationHandler>();

            foreach (var key in keys)
            {
                try
                {
                    await requestNotification.HandleAsync(
                        new RequestNotificationCommand(TenantId.Platform, InAppChannel, key, recipient, Correlation),
                        ct);
                }
                // The nudge already exists (a later login, or a concurrent tab) — the exactly-once outcome,
                // so saying nothing is correct.
                catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
                {
                }
                // Any other DOMAIN rejection is permanent for this nudge — log and carry on to the next.
                catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
                {
                    _logger.LogWarning(
                        "Domain refused first-run nudge {Key} for actor {ActorId} (facet {Facet}): {Code}. Skipped.",
                        key, actorId, facet, ex.Message);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "First-run nudges failed for actor {ActorId} (facet {Facet}).", actorId, facet);
        }
    }
}
