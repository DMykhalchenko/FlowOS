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

    // The STUDENT PROFILE of the one-time contact offer (DEC-422 item 7): the row asks the person about their own profile's choice. Appended — the kind is persisted.
    StudentProfile,

    SessionInterestRequest,

    TeacherSeekRequest,

    // The HALL SEEK OFFER of «Шукаю» kind 3 (D52-X63b, #12320): the row asks the teacher to answer one host's offer. Appended — the kind is persisted.
    HallSeekOffer,

    // The HALL SEEK NOTICE of «Шукаю» kind 3 (D52-X63x (4), #12375): the row tells the teacher that a hall fits one request. Appended — the kind is persisted.
    HallSeekNotice,
}
