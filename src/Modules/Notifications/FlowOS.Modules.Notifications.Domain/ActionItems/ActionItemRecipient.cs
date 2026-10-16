// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Domain.ActionItems;

// Who an ActionItem is addressed to. Two of the three kinds are the delivery refs of a NotificationRequest
// (`actor:` — a person, `client:` — the identity a studio holds for them); the third is the space itself
// (D24-Q9a): a studio-level item belongs to the space, and WHO may see it is decided on read through the
// people-of-a-space contract (D24-Q14, Q21) — so an administrator added later sees the items already open,
// and one removed stops seeing them.
//
// `space:` is deliberately NOT a kind of RecipientRef. That type is parsed by the channel dispatch workers,
// which can only deliver to a person; a space is not deliverable, and teaching them the word would make
// «reachable» mean something wider than it does. The string form is the same `kind:guid` scheme.
public readonly record struct ActionItemRecipient
{
    public const string SpaceKind = "space";

    private ActionItemRecipient(string value, Guid id, bool isSpace)
    {
        Value = value;
        Id = id;
        IsSpace = isSpace;
    }

    public string Value { get; }
    public Guid Id { get; }
    public bool IsSpace { get; }

    public static ActionItemRecipient ForSpace(TenantId tenantId) =>
        new($"{SpaceKind}:{tenantId.Value}", tenantId.Value, isSpace: true);

    public static ActionItemRecipient From(RecipientRef recipient) =>
        new(recipient.ToString(), recipient.Id, isSpace: false);

    public static implicit operator ActionItemRecipient(RecipientRef recipient) => From(recipient);

    public override string ToString() => Value;
}
