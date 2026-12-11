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

// Resolved per operation from a fresh DI child scope (ADR-0014): «Оплати» shares the circuit with other components.
public sealed class TeacherMembershipSalesClient : ITeacherMembershipSalesClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public TeacherMembershipSalesClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyList<TeacherSaleRow>> GetAwaitingAsync(PlatformActorId teacherId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sales = await scope.ServiceProvider.GetRequiredService<GetAwaitingTeacherSalesHandler>()
            .HandleAsync(new GetAwaitingTeacherSalesQuery(teacherId), cancellationToken).ConfigureAwait(false);
        if (sales.Count == 0)
            return [];

        var students = scope.ServiceProvider.GetRequiredService<IStudentClient>();
        var rows = new List<TeacherSaleRow>(sales.Count);
        foreach (var sale in sales)
        {
            var profile = await students.GetOwnProfileAsync(new PlatformActorId(sale.StudentId), cancellationToken).ConfigureAwait(false);
            rows.Add(new TeacherSaleRow(sale, profile?.DisplayName ?? string.Empty));
        }

        return rows;
    }

    public async Task AcceptAsync(PlatformActorId teacherId, Guid saleId, TeacherSalePaymentMethod method, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AcceptTeacherMembershipSaleHandler>()
            .HandleAsync(new AcceptTeacherMembershipSaleCommand(teacherId, new TeacherMembershipSaleId(saleId), method), cancellationToken).ConfigureAwait(false);
    }

    public async Task CancelAsync(PlatformActorId teacherId, Guid saleId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<CancelTeacherMembershipSaleHandler>()
            .HandleAsync(new CancelTeacherMembershipSaleCommand(teacherId, new TeacherMembershipSaleId(saleId)), cancellationToken).ConfigureAwait(false);
    }
}
