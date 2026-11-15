// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.ActionItems;

// What the item is about. Persisted as a string. The kind is part of the uniqueness key, so two subjects of
// different kinds that happen to share a Guid cannot collide.
public enum ActionItemSubjectKind
{
    Occurrence,
    Slot,
    Booking,
    Payment,
    Message,
    HallRentalRequest,
    SlotHostingRequest,
    SubstitutionRequest,
    SpaceMember,
    Space,
}
