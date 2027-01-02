// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

// DEC-417 (#9266) — every read is keyed by the owner (the teacher's platform actor) or by the student's own id, never by a
// tenant: a teacher's package has none, and no method here can be asked for a studio's row.
public interface ITeacherMembershipRepository
{
    Task<TeacherMembershipPlan?> FindPlanAsync(MembershipPlanId id, PlatformActorId teacherId, CancellationToken cancellationToken);

    Task<IReadOnlyList<TeacherMembershipPlan>> GetPlansAsync(PlatformActorId teacherId, CancellationToken cancellationToken);

    Task<TeacherMembership?> FindAsync(MembershipId id, PlatformActorId teacherId, CancellationToken cancellationToken);

    // DEC-459 — the two reads keyed by an attendance instead of a person: it is unique, is the record of that one draw, and comes from a class
    // the caller has already been allowed to correct.
    Task<TeacherMembership?> FindByDrawnAttendanceAsync(Guid attendanceId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> GetDrawnAttendanceIdsAsync(IReadOnlyCollection<Guid> attendanceIds, CancellationToken cancellationToken);

    // The packages the teacher sold to the given students — one round trip for a whole page of «Мої учні» (D27-T6).
    Task<IReadOnlyList<TeacherMembership>> GetSoldToAsync(
        PlatformActorId teacherId, IReadOnlyCollection<PlatformActorId> studentIds, CancellationToken cancellationToken);

    // A student's own packages, from every teacher — self-service, the caller passes their own id.
    Task<IReadOnlyList<TeacherMembership>> GetHeldByAsync(PlatformActorId studentId, CancellationToken cancellationToken);

    // #11580 — every package the person is a party to, as the teacher who sold it or the student who holds it: the account merge's read (the retired actor's rows follow the survivor).
    Task<IReadOnlyList<TeacherMembershipPlan>> GetPlansToMoveAsync(PlatformActorId teacher, CancellationToken cancellationToken);

    Task<IReadOnlyList<TeacherMembership>> GetInvolvingAsync(PlatformActorId actor, CancellationToken cancellationToken);

    Task AddPlanAsync(TeacherMembershipPlan plan, CancellationToken cancellationToken);

    Task AddAsync(TeacherMembership membership, CancellationToken cancellationToken);

    // #12666 — a sale awaiting the teacher's acceptance of the money (owner 11.12, option c). Found by the teacher's id, so another teacher's sale is not found.
    Task<TeacherMembershipSale?> FindSaleAsync(TeacherMembershipSaleId id, PlatformActorId teacherId, CancellationToken cancellationToken);

    Task<IReadOnlyList<TeacherMembershipSale>> GetAwaitingSalesAsync(PlatformActorId teacherId, CancellationToken cancellationToken);

    Task<IReadOnlyList<TeacherMembershipSale>> GetSalesInvolvingAsync(PlatformActorId actor, CancellationToken cancellationToken);

    Task AddSaleAsync(TeacherMembershipSale sale, CancellationToken cancellationToken);

    // #12603 — gifts of a teacher's plan. The code is global and is the whole credential (D52-X39a), so this read takes no owner.
    /// <summary>Issued gifts past their date, oldest first — what the expiry sweep takes.</summary>
    Task<IReadOnlyList<TeacherMembershipGift>> GetIssuedGiftsPastDateAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken);

    /// <summary>The teacher's gifts that are not activated and not returned: Issued or Expired.</summary>
    Task<IReadOnlyList<TeacherMembershipGift>> GetOpenGiftsOfTeacherAsync(PlatformActorId teacherId, CancellationToken cancellationToken);

    Task<TeacherMembershipGift?> FindGiftOfTeacherAsync(TeacherMembershipGiftId id, PlatformActorId teacherId, CancellationToken cancellationToken);

    /// <summary>The orders that paid for gifts: a gift keeps no price or visit count, its order (<see cref="TeacherMembershipGift.PurchaseId"/>) does.</summary>
    Task<IReadOnlyList<TeacherGiftOrder>> GetGiftOrdersByIdsAsync(IReadOnlyList<TeacherGiftOrderId> ids, CancellationToken cancellationToken);

    Task AddGiftAsync(TeacherMembershipGift gift, CancellationToken cancellationToken);

    Task<TeacherMembershipGift?> FindGiftByCodeAsync(GiftCode code, CancellationToken cancellationToken);

    /// <summary>The gift issued for the buyer's own order, or null.</summary>
    Task<TeacherMembershipGift?> FindGiftByPurchaseAsync(Guid purchaseId, PlatformActorId buyer, CancellationToken cancellationToken);

    // Gifts the person sells, bought or activated: the account merge's read. Not for a screen.
    Task<IReadOnlyList<TeacherMembershipGift>> GetGiftsInvolvingAsync(PlatformActorId actor, CancellationToken cancellationToken);

    // #12603 (D52-X88) — a gift order waiting for the money. Found by its buyer, so another person's order is not found.
    Task AddGiftOrderAsync(TeacherGiftOrder order, CancellationToken cancellationToken);

    Task<TeacherGiftOrder?> FindGiftOrderAsync(TeacherGiftOrderId id, PlatformActorId buyer, CancellationToken cancellationToken);

    // The teacher's side of an order: found by the teacher's id, so another teacher's order is not found.
    Task<TeacherGiftOrder?> FindGiftOrderOfTeacherAsync(TeacherGiftOrderId id, PlatformActorId teacherId, CancellationToken cancellationToken);

    // The teacher's «Потребує дії»: their orders still waiting for the money, oldest first.
    Task<IReadOnlyList<TeacherGiftOrder>> GetAwaitingGiftOrdersAsync(PlatformActorId teacherId, CancellationToken cancellationToken);

    // Orders whose seven days have passed, oldest first: the sweep's read, so it takes no owner.
    Task<IReadOnlyList<TeacherGiftOrder>> GetDueGiftOrdersAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken);

    // Saves one order; false when somebody else changed it first, and then nothing of it is stored and it is no longer tracked.
    Task<bool> TrySaveConcurrentlyAsync(TeacherGiftOrder order, CancellationToken cancellationToken);

    // False when somebody else changed the gift since it was read: nothing of this save is stored.
    Task<bool> TrySaveConcurrentlyAsync(TeacherMembershipGift gift, CancellationToken cancellationToken);

    // Orders the person received as a teacher or placed as a buyer: the account merge's read.
    Task<IReadOnlyList<TeacherGiftOrder>> GetGiftOrdersInvolvingAsync(PlatformActorId actor, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
