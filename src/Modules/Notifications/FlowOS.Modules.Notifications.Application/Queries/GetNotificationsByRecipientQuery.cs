// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Application.Queries;

// #1964 — the personal "my notifications" surface. RecipientRefs carries every ref scheme that
// identifies the current actor (e.g. "actor:<guid>" and a linked "client:<guid>").
//
// #2673 — AND NO TenantId, which it used to carry as well. The comment that stood here already said the
// refs were what scoped the read — "not TenantId alone, so a student/teacher without tenant-admin context
// sees only their own notifications" — and then took a TenantId anyway. Callers had exactly one place to
// find one: the reader's `tenant_id` claim. A student has none (they are a studio's CLIENT, not its
// member), so the page never reached this handler and rendered its ERROR state instead — permanently, for
// the only role that receives notifications at all.
//
// The reader's tenant was never the notification's tenant for anyone: a teacher's `collaboration.invited`
// is written under the tenant of the studio INVITING them, which they are by definition not yet in.
public sealed record GetNotificationsByRecipientQuery(IReadOnlyCollection<string> RecipientRefs);

public sealed class GetNotificationsByRecipientQueryHandler
{
    private readonly INotificationRepository _repository;

    public GetNotificationsByRecipientQueryHandler(INotificationRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<NotificationDto>> HandleAsync(
        GetNotificationsByRecipientQuery query, CancellationToken cancellationToken)
    {
        var notifications = await _repository
            .GetByRecipientRefsAsync(query.RecipientRefs, cancellationToken)
            .ConfigureAwait(false);
        return notifications.Select(NotificationDto.From).ToList();
    }
}
