// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Notifications;

/// <summary>
/// TRC-COLLAB-RECOMMEND-001 (#6777) — tells the recipient of a collaboration recommendation about it.
/// <c>CollaborationRecommended</c> had <b>zero</b> consumers: the row was stored and the person it was addressed to
/// heard nothing, and there is deliberately no inbox to find it in (#6771 decision 5).
/// </summary>
/// <remarks>
/// <para><b>An <see cref="IOutboxEventHandler"/>, never a post-commit dispatch</b> — the notification exists iff the
/// recommendation's own commit did.</para>
///
/// <para><b>InApp only, here.</b> Same split as <see cref="SessionInterestRequestedNotificationHandler"/>: InApp is
/// written immediately, Email is the delayed fallback for a card nobody opened while the recommendation is still
/// Open, and that needs a clock this handler does not have — it is <see cref="CollaborationRecommendationEmailFallbackSweeper"/>'s.</para>
///
/// <para><b>Who and where</b> is <see cref="CollaborationRecommendationAddressingResolver"/>'s answer: the practitioner
/// under <see cref="TenantId.Platform"/>, or every host of the studio under the studio's tenant. The correlation key
/// is the recommendation id, so a redelivered outbox message collides with the row the first attempt wrote and is
/// refused by the database, per recipient.</para>
///
/// <para><b>What the message carries</b> (decision 2): the recommender's name — resolved NOW from their
/// <c>PlatformActorId</c>, never snapshotted on the event — the recommended party's name, and the note when given.
/// A missing name is absent rather than blank, so the whole body degrades to the static text and never prints a
/// sentence with a hole in it.</para>
/// </remarks>
public sealed class CollaborationRecommendedNotificationHandler : IOutboxEventHandler
{
    public const string TemplateKey = "collaboration.recommended";

    private readonly IStudentProfileRepository _students;
    private readonly IPractitionerProfileRepository _practitioners;
    private readonly ITenantRepository _tenants;
    private readonly CollaborationRecommendationAddressingResolver _addressing;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly ILogger<CollaborationRecommendedNotificationHandler> _logger;

    public CollaborationRecommendedNotificationHandler(
        IStudentProfileRepository students,
        IPractitionerProfileRepository practitioners,
        ITenantRepository tenants,
        CollaborationRecommendationAddressingResolver addressing,
        RequestNotificationHandler requestNotification,
        ILogger<CollaborationRecommendedNotificationHandler> logger)
    {
        _students = students;
        _practitioners = practitioners;
        _tenants = tenants;
        _addressing = addressing;
        _requestNotification = requestNotification;
        _logger = logger;
    }

    public string EventType => typeof(FlowOS.Modules.Relationships.Domain.Events.CollaborationRecommended).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<CollaborationRecommendedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.collaboration_recommended_unreadable");

        var practitionerId = new PlatformActorId(payload.PractitionerId.Value);
        var addressing = await _addressing
            .ResolveAsync(payload.Direction, payload.StudioId, practitionerId, cancellationToken).ConfigureAwait(false);

        if (addressing.RecipientRefs.Count == 0)
        {
            _logger.LogWarning(
                "Nobody to tell about collaboration recommendation {RecommendationId}: studio {StudioId} has no Host account.",
                payload.RecommendationId.Value, payload.StudioId);
            return;
        }

        var parameters = await BuildParametersAsync(payload, practitionerId, cancellationToken).ConfigureAwait(false);

        foreach (var recipientRef in addressing.RecipientRefs)
        {
            try
            {
                await _requestNotification.HandleAsync(
                    new RequestNotificationCommand(
                        addressing.Tenant,
                        NotificationChannel.InApp,
                        TemplateKey,
                        recipientRef,
                        payload.RecommendationId.Value.ToString(),
                        parameters,
                        IsRequeue: message.WasRequeued),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
            {
                // At-least-once delivery replaying an event already handled for this recipient. They have the
                // message; letting this bubble would make the drain retry forever.
            }
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                // A domain refusal is PERMANENT for this event (the channel is muted, a rule says no) and will say
                // no again. Swallowed and LOGGED — silence is what made this class of gap invisible (#2648). A
                // non-domain fault still bubbles: that one is a bug a retry can genuinely fix. One recipient's
                // refusal does not stop the next host from being told.
                _logger.LogWarning(
                    "Domain refused the {TemplateKey} notification for outbox message {OutboxId}: {Code}. "
                    + "Not retried — a rejection does not become acceptance.",
                    TemplateKey, message.Id, ex.Message);
            }
        }
    }

    private async Task<IReadOnlyDictionary<string, string>> BuildParametersAsync(
        CollaborationRecommendedPayload payload, PlatformActorId practitionerId, CancellationToken cancellationToken)
    {
        var recommender = await _students
            .FindByActorAsync(new PlatformActorId(payload.RecommenderId.Value), cancellationToken).ConfigureAwait(false);

        string? subject;
        string targetRoute;
        if (payload.Direction == RecommendationDirection.StudioToPractitioner)
        {
            // The practitioner is the recipient; the recommended party is the studio.
            subject = (await _tenants.FindAsync(new TenantId(payload.StudioId), cancellationToken).ConfigureAwait(false))?.Name;
            targetRoute = CollaborationRecommendationRoutes.ForPractitionerRecipient(payload.RecommendationId.Value);
        }
        else
        {
            // The studio's hosts are the recipients; the recommended party is the practitioner.
            var practitioner = await _practitioners.FindByActorAsync(practitionerId, cancellationToken).ConfigureAwait(false);
            subject = practitioner?.DisplayName;
            targetRoute = CollaborationRecommendationRoutes.ForStudioRecipient(payload.PractitionerId.Value, payload.RecommendationId.Value);
        }

        var parameters = new Dictionary<string, string>
        {
            [NotificationParameterKeys.TargetRoute] = targetRoute,
        };

        if (!string.IsNullOrWhiteSpace(recommender?.DisplayName))
            parameters["Name"] = recommender.DisplayName;

        if (!string.IsNullOrWhiteSpace(subject))
            parameters["Subject"] = subject;

        if (!string.IsNullOrWhiteSpace(payload.Note))
            parameters["Note"] = payload.Note;

        return parameters;
    }

    // The event's own shape, as JSON. Value objects serialise as { "Value": "<guid>" }; the enum as its ordinal.
    private sealed record CollaborationRecommendedPayload(
        GuidValue RecommendationId,
        GuidValue RecommenderId,
        RecommendationDirection Direction,
        GuidValue PractitionerId,
        Guid StudioId,
        string? Note,
        DateTimeOffset OccurredAtUtc);

    private sealed record GuidValue(Guid Value);
}
