// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Web.Privacy;

/// <summary>
/// #3915 — re-alerts the platform administrators about a privacy request that is still open and that
/// nobody has been told about recently enough.
/// </summary>
/// <remarks>
/// <para>The arrival alert (#3883) fires exactly once, from the outbox, and three states slip past it —
/// all ending with a legal deadline enforced by somebody remembering to open a page. A request that
/// arrived while no account held a platform admin role was announced into an empty room and the outbox
/// row was stamped handled. A request whose alert was seen and forgotten is never mentioned again. And
/// every request created before those consumers shipped was never alerted at all. This sweep covers all
/// three by asking a different question from the outbox's: not "did an event fire" but "is anyone still
/// owed something nobody has been told about".</para>
///
/// <para><b>Two guards keep it from paging anyone daily, and they answer different questions.</b> The
/// cadence guard is <see cref="PrivacyRequest.AdministratorsAlertedAtUtc"/>: a request alerted inside the
/// reminder interval is not selected at all, so the interval between two reminders is
/// <see cref="ReminderInterval"/> and not the tick. The idempotency guard is the correlation key, which
/// carries the reminder's window number — a redelivery or a second instance inside the same window
/// collides on the notification module's unique index, while the NEXT window gets a key of its own. A
/// single key reused across reminders would be refused as a duplicate forever on the in-app channel
/// (whose guard ignores status by design), and every reminder after the first would silently vanish.</para>
///
/// <para><b>#4621 — one of the passes is not a reminder.</b> Everything above repeats on a cadence and
/// says the same thing each time, which is what makes it easy to stop reading. The escalation pass says
/// something the reminder never says — that the promised month is nearly gone — and it says it exactly
/// once per request, guarded by <see cref="PrivacyRequest.EscalatedAtUtc"/> rather than by a correlation
/// key, because the email channel's duplicate index only counts a still-Requested row and would let a
/// repeat attempt through after the first was sent. It runs BEFORE the reminder pass so an escalated
/// request is not also reminded about the same hour, which would read as a duplicate rather than as an
/// escalation.</para>
///
/// <para>The sweep never stops nagging about a request that stays open, and that is deliberate: the thing
/// it is counting down to is a legal deadline, and a reminder that gives up before the obligation does
/// would be quiet at exactly the moment it matters most.</para>
/// </remarks>
internal sealed class UnansweredPrivacyRequestSweepWorker : PeriodicWorker
{
    // Slow on purpose. The unit of the deadline this serves is a month, so an hour of latency on a
    // reminder costs nothing, and a frequent tick over a table with a handful of open rows is pure noise
    // in the logs. The FIRST tick is what actually matters — it is when a fresh deploy picks up every
    // request that predates #3883's consumers.
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromHours(6);

    // Long enough not to be nagging, short enough to leave room inside GDPR Art. 12(3)'s one month: a
    // request that arrives into an empty room is heard about within a week of somebody holding the role,
    // with three more reminders before the deadline.
    internal static readonly TimeSpan ReminderInterval = TimeSpan.FromDays(7);

    // #4621 — the age at which a request stops being a reminder and becomes an escalation, and the promise
    // it protects. Both live in PrivacyResponseDeadlines with the operator queue's overdue mark, so the
    // signal cannot drift away from the deadline it exists to stay ahead of.
    internal static TimeSpan EscalationAge => PrivacyResponseDeadlines.Escalation;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<UnansweredPrivacyRequestSweepWorker> _logger;

    public UnansweredPrivacyRequestSweepWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        ILogger<UnansweredPrivacyRequestSweepWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override Task ExecuteTickAsync(CancellationToken cancellationToken) => RunCycleAsync(cancellationToken);

    // Internal so a test can drive one cycle. PeriodicWorker's loop is the only other caller, and there is
    // nothing in it worth testing that a PeriodicTimer does not already promise.
    internal async Task RunCycleAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var now = DateTimeOffset.UtcNow;

        // Escalations first, and the reminder pass is told which requests they touched. The stamp alone
        // is not enough: PlatformAdminAlerter only swallows a DOMAIN refusal, so a DbUpdateException on
        // the second administrator's row escapes after the first was already told, the stamp is skipped,
        // and the reminder pass would then send that same administrator a routine reminder about the
        // request minutes later — the duplicate this ordering exists to prevent, arrived at by a failure.
        var escalated = await EscalateAsync(sp, now, cancellationToken).ConfigureAwait(false);
        await RemindAsync(sp, now, escalated, cancellationToken).ConfigureAwait(false);
    }

    private async Task RemindAsync(
        IServiceProvider sp, DateTimeOffset now, IReadOnlySet<PrivacyRequestId> escalatedThisCycle, CancellationToken cancellationToken)
    {
        var query = sp.GetRequiredService<GetUnalertedPrivacyRequestsQueryHandler>();

        var stale = await query
            .HandleAsync(new GetUnalertedPrivacyRequestsQuery(now - ReminderInterval), cancellationToken)
            .ConfigureAwait(false);

        if (stale.Count == 0) return;

        var alerter = sp.GetRequiredService<PrivacyRequestAdminAlerter>();
        var alerted = 0;

        foreach (var request in stale)
        {
            if (escalatedThisCycle.Contains(request.Id)) continue;

            var templateKey = TemplateKeyFor(request.RequestType);
            if (templateKey is null)
            {
                // A request type added to the enum with no reminder written for it. Skipped and said out
                // loud, exactly as the subject-facing handler does: the alternative — falling back to
                // another obligation's template — tells an administrator IN WRITING that a data export is
                // waiting when it is not, and a reminder that misnames the obligation is worse than a
                // reminder that is missing, because it is acted on.
                _logger.LogWarning(
                    "Privacy request {RequestId} is {RequestType}, which the sweep has no reminder for — nobody was reminded.",
                    request.Id.Value, request.RequestType);
                continue;
            }

            try
            {
                if (await alerter.AlertAsync(
                        request.Id,
                        templateKey,
                        ReminderCorrelationKey(request, now),
                        parameters: null,
                        cancellationToken).ConfigureAwait(false))
                {
                    alerted++;
                }
            }
            catch (Exception ex)
            {
                // One request that cannot be alerted about must not park every other one behind it for
                // the rest of this cycle — the same lesson as the dispatch workers' per-item catch.
                _logger.LogError(ex, "Failed to re-alert privacy request {RequestId}; continuing the sweep.", request.Id.Value);
            }
        }

        _logger.LogInformation(
            "Privacy request sweep: {Stale} open request(s) nobody had been told about recently, {Alerted} alerted.",
            stale.Count, alerted);
    }

    /// <returns>The requests this pass acted on, whether or not the send succeeded.</returns>
    private async Task<IReadOnlySet<PrivacyRequestId>> EscalateAsync(
        IServiceProvider sp, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var touched = new HashSet<PrivacyRequestId>();

        IReadOnlyList<PrivacyRequestAwaitingEscalation> overdue;
        try
        {
            overdue = await sp.GetRequiredService<GetPrivacyRequestsAwaitingEscalationQueryHandler>()
                .HandleAsync(new GetPrivacyRequestsAwaitingEscalationQuery(now - EscalationAge), cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // The two passes are independent, and the escalation is the NEWER of them: a DB blip in its
            // selection must not take the reminder sweep down with it for the cycle. Caught here rather
            // than left to PeriodicWorker, which would abandon the whole tick.
            _logger.LogError(ex, "The privacy escalation pass could not select; the reminder pass still runs.");
            return touched;
        }

        if (overdue.Count == 0) return touched;

        var alerter = sp.GetRequiredService<PrivacyRequestAdminAlerter>();

        foreach (var request in overdue)
        {
            var templateKey = EscalationTemplateKeyFor(request.RequestType);
            if (templateKey is null)
            {
                _logger.LogWarning(
                    "Privacy request {RequestId} is {RequestType}, which the sweep has no escalation for — nobody was escalated to.",
                    request.Id.Value, request.RequestType);
                continue;
            }

            touched.Add(request.Id);

            try
            {
                var reached = await alerter.EscalateAsync(
                    request.Id,
                    templateKey,
                    EscalationCorrelationKey(request),
                    cancellationToken).ConfigureAwait(false);

                // Logged AFTER the send and branched on its outcome. A line written beforehand says
                // "is being escalated to the platform administrators" for a request that reached an empty
                // room — the silent-into-nobody state this whole feature exists to make visible, asserted
                // in the log as though it had not happened.
                //
                // The age is stated and the remainder is not: for a request already past the promise the
                // subtraction is negative, and "-10 day(s) remain" is a sentence about arithmetic rather
                // than about the obligation. DaysOpen against PromiseDays says the same thing and stays
                // true at every age.
                var daysOpen = (int)(now - request.RequestedAtUtc).TotalDays;
                var promiseDays = (int)PrivacyResponseDeadlines.FulfilmentPromise.TotalDays;

                if (reached)
                {
                    _logger.LogWarning(
                        "Privacy request {RequestId} has been open {DaysOpen} day(s) of the {PromiseDays}-day fulfilment "
                        + "promise and was escalated to the platform administrators.",
                        request.Id.Value, daysOpen, promiseDays);
                }
                else
                {
                    _logger.LogWarning(
                        "Privacy request {RequestId} has been open {DaysOpen} day(s) of the {PromiseDays}-day fulfilment "
                        + "promise and its escalation reached NOBODY — it stays owed and the next sweep tries again.",
                        request.Id.Value, daysOpen, promiseDays);
                }
            }
            catch (Exception ex)
            {
                // One request that cannot be escalated must not park the rest of the cycle behind it, and
                // it stays unstamped — so the next tick tries again rather than losing the escalation.
                _logger.LogError(ex, "Failed to escalate privacy request {RequestId}; continuing the sweep.", request.Id.Value);
            }
        }

        return touched;
    }

    // No window number: this alert is sent once in the life of a request, and the stamp — not the key — is
    // what enforces that. The suffix keeps it from ever colliding with the arrival alert (the bare id) or
    // with a reminder (id:reminder:N).
    private static string EscalationCorrelationKey(PrivacyRequestAwaitingEscalation request)
        => $"{request.Id.Value}:escalation";

    // The window number since the request was made, not since the last alert: derived from two values
    // that never change, so two instances sweeping the same request at the same moment compute the same
    // key and collide on the database's unique index instead of sending two reminders.
    private static string ReminderCorrelationKey(UnalertedPrivacyRequest request, DateTimeOffset now)
    {
        var window = (int)((now - request.RequestedAtUtc).Ticks / ReminderInterval.Ticks);
        return $"{request.Id.Value}:reminder:{window}";
    }

    /// <summary>The escalation for this obligation, or null for a request type with none written.</summary>
    private static string? EscalationTemplateKeyFor(PrivacyRequestType requestType) => requestType switch
    {
        PrivacyRequestType.DataExport => PrivacyNotificationTemplateKeys.ExportOverdueEscalation,
        PrivacyRequestType.AccountDeletion => PrivacyNotificationTemplateKeys.DeletionOverdueEscalation,
        PrivacyRequestType.DataCorrection => PrivacyNotificationTemplateKeys.CorrectionOverdueEscalation,
        _ => null,
    };

    /// <summary>The reminder for this obligation, or null for a request type with no reminder written.</summary>
    private static string? TemplateKeyFor(PrivacyRequestType requestType) => requestType switch
    {
        PrivacyRequestType.DataExport => PrivacyNotificationTemplateKeys.ExportPendingReminder,
        PrivacyRequestType.AccountDeletion => PrivacyNotificationTemplateKeys.DeletionPendingReminder,
        PrivacyRequestType.DataCorrection => PrivacyNotificationTemplateKeys.CorrectionPendingReminder,
        _ => null,
    };
}
