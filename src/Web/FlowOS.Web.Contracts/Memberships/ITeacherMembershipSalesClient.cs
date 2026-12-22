// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.Student;

namespace FlowOS.Web.Memberships;

/// <summary>#12666 (owner 11.12, «без ордера, варіант c») — the teacher's sales of their own abonements that wait for the money in their «Оплати» (boards TeacherPaymentsSale,
/// TeacherSaleDetail): read, accepted (the abonement is issued), withdrawn. Every call is keyed by the signed-in teacher, so another teacher's sale is not found.</summary>
public interface ITeacherMembershipSalesClient
{
    Task<IReadOnlyList<TeacherSaleRow>> GetAwaitingAsync(PlatformActorId teacherId, CancellationToken cancellationToken);

    Task AcceptAsync(PlatformActorId teacherId, Guid saleId, TeacherSalePaymentMethod method, CancellationToken cancellationToken);

    Task CancelAsync(PlatformActorId teacherId, Guid saleId, CancellationToken cancellationToken);
}

// The sale and the student's own name (PEOPLE-003: a student is named from their StudentProfile); empty when the profile has none.
public sealed record TeacherSaleRow(TeacherMembershipSaleDto Sale, string StudentName);
