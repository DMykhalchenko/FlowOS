// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using FlowOS.Web.Relationships;
using FlowOS.Web.Feed;
using FlowOS.Web.Localization;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Notifications;

/// <summary>
/// TRC-INTEREST-001 (#6233) — tells a practitioner that a student has asked them for a session.
/// <c>SessionInterestRequested</c> had <b>zero</b> consumers: the request was stored and nothing told the
/// person it was addressed to, so it sat unseen until they happened to open an inbox that does not exist yet.
/// </summary>
/// <remarks>
/// <para><b>An <see cref="IOutboxEventHandler"/>, never a post-commit dispatch</b> — the notification exists
/// iff the request's own commit did.</para>
///
/// <para><b>InApp, and a push (D52-X63l) while <c>Release.Relationships.Seek</c> is on.</b> The push is muted by the «Записи»
/// switch of «Веду» (owner, 05.12) and names nobody (D22-P4). Owner ruling (2026-09-25): InApp is sent immediately; Email is only a
/// delayed fallback for a notification nobody read while the request is still open, and that decision needs
/// a clock this handler does not have — it is <see cref="SessionInterestEmailFallbackSweeper"/>'s. Telegram
/// is deliberately absent: it reaches only a bound account.</para>
///
/// <para><b>Filed under <see cref="TenantId.Platform"/>.</b> The request is platform-owned
/// (<c>IPlatformOwned</c>) and the practitioner may teach nowhere yet, so there is no studio to file it
/// under; the optional studio hint is a reference, not ownership, and is not promoted to a tenant here.
/// The reader is not tenant-scoped (<c>GetByRecipientRefsAsync</c>), so the row is found through the
/// <c>actor:</c> ref alone — the shape <c>FirstRunNudgeService</c> already uses.</para>
///
/// <para><b>Idempotent by the database.</b> The correlation key is the request's own id; a redelivered
/// outbox message collides with the row the first attempt wrote and is refused there.</para>
///
/// <para><b>What the message carries</b> (§11a): who is asking (the student's public display name), the
/// requested date or days and, when given, the note, plus a <c>TargetRoute</c> to the practitioner inbox — the
/// «Інтерес» sub-view of «Бронювання» (#6236), where the request is answered. It was absent until then because
/// the inbox did not exist. A missing parameter degrades the whole body to the static text, never a
/// half-filled string.</para>
/// </remarks>
public sealed class SessionInterestRequestedNotificationHandler : IOutboxEventHandler
{
    public const string TemplateKey = "interest.requested";

    private readonly IStudentProfileRepository _students;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly StudioTime _studioTime;
    private readonly HostPushRequester _push;
    private readonly ITenantHostLister _hosts;
    private readonly IReleaseFlagGate _releases;
    private readonly ILogger<SessionInterestRequestedNotificationHandler> _logger;

    public SessionInterestRequestedNotificationHandler(
        IStudentProfileRepository students,
        RequestNotificationHandler requestNotification,
        StudioTime studioTime,
        HostPushRequester push,
        ITenantHostLister hosts,
        IReleaseFlagGate releases,
        ILogger<SessionInterestRequestedNotificationHandler> logger)
    {
        _students = students;
        _requestNotification = requestNotification;
        _studioTime = studioTime;
        _push = push;
        _hosts = hosts;
        _releases = releases;
        _logger = logger;
    }

    public string EventType => typeof(FlowOS.Modules.Relationships.Domain.Events.SessionInterestRequested).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<SessionInterestRequestedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.session_interest_requested_unreadable");

        // An open request («Усім викладачам», #12147 layer 2b) has no addressee: nobody is told of it alone — it shows only as
        // a group of 3 on «Попит» (D52-X63e (1)). Handled, not refused, so the drain does not retry it. One that names a STUDIO as its hint
        // and no teacher is the request «до студії» (#12493, owner 09.12): the studio's hosts are told, as for a request to a teacher.
        if (payload is not { PractitionerId: { } practitioner })
        {
            if (payload.StudioHintId is { } studio)
                await TellHostsAsync(message, payload, new TenantId(studio), cancellationToken).ConfigureAwait(false);
            return;
        }

        var student = await _students
            .FindByActorAsync(new PlatformActorId(payload.StudentId.Value), cancellationToken).ConfigureAwait(false);

        var parameters = BuildParameters(student?.DisplayName, payload);

        try
        {
            await _requestNotification.HandleAsync(
                new RequestNotificationCommand(
                    TenantId.Platform,
                    NotificationChannel.InApp,
                    TemplateKey,
                    RecipientRef.ForActor(practitioner.Value).ToString(),
                    payload.RequestId.Value.ToString(),
                    parameters,
                    IsRequeue: message.WasRequeued),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
        {
            // At-least-once delivery replaying an event already handled. The practitioner has the message;
            // letting this bubble would make the drain retry forever.
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // A domain refusal is PERMANENT for this event (the channel is muted, a rule says no) and will
            // say no again. Swallowed and LOGGED — silence is what made this class of gap invisible (#2648).
            // A non-domain fault still bubbles: that one is a bug a retry can genuinely fix.
            _logger.LogWarning(
                "Domain refused the {TemplateKey} notification for outbox message {OutboxId}: {Code}. "
                + "Not retried — a rejection does not become acceptance.",
                TemplateKey, message.Id, ex.Message);
        }

        // Outside the try: a muted or refused InApp row does not decide the push, and a replay is stopped by the push's own row.
        if (!_releases.IsEnabled(ReleaseFlags.RelationshipsSeek))
            return;

        // The note is the student's own words and may name them; the letter keeps it, the lock screen does not.
        var pushed = HostPushRequester.WithoutPersonNames(parameters)
            .Where(p => p.Key != "Note")
            .ToDictionary(p => p.Key, p => p.Value);
        await _push.RequestAsync(
            TenantId.Platform, TemplateKey, EventRelation.Leads, new PlatformActorId(practitioner.Value),
            payload.RequestId.Value.ToString(), pushed, message.WasRequeued, cancellationToken).ConfigureAwait(false);
    }

    // EVERY host of the studio gets the row, filed under the studio's own tenant so the studio sees only what is addressed to it (the shape
    // CollaborationRecommendationAddressingResolver draws for a request to a studio). A studio with no Host account has nobody to tell: logged, not an error.
    private async Task TellHostsAsync(OutboxMessage message, SessionInterestRequestedPayload payload, TenantId studio, CancellationToken cancellationToken)
    {
        var hosts = await _hosts.ListHostActorsAsync(studio, cancellationToken).ConfigureAwait(false);
        if (hosts.Count == 0)
        {
            _logger.LogWarning("Nobody to tell about session request {RequestId}: studio {StudioId} has no Host account.", payload.RequestId.Value, studio.Value);
            return;
        }

        var student = await _students
            .FindByActorAsync(new PlatformActorId(payload.StudentId.Value), cancellationToken).ConfigureAwait(false);
        var parameters = BuildParameters(student?.DisplayName, payload);

        foreach (var host in hosts)
        {
            try
            {
                await _requestNotification.HandleAsync(
                    new RequestNotificationCommand(
                        studio, NotificationChannel.InApp, TemplateKey, RecipientRef.ForActor(host.Value).ToString(),
                        payload.RequestId.Value.ToString(), parameters, IsRequeue: message.WasRequeued),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
            {
                // A replay of an event already handled for this host.
            }
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                _logger.LogWarning(
                    "Domain refused the {TemplateKey} notification for outbox message {OutboxId}: {Code}. Not retried — a rejection does not become acceptance.",
                    TemplateKey, message.Id, ex.Message);
            }
        }
    }

    // Formatted at REQUEST time, in the product default culture and the STUDIO's clock — this runs in the
    // outbox drain worker, which has no request culture and whose "local" zone is UTC on every container
    // (#4681, #4646). Name and Note are absent rather than blank when unknown.
    private IReadOnlyDictionary<string, string> BuildParameters(string? studentName, SessionInterestRequestedPayload payload)
    {
        using var _ = NotificationCulture.Render();

        var parameters = new Dictionary<string, string>
        {

            // Where the answer is given — the cell, recorded on the notification where it is known (#4139's
            // mechanism, the same one lease.proposed uses) rather than hardcoded in NotificationTarget's switch.
            [NotificationParameterKeys.TargetRoute] =
                $"/me/feed?group={FeedGroupPolicy.BookingsId}&view={FeedGroupPolicy.ViewInterest}",
        };

        // The date of a dated request, else «days · part of day» (D52-X63l).
        if (payload.Window is { } window)
            parameters["Window"] = $"{_studioTime.ToDisplay(window.StartsAt):dd.MM.yyyy HH:mm}";
        else if (payload.When is { } when)
            parameters["Window"] = SessionInterestFormatter.When(when);

        if (!string.IsNullOrWhiteSpace(studentName))
            parameters["Name"] = studentName;

        if (!string.IsNullOrWhiteSpace(payload.Note))
            parameters["Note"] = payload.Note;

        return parameters;
    }

    // The event's own shape, as JSON. Value objects serialise as { "Value": "<guid>" }.
    private sealed record SessionInterestRequestedPayload(
        GuidValue RequestId,
        GuidValue StudentId,
        GuidValue? PractitionerId,
        WindowValue? Window,
        SeekWhen? When,
        string? Note,
        Guid? StudioHintId,
        DateTimeOffset OccurredAtUtc);

    private sealed record WindowValue(DateTimeOffset StartsAt);

    private sealed record GuidValue(Guid Value);
}
