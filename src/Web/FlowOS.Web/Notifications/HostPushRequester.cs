// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Notifications;

// D52-X25/X26 (#11364) — the push half of a matter that already goes by Email / Telegram / Messenger: asks PushEventCatalog whether this key pushes to this
// relation to the event, and requests the WebPush channel for a person who has a device. Additive on purpose: the request rows the handlers already write are
// what the in-app inbox and the fallback channels read, so this adds one row and replaces none. The repeat of an at-least-once delivery collides with the
// row the first attempt wrote (the same correlation key), which is the right outcome and not an error. The push carries no other person's name (D22-P4):
// the payload is the template's own title and line.
public sealed class HostPushRequester
{
    private readonly RequestNotificationHandler _request;
    private readonly IPushSubscriptionRepository _subscriptions;
    private readonly TimeProvider _clock;
    private readonly ILogger<HostPushRequester> _logger;

    public HostPushRequester(
        RequestNotificationHandler request,
        IPushSubscriptionRepository subscriptions,
        TimeProvider clock,
        ILogger<HostPushRequester> logger)
    {
        _request = request;
        _subscriptions = subscriptions;
        _clock = clock;
        _logger = logger;
    }

    // D22-P4: a push carries no other person's name, so the parameters a letter uses to name the payer or the client are dropped and the template reads its static text.
    public static IReadOnlyDictionary<string, string> WithoutPersonNames(IReadOnlyDictionary<string, string> parameters) =>
        parameters.Where(p => p.Key is not ("Name" or "Leader" or "PreviousLeader" or NotificationParameterKeys.SubjectClientId)).ToDictionary(p => p.Key, p => p.Value);

    public Task<bool> RequestAsync(
        TenantId? tenantId,
        string templateKey,
        EventRelation relation,
        PlatformActorId actorId,
        string correlationKey,
        IReadOnlyDictionary<string, string> parameters,
        bool isRequeue,
        CancellationToken cancellationToken) =>
        RequestAsync(tenantId, templateKey, relation, actorId, correlationKey, parameters, isRequeue, classStartsAt: null, cancellationToken);

    // classStartsAt — the class the matter is about: a change or a cancellation is «Термін» within 24 h of it and «Інфо» (no push) later (D52-X25).
    public async Task<bool> RequestAsync(
        TenantId? tenantId,
        string templateKey,
        EventRelation relation,
        PlatformActorId actorId,
        string correlationKey,
        IReadOnlyDictionary<string, string> parameters,
        bool isRequeue,
        DateTimeOffset? classStartsAt,
        CancellationToken cancellationToken)
    {
        if (PushEventCatalog.Urgency(templateKey, relation, _clock.GetUtcNow(), classStartsAt) is UrgencyClass.Info)
            return false;

        if ((await _subscriptions.GetByActorAsync(actorId, cancellationToken).ConfigureAwait(false)).Count == 0)
            return false;

        try
        {
            await _request.HandleAsync(
                new RequestNotificationCommand(
                    tenantId, NotificationChannel.WebPush, templateKey, RecipientRef.ForActor(actorId.Value).ToString(), correlationKey, parameters, IsRequeue: isRequeue),
                cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (InvalidOperationException ex) when (ex.Message is DomainErrorCodes.Notification.DuplicateRequest or DomainErrorCodes.Notification.ChannelNotConfigured)
        {
            return false;
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            _logger.LogWarning("Domain refused the {TemplateKey} push: {Code}. Not retried — a rejection does not become acceptance.", templateKey, ex.Message);
            return false;
        }
    }
}
