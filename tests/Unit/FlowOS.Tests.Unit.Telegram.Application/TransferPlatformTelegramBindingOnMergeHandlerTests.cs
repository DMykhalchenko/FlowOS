// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Application;

// #5975, action A / DEC-137 §4 — the Telegram binding's own step of the merge: revoke the retired
// account's binding first, then the survivor takes it (DEC-132's guard satisfied throughout).
public sealed class TransferPlatformTelegramBindingOnMergeHandlerTests
{
    private static readonly Guid SurvivorAccountId = Guid.NewGuid();
    private static readonly Guid RetiredAccountId = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 9, 23, 12, 0, 0, TimeSpan.Zero);
    private const long TelegramUserId = 552210001L;
    private const long TelegramChatId = 552210002L;

    [Fact]
    public async Task Handle_ARetiredActiveBinding_RevokesIt_AndIssuesAnActiveOneForTheSurvivor()
    {
        var retiredBinding = Activated(PlatformActorId.From(RetiredAccountId));
        var repository = new FakeRepository([retiredBinding]);
        var handler = new TransferPlatformTelegramBindingOnMergeHandler(repository);

        await handler.HandleAsync(
            new TransferPlatformTelegramBindingOnMergeCommand(SurvivorAccountId, RetiredAccountId),
            CancellationToken.None);

        Assert.False(retiredBinding.IsActive);
        var survivorBinding = Assert.Single(repository.Bindings, b => b.ActorId.Value == SurvivorAccountId);
        Assert.True(survivorBinding.IsActive);
        Assert.Equal(TelegramUserId, survivorBinding.TelegramUserId);
        Assert.Equal(TelegramChatId, survivorBinding.TelegramChatId);
        Assert.True(repository.SavedChanges);
    }

    // Not every merged pair has a Telegram binding to move — a no-op, not a refusal (DEC-137 §6:
    // idempotent, re-runnable).
    [Fact]
    public async Task Handle_NoActiveBindingOnTheRetiredAccount_IsANoOp()
    {
        var repository = new FakeRepository([]);
        var handler = new TransferPlatformTelegramBindingOnMergeHandler(repository);

        await handler.HandleAsync(
            new TransferPlatformTelegramBindingOnMergeCommand(SurvivorAccountId, RetiredAccountId),
            CancellationToken.None);

        Assert.Empty(repository.Bindings);
        Assert.False(repository.SavedChanges);
    }

    // DEC-137 §6: a merge step must be safe to run twice. A retired account that has already been
    // transferred (no active binding left) is exactly the no-op case above on a re-run.
    [Fact]
    public async Task Handle_CalledTwice_IsIdempotent()
    {
        var retiredBinding = Activated(PlatformActorId.From(RetiredAccountId));
        var repository = new FakeRepository([retiredBinding]);
        var handler = new TransferPlatformTelegramBindingOnMergeHandler(repository);
        var command = new TransferPlatformTelegramBindingOnMergeCommand(SurvivorAccountId, RetiredAccountId);

        await handler.HandleAsync(command, CancellationToken.None);
        await handler.HandleAsync(command, CancellationToken.None);

        Assert.Single(repository.Bindings, b => b.ActorId.Value == SurvivorAccountId && b.IsActive);
    }

    private static PlatformTelegramBinding Activated(PlatformActorId actor)
    {
        var binding = PlatformTelegramBinding.Issue(actor, "abc123", Now);
        binding.Activate(TelegramUserId, TelegramChatId, Now);
        return binding;
    }

    private sealed class FakeRepository(List<PlatformTelegramBinding> bindings) : IPlatformTelegramBindingRepository
    {
        public List<PlatformTelegramBinding> Bindings => bindings;
        public bool SavedChanges { get; private set; }

        public Task AddAsync(PlatformTelegramBinding binding, CancellationToken cancellationToken)
        {
            bindings.Add(binding);
            return Task.CompletedTask;
        }

        public Task<PlatformTelegramBinding?> FindByCodeAsync(string code, CancellationToken cancellationToken) =>
            Task.FromResult(bindings.FirstOrDefault(b => b.Code == code));

        public Task<PlatformTelegramBinding?> FindActiveByTelegramUserIdAsync(long telegramUserId, CancellationToken cancellationToken) =>
            Task.FromResult(bindings.Where(b => b.IsActive && b.TelegramUserId == telegramUserId)
                .OrderByDescending(b => b.ActivatedAtUtc).FirstOrDefault());

        public Task<IReadOnlyList<PlatformTelegramBinding>> ListActiveByActorAsync(
            PlatformActorId actorId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PlatformTelegramBinding>>(
                [.. bindings.Where(b => b.IsActive && b.ActorId == actorId).OrderByDescending(b => b.ActivatedAtUtc)]);

        public Task<bool> HasActiveBindingAsync(PlatformActorId actorId, CancellationToken cancellationToken) =>
            Task.FromResult(bindings.Any(b => b.IsActive && b.ActorId == actorId));

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            SavedChanges = true;
            return Task.CompletedTask;
        }
    }
}
