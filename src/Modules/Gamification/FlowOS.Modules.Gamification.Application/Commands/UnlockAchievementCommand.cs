// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Commands;

public sealed record UnlockAchievementCommand(
    TenantId? TenantId,
    GamificationSubject Subject,
    AchievementType Type,
    string TriggerRef);

public sealed class UnlockAchievementHandler
{
    private readonly IAchievementRepository _repository;

    public UnlockAchievementHandler(IAchievementRepository repository) => _repository = repository;

    public Task<AchievementDto> HandleAsync(UnlockAchievementCommand command, CancellationToken cancellationToken)
        => GamificationConflict.RunAsync(async () =>
        {
            var existing = await _repository.FindAsync(command.TenantId, command.Subject, command.Type, cancellationToken).ConfigureAwait(false);
            if (existing is null)
            {
                existing = Achievement.Create(command.TenantId, command.Subject, command.Type);
                await _repository.AddAsync(existing, cancellationToken).ConfigureAwait(false);
            }

            existing.Unlock(command.TriggerRef, DateTimeOffset.UtcNow);
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return AchievementDto.From(existing);
        });
}
