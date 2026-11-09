// SPDX-License-Identifier: Apache-2.0
using System.Collections.Immutable;
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Releases;
using FlowOS.Web.Platform;
using FlowOS.Web.WhatsNew;

namespace FlowOS.Web.Notifications;

/// <summary>
/// #6976 slice 2 — the CONSUMER of <see cref="ReleaseNotePublished"/>: tells every real account whose
/// release audience the window addresses, in-app, that there is something new to read. The publication half
/// (slice 1, <c>ReleasePublicationWorker</c>) raised the event unconditionally; this handler is what turns it
/// into notifications, and it is gated behind <see cref="ReleaseFlags.ReleaseNotifications"/> so the whole
/// fan-out stays dark until the end-to-end weekly window is verified and the owner flips the flag on.
/// </summary>
/// <remarks>
/// <para><b>An <see cref="IOutboxEventHandler"/>, never a post-commit dispatch</b> — the notifications exist
/// iff the publication's own commit did (ADR-0015). In-app only, like the other role-note handlers.</para>
///
/// <para><b>Dedupe on the window.</b> The correlation key is the window id, so the in-app uniqueness guard
/// collapses an at-least-once replay into one notification per person per window — a person is told once about
/// a given release however many times the event drains or the app restarts.</para>
///
/// <para><b>Deep link.</b> A person matching exactly one audience is sent to that audience's slice of the
/// What's New page (<c>?for=</c>); a person matching several (a teacher who also hosts) is sent to the
/// unfiltered page, where every entry addressed to them is visible. <see cref="NotificationParameterKeys.TargetRoute"/>
/// carries it, decided here because only here is the matched-audience set known.</para>
/// </remarks>
// internal, not public: its recipient resolver is an internal Web type, and the handler is only ever
// resolved through IOutboxEventHandler and exercised by FlowOS.Tests.Component (InternalsVisibleTo).
internal sealed class ReleaseNotePublishedNotificationHandler : IOutboxEventHandler
{
    public const string TemplateKey = ReleaseNotificationTemplateKeys.ReleasePublished;

    private const string WhatsNewRoute = "/me/whats-new";

    // The two label-parameter keys of the row and its sheet (read by the personal «Події» page).
    public const string CountKey = "Count";
    public const string ChangesKey = "Changes";

    private readonly IReleaseFlagGate _flags;
    private readonly IReleaseAudienceRecipientResolver _recipients;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly IChangelogSource _changelog;
    private readonly ILogger<ReleaseNotePublishedNotificationHandler> _logger;

    public ReleaseNotePublishedNotificationHandler(
        IReleaseFlagGate flags,
        IReleaseAudienceRecipientResolver recipients,
        RequestNotificationHandler requestNotification,
        IChangelogSource changelog,
        ILogger<ReleaseNotePublishedNotificationHandler> logger)
    {
        _flags = flags;
        _recipients = recipients;
        _requestNotification = requestNotification;
        _changelog = changelog;
        _logger = logger;
    }

    public string EventType => typeof(ReleaseNotePublished).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        // Default-off release flag gates the HANDLER, not the publication: the window is still recorded and
        // visible on the What's New page while this is dark. The event is marked handled either way — a window
        // published while the flag is off is never retro-announced when it flips on, by design.
        if (!_flags.IsEnabled(ReleaseFlags.ReleaseNotifications))
            return;

        var payload = JsonSerializer.Deserialize<Payload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.release_note_published_unreadable");

        var windowAudiences = payload.Audiences ?? [];
        if (windowAudiences.Count == 0)
        {
            // An announced window whose changelog addresses no audience notifies nobody — accepted and logged
            // (Zenbook's #7002 note). It is not an error: the window is still readable on the What's New page.
            _logger.LogInformation(
                "Release window {WindowId} addresses no audience; no release notification sent.", payload.WindowId);
            return;
        }

        var recipients = await _recipients.ResolveAsync(windowAudiences, cancellationToken).ConfigureAwait(false);
        if (recipients.Count == 0)
        {
            _logger.LogInformation(
                "Release window {WindowId} matched no accounts; no release notification sent.", payload.WindowId);
            return;
        }

        foreach (var recipient in recipients)
        {
            var route = recipient.MatchedAudiences.Count == 1
                ? $"{WhatsNewRoute}?for={recipient.MatchedAudiences[0]}"
                : WhatsNewRoute;

            var parameters = ImmutableDictionary<string, string>.Empty
                .Add(NotificationParameterKeys.TargetRoute, route);

            // D52-N13: the row says how many changes the window holds FOR THIS PERSON and the sheet lists them, so both ride on the
            // notification — one «audience⇥text» line per change. A window the changelog does not carry adds nothing and the row keeps its plain label.
            var entries = ChangesFor(payload.WindowId, recipient.MatchedAudiences);
            if (entries.Count > 0)
            {
                parameters = parameters
                    .Add(CountKey, entries.Count.ToString(System.Globalization.CultureInfo.InvariantCulture))
                    .Add(ChangesKey, string.Join('\n', entries.Select(e => $"{AudienceKey(e.Audience)}\t{e.Text}")));
            }

            try
            {
                await _requestNotification.HandleAsync(
                    new RequestNotificationCommand(
                        TenantId.Platform,
                        NotificationChannel.InApp,
                        TemplateKey,
                        RecipientRef.ForActor(recipient.ActorId.Value).ToString(),
                        payload.WindowId,
                        parameters,
                        IsRequeue: message.WasRequeued),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
            {
                // At-least-once delivery replaying a window already told to this person. They have it; letting
                // this bubble would make the drain retry the whole fan-out forever.
            }
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                // A domain refusal is PERMANENT for this (window, person) — the channel is muted, a rule says
                // no — and will say no again. Swallowed and LOGGED (silence is what makes a dropped
                // notification invisible, #2648); one person's refusal does not deny the next their note.
                _logger.LogWarning(
                    "Domain refused the release notification for window {WindowId}, outbox message {OutboxId}: {Code}. "
                    + "Not retried — a rejection does not become acceptance.",
                    payload.WindowId, message.Id, ex.Message);
            }
        }
    }

    private List<ChangelogEntry> ChangesFor(string windowId, IReadOnlyList<string> matchedAudiences) =>
        [.. _changelog.Load().Releases
            .Where(r => r.WindowId == windowId)
            .SelectMany(r => r.Entries)
            .Where(e => matchedAudiences.Contains(AudienceKey(e.Audience), StringComparer.Ordinal))];

    private static string AudienceKey(ChangelogAudience audience) => audience switch
    {
        ChangelogAudience.Practitioner => ReleaseAudiences.Practitioner,
        ChangelogAudience.Studio => ReleaseAudiences.Studio,
        _ => ReleaseAudiences.Client,
    };

    // The slice of ReleaseNotePublished this handler reads. The event carries more (PublicationId,
    // IssueNumbers, PublishedAtUtc) that the #6977 "released" leg uses; System.Text.Json ignores the rest.
    private sealed record Payload(string WindowId, IReadOnlyList<string> Audiences);
}
