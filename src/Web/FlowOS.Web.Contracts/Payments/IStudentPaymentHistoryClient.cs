// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Payments;

public enum StudentPaymentRowKind
{
    // Money moved: a payment of the person's, with its status.
    Payment,

    // A class drawn from a membership: nothing was paid for it, so it has no payment row of its own (the membership's purchase is the payment); it stands in the history as «1 заняття · абонемент».
    MembershipUse,
}

// One line of «Мої оплати». PayeeName is whoever was paid: the space for a studio's payment, the teacher for a teacher's (a person with no space). TenantId is the space it happened in.
// ReceiptHref is the page with the provider's receipt; null for a payment that has none (#11064).
public sealed record StudentPaymentRowDto(
    StudentPaymentRowKind Kind,
    Guid Id,
    DateTimeOffset AtUtc,
    string What,
    Guid? TenantId,
    string PayeeName,
    bool PayeeIsTeacher,
    Guid? PayeeActorId,
    string? Provider,
    string? AcceptedMethod,
    long AmountKopecks,
    PersonPaymentStatus? Status,
    DateTimeOffset? RefundedAtUtc,
    string? RefundReason,
    Guid? OrderId,
    Guid? MembershipId,
    string? CardLastDigits = null,
    StudentPaymentGift? Gift = null,
    StudentPaymentPurchase? Purchase = null,
    string? ReceiptHref = null);

// #13380 (board MyPaymentDetail) — the payment bought a membership of the person's own: what it gave and until when.
public sealed record StudentPaymentPurchase(string PlanName, int VisitCount, bool IsUnlimited, DateOnly ValidUntil);

// D52-X39c (#11551, board MyPaymentsGift) — the payment bought a gift membership. OpenHref is «Подарунок готовий» with its link, only while the gift is paid and not activated;
// without it the row is an ordinary payment named as the gift.
public sealed record StudentPaymentGift(string RecipientName, string PlanName, int VisitCount, bool IsUnlimited, string? OpenHref);

public sealed record StudentPaymentMonth(DateOnly Month, IReadOnlyList<StudentPaymentRowDto> Rows);

// What the person still owes for a class they are booked on: the row opens that class, where the existing pay step is.
public sealed record StudentDebtRowDto(Guid SlotId, Guid BookingId, string Title, string SpaceName, long DueKopecks, DateTimeOffset StartUtc);

// EarlierBefore is the cursor of «Показати раніше»: pass it back as BeforeMonth to get the next months. Null when nothing older exists. Debts come with the first page only.
public sealed record StudentPaymentHistoryPage(IReadOnlyList<StudentPaymentMonth> Months, DateOnly? EarlierBefore, IReadOnlyList<StudentDebtRowDto> Debts);

public interface IStudentPaymentHistoryClient
{
    // #11061 — every payment of a person, newest first, a page of whole months at a time. Cross-tenant by design, as the student's bookings are: the person is a client of any number
    // of spaces and may have paid teachers who have none, so each space's payments are found through THEIR client record in it and no space sees another's.
    Task<StudentPaymentHistoryPage> GetAsync(PlatformActorId person, DateOnly? beforeMonth, CancellationToken cancellationToken);
}
