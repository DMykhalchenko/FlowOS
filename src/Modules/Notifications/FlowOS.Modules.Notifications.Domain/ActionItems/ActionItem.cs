// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Events;

namespace FlowOS.Modules.Notifications.Domain.ActionItems;

// D24-Q15 (2), DEC-361 — «Потребує дії»: a thing a person has to do. It is INullableTenantOwned, not
// ITenantOwned, because a solo teacher's «mark attendance» (chain C, #7393) has no studio to belong to.
//
// Unique per (tenant, recipient, type, subject), where the tenant may be NULL — so the index is
// NULLS NOT DISTINCT, or an at-least-once redelivery of a studio-less event would insert a second item.
//
// A closed item never reopens: Done and Expired are terminal, and closing one that is already closed is a
// no-op (a resolution event is redelivered like any other).
public sealed class ActionItem : INullableTenantOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public ActionItemId Id { get; private set; }
    public TenantId? TenantId { get; private set; }
    public string RecipientRef { get; private set; } = string.Empty;
    public ActionItemType Type { get; private set; }
    public ActionItemSubjectKind SubjectKind { get; private set; }
    public Guid SubjectId { get; private set; }
    public DateTimeOffset? DeadlineUtc { get; private set; }

    // When the item first shows. A mark made before the class ends closes it before it ever appears (D14-H11).
    public DateTimeOffset VisibleFromUtc { get; private set; }

    // The start of the class the item is about, when there is one; the second key of the order.
    public DateTimeOffset? ClassStartsAtUtc { get; private set; }

    public ActionItemStatus Status { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset? ClosedAtUtc { get; private set; }

    // Who closed it, once it is closed (D52-T1); Event for an open item and for everything closed before the field existed.
    public ActionItemClosedBy ClosedBy { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core.
    private ActionItem() { }

    private ActionItem(
        TenantId? tenantId, string recipientRef, ActionItemType type, ActionItemSubjectKind subjectKind,
        Guid subjectId, DateTimeOffset? deadlineUtc, DateTimeOffset visibleFromUtc, DateTimeOffset? classStartsAtUtc,
        DateTimeOffset now)
    {
        Id = ActionItemId.New();
        TenantId = tenantId;
        RecipientRef = recipientRef;
        Type = type;
        SubjectKind = subjectKind;
        SubjectId = subjectId;
        DeadlineUtc = deadlineUtc;
        VisibleFromUtc = visibleFromUtc;
        ClassStartsAtUtc = classStartsAtUtc;
        Status = ActionItemStatus.Open;
        CreatedAtUtc = now;
    }

    public static ActionItem Create(
        TenantId? tenantId, ActionItemRecipient recipient, ActionItemType type, ActionItemSubjectKind subjectKind,
        Guid subjectId, DateTimeOffset visibleFromUtc, DateTimeOffset now,
        DateTimeOffset? deadlineUtc = null, DateTimeOffset? classStartsAtUtc = null)
    {
        if (recipient.Value is null || recipient.Id == Guid.Empty)
            throw new InvalidOperationException("action_item.recipient_required");

        if (recipient.IsSpace && tenantId?.Value != recipient.Id)
            throw new InvalidOperationException("action_item.space_recipient_tenant_mismatch");

        // #8690, as DEC-366 for a request: no studio means no CRM, so a `client:` ref cannot be addressed without one.
        if (tenantId is null && !(FlowOS.Modules.Notifications.Domain.ValueObjects.RecipientRef.TryParse(recipient.Value, out var parsed) && parsed.IsActor))
            throw new InvalidOperationException("action_item.studio_less_requires_actor_recipient");

        if (subjectId == Guid.Empty)
            throw new InvalidOperationException("action_item.subject_required");

        if (deadlineUtc < visibleFromUtc)
            throw new InvalidOperationException("action_item.deadline_before_visible");

        var item = new ActionItem(
            tenantId, recipient.Value, type, subjectKind, subjectId, deadlineUtc, visibleFromUtc, classStartsAtUtc, now);
        item.Raise(ActionItemChange.Opened, now);
        return item;
    }

    public bool IsOpen => Status == ActionItemStatus.Open;

    public bool IsVisibleAt(DateTimeOffset now) => IsOpen && VisibleFromUtc <= now;

    // The resolution event arrived. False when the item was already closed, so a redelivery changes nothing.
    public bool Resolve(DateTimeOffset now, ActionItemClosedBy closedBy = ActionItemClosedBy.Event)
    {
        if (!IsOpen)
            return false;

        Status = ActionItemStatus.Done;
        ClosedAtUtc = now;
        ClosedBy = closedBy;
        Raise(ActionItemChange.Resolved, now);
        return true;
    }

    // The event that says the time ran out arrived (a freed seat nobody took). Same terminal state as Expire, without
    // waiting for the sweep to notice the deadline; a closed item is untouched.
    public bool Decline(DateTimeOffset now, ActionItemClosedBy closedBy = ActionItemClosedBy.Event)
    {
        if (!IsOpen)
            return false;

        Status = ActionItemStatus.Declined;
        ClosedAtUtc = now;
        ClosedBy = closedBy;
        Raise(ActionItemChange.Resolved, now);
        return true;
    }

    public bool CloseAsExpired(DateTimeOffset now, ActionItemClosedBy closedBy = ActionItemClosedBy.Event)
    {
        if (!IsOpen)
            return false;

        Status = ActionItemStatus.Expired;
        ClosedAtUtc = now;
        ClosedBy = closedBy;
        Raise(ActionItemChange.Expired, now);
        return true;
    }

    // The deadline passed. Does nothing for an item with no deadline or one that is not yet due, and does not
    // touch a closed item: «done» must not turn into «expired» because the sweep ran late.
    public bool Expire(DateTimeOffset now)
    {
        if (!IsOpen || DeadlineUtc is not { } deadline || deadline > now)
            return false;

        Status = ActionItemStatus.Expired;
        ClosedAtUtc = now;
        Raise(ActionItemChange.Expired, now);
        return true;
    }

    // The account merge (DEC-137 §4) moves the retired account's item to the survivor. The item is the same fact about the same
    // subject; only the person it is addressed to changes, so no event is raised — nothing about the item happened.
    public void ReassignRecipient(string recipientRef)
    {
        if (string.IsNullOrWhiteSpace(recipientRef))
            throw new InvalidOperationException("action_item.recipient_required");

        RecipientRef = recipientRef;
    }

    private void Raise(ActionItemChange change, DateTimeOffset now) =>
        _domainEvents.Add(new ActionItemChanged(TenantId, Id, RecipientRef, change, now));
}
