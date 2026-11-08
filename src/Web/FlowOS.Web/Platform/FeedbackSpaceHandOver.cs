// SPDX-License-Identifier: Apache-2.0
using System.Collections.Immutable;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Feedback;
using FlowOS.Web.Attendance;

namespace FlowOS.Web.Platform;

// #7586 layer 4 (DEC-322, DEC-328 K-F2) — tells the hosts of a space about a message the sender allowed an operator to pass on.
//
// The notice carries the text, the number, the screen and the TraceId — and by construction nothing else: FeedbackHandOverNotice has no field
// for a name, an e-mail or an actor id, so there is no path from this class to the sender's contact. In-app and e-mail, like the admin alerts,
// because a host who is not looking at FlowOS is the one who would otherwise never hear. Counts the hosts actually reached; zero is returned to
// the handler, which refuses to call a message handed over that nobody received.
internal sealed class FeedbackSpaceHandOver(
    ITenantHostLister hosts,
    RequestNotificationHandler requestNotification,
    ILogger<FeedbackSpaceHandOver> logger) : IFeedbackSpaceHandOver
{
    private static readonly NotificationChannel[] Channels = [NotificationChannel.Email, NotificationChannel.InApp];

    public async Task<int> DeliverAsync(FeedbackHandOverNotice notice, CancellationToken cancellationToken)
    {
        var tenant = new TenantId(notice.SpaceId);
        var recipients = await hosts.ListHostActorsAsync(tenant, cancellationToken).ConfigureAwait(false);
        if (recipients.Count == 0)
        {
            logger.LogWarning("Feedback {Number} was to be handed over to space {SpaceId}, which has no host account — nobody was told.", notice.Number, notice.SpaceId);
            return 0;
        }

        var parameters = ImmutableDictionary<string, string>.Empty
            .Add("Number", notice.Number.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Add("Message", notice.Text)
            .Add("Screen", notice.Screen ?? "—")
            .Add("TraceId", notice.TraceId ?? "—");

        var reached = 0;
        foreach (var host in recipients)
        {
            var told = false;
            foreach (var channel in Channels)
            {
                try
                {
                    await requestNotification.HandleAsync(
                        new RequestNotificationCommand(
                            tenant, channel, FeedbackNotificationTemplateKeys.HandedOver,
                            RecipientRef.ForActor(host.Value).ToString(), notice.SubmissionId.ToString(), parameters),
                        cancellationToken).ConfigureAwait(false);
                    told = true;
                }
                catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
                {
                    // At-least-once: the host already has this one.
                    told = true;
                }
                catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
                {
                    logger.LogWarning("Hand-over of feedback {Number} on {Channel} to a host of {SpaceId} refused: {Code}.", notice.Number, channel, notice.SpaceId, ex.Message);
                }
            }

            if (told)
                reached++;
        }

        return reached;
    }
}
