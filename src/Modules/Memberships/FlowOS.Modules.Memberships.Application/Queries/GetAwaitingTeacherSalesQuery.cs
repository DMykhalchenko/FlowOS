// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Memberships.Application.Queries;

// #12666 — the teacher's sales still waiting for the money, oldest first: the rows of their «Оплати» to accept.
public sealed record GetAwaitingTeacherSalesQuery(PlatformActorId TeacherId);

public sealed class GetAwaitingTeacherSalesHandler
{
    private readonly ITeacherMembershipRepository _repository;

    public GetAwaitingTeacherSalesHandler(ITeacherMembershipRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<TeacherMembershipSaleDto>> HandleAsync(GetAwaitingTeacherSalesQuery query, CancellationToken cancellationToken) =>
        (await _repository.GetAwaitingSalesAsync(query.TeacherId, cancellationToken).ConfigureAwait(false))
            .Select(TeacherMembershipSaleDto.From)
            .ToList();
}
