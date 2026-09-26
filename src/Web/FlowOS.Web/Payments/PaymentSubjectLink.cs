// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Payments;

// #6322 — what a payment paid for, as a place PaymentDetail's «За що» row can go. Kind picks the row's
// label; Href is that thing's own surface. Never built for a subject that cannot be resolved — the row is
// omitted instead (PaymentDetail spec: never a dead link).
public sealed record PaymentSubjectLink(PaymentSubjectKind Kind, string Href);

public enum PaymentSubjectKind
{
    Class,
    ShopOrder,
    Membership,
}
