// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

// #12666 (owner 11.12, option c) — the teacher took the money in person: the abonement is issued now. The sale is found by the teacher's id, so another
// teacher's sale is not found; a second press is refused by the aggregate, and the row version makes two racing presses one.
public sealed record AcceptTeacherMembershipSaleCommand(PlatformActorId TeacherId, TeacherMembershipSaleId SaleId, TeacherSalePaymentMethod Method);

public sealed class AcceptTeacherMembershipSaleHandler
{
    private readonly ITeacherMembershipRepository _repository;
    private readonly TimeProvider _time;

    public AcceptTeacherMembershipSaleHandler(ITeacherMembershipRepository repository, TimeProvider time)
    {
        _repository = repository;
        _time = time;
    }

    public async Task<TeacherMembershipDto> HandleAsync(AcceptTeacherMembershipSaleCommand command, CancellationToken cancellationToken)
    {
        var sale = await _repository.FindSaleAsync(command.SaleId, command.TeacherId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("membership.sale_not_found");
        var membership = sale.AcceptPayment(command.Method, _time.GetUtcNow());
        await _repository.AddAsync(membership, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return TeacherMembershipDto.From(membership);
    }
}
