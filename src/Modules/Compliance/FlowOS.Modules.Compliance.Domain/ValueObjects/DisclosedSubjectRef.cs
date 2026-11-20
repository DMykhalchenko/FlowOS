// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Compliance.Domain.ValueObjects;

// What the viewer was looking AT when a contact was disclosed — a class slot (the #3111 roster) or a
// payment (#6142's PaymentDetail). Never the client whose contact it was: the record survives the
// client's own erasure by construction (docs/architecture/privacy-and-compliance.md → Deferred
// Controls, rule #3), so nothing here may key on the client.
public readonly record struct DisclosedSubjectRef(DisclosedSubjectKind Kind, Guid Id)
{
    public static DisclosedSubjectRef ForScheduleSlot(Guid slotId) => new(DisclosedSubjectKind.ScheduleSlot, slotId);
    public static DisclosedSubjectRef ForPayment(Guid paymentId) => new(DisclosedSubjectKind.Payment, paymentId);
    public static DisclosedSubjectRef ForOrder(Guid orderId) => new(DisclosedSubjectKind.Order, orderId);
}
