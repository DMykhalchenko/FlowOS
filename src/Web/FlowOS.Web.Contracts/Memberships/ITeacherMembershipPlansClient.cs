// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Web.Memberships;

/// <summary>#12666 — the teacher's own abonement plans («Мої абонементи», board TeacherPackages, DEC-417). Every call is keyed by the signed-in teacher's actor id,
/// so a plan of another teacher, or of a studio, is never read or changed here.</summary>
public interface ITeacherMembershipPlansClient
{
    Task<IReadOnlyList<TeacherMembershipPlanDto>> GetPlansAsync(PlatformActorId teacherId, CancellationToken cancellationToken);

    Task<TeacherMembershipPlanDto> CreateAsync(PlatformActorId teacherId, TeacherPlanInput input, CancellationToken cancellationToken);

    Task<TeacherMembershipPlanDto> UpdateAsync(PlatformActorId teacherId, Guid planId, TeacherPlanInput input, bool isActive, CancellationToken cancellationToken);

    // «Продати абонемент» from the student card (board TeacherSellNoPay): the sale waits for the money in the teacher's «Оплати»; nothing is issued yet.
    Task<TeacherMembershipSaleDto> SellAsync(PlatformActorId teacherId, Guid planId, PlatformActorId studentId, DateOnly firstDay, CancellationToken cancellationToken);

    // The card's «Абонемент» row: the abonements this teacher sold to this student, never a studio's or another teacher's.
    Task<IReadOnlyList<TeacherMembershipDto>> GetSoldToAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken);

    // The sheet behind that row (board MyStudentAbonement, #13873): the visits it was sold with, the classes it was spent on and the sale. Null when this teacher sold no such abonement to this student.
    Task<SoldAbonementDetail?> GetSoldDetailAsync(PlatformActorId teacherId, PlatformActorId studentId, Guid membershipId, CancellationToken cancellationToken);
}

/// <summary>One abonement a teacher sold: the visits it was sold with (zero for an unlimited one), the classes it was spent on (newest first) and the sale, when one is recorded (a gift has none).</summary>
public sealed record SoldAbonementDetail(int TotalVisits, IReadOnlyList<MembershipVisitView> Visits, MembershipPurchaseView? Sale);

public sealed record TeacherPlanInput(string Name, int VisitCount, bool IsUnlimited, int ValidityDays, long PriceKopecks, PlanScope Scope, PlanGiftOfferEdit? GiftOffer = null);
