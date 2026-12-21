// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Compliance.Application.Commands;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.People;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Memberships;

/// <summary>#12603 (D52-X88; boards TeacherPaymentsGift, TeacherGiftSaleDetail) — the teacher's side of a gift order waiting for the money: read, accepted (the code is made),
/// withdrawn. Every call is keyed by the signed-in teacher, so another teacher's order is not found.</summary>
public interface ITeacherGiftSalesClient
{
    Task<IReadOnlyList<TeacherGiftSaleRow>> GetAwaitingAsync(PlatformActorId teacherId, CancellationToken cancellationToken);

    // «Зв’язатися» of the sheet: only the channels the buyer shares with this teacher (DEC-391), and the card only when the buyer is listed among their students.
    Task<TeacherGiftBuyerReach> GetBuyerReachAsync(PlatformActorId teacherId, Guid buyerId, CancellationToken cancellationToken);

    Task AcceptAsync(PlatformActorId teacherId, Guid orderId, TeacherSalePaymentMethod method, CancellationToken cancellationToken);

    // Board TeacherPackagesGifts: the gifts not activated yet and those whose money is to go back.
    Task<IReadOnlyList<TeacherOpenGiftRow>> GetOpenGiftsAsync(PlatformActorId teacherId, CancellationToken cancellationToken);

    Task RefundGiftAsync(PlatformActorId teacherId, Guid giftId, TeacherSalePaymentMethod method, CancellationToken cancellationToken);

    Task CancelAsync(PlatformActorId teacherId, Guid orderId, CancellationToken cancellationToken);
}

// The order and the buyer's own name (PEOPLE-003); empty when the profile has none.
public sealed record TeacherGiftSaleRow(TeacherGiftOrderDto Order, string BuyerName);

// The gift and the buyer's own name (PEOPLE-003); empty when the profile has none.
public sealed record TeacherOpenGiftRow(TeacherOpenGiftDto Gift, string BuyerName);

// A channel the buyer does not share is null and its key is not drawn.
public sealed record TeacherGiftBuyerReach(string? Phone, string? Email, bool HasCard)
{
    public static TeacherGiftBuyerReach None { get; } = new(null, null, false);

    public bool IsEmpty => Phone is null && Email is null && !HasCard;
}
