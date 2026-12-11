// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

// #12666 — the teacher withdraws a sale nobody paid; nothing was issued, so nothing is revoked.
public sealed record CancelTeacherMembershipSaleCommand(PlatformActorId TeacherId, TeacherMembershipSaleId SaleId);

public sealed class CancelTeacherMembershipSaleHandler
{
    private readonly ITeacherMembershipRepository _repository;
    private readonly TimeProvider _time;

    public CancelTeacherMembershipSaleHandler(ITeacherMembershipRepository repository, TimeProvider time)
    {
        _repository = repository;
        _time = time;
    }

    public async Task HandleAsync(CancelTeacherMembershipSaleCommand command, CancellationToken cancellationToken)
    {
        var sale = await _repository.FindSaleAsync(command.SaleId, command.TeacherId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("membership.sale_not_found");
        sale.Cancel(_time.GetUtcNow());
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
