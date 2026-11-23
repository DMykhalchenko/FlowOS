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

    // The ORDER of a payment (#10937 H6): an over-settled order is not backed by any one payment in RefundOwed, so its action names the order. Appended — the kind is persisted.
    Order,

    // The CONTACT REQUEST of «Попросити контакти» (DEC-422, #11042): the row asks the person to answer one request. Appended — the kind is persisted.
    ContactRequest,
}
