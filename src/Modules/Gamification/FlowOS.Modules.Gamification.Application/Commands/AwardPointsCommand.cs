// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Commands;

public sealed record AwardPointsCommand(
    TenantId? TenantId,
    GamificationSubject Subject,
    int Points,
    string Source,
    string Reason);

public sealed class AwardPointsHandler
{
    private readonly IPointTransactionRepository _repository;

    public AwardPointsHandler(IPointTransactionRepository repository) => _repository = repository;

    public Task HandleAsync(AwardPointsCommand command, CancellationToken cancellationToken)
        => GamificationConflict.RunAsync(async () =>
        {
            // Idempotent per source and subject: a replayed trigger awards points at most once.
            if (await _repository.ExistsBySourceAsync(command.TenantId, command.Subject, command.Source, cancellationToken).ConfigureAwait(false))
                return;

            var tx = PointTransaction.Award(
                command.TenantId, command.Subject, command.Points, command.Source, command.Reason, DateTimeOffset.UtcNow);

            await _repository.AddAsync(tx, cancellationToken).ConfigureAwait(false);
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        });
}
