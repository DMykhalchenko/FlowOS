using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Web.Telegram;
using Xunit;

namespace FlowOS.Tests.Component;

// #6113 — the outbox consumer that closed the synchronous-Telegram-call deviation flagged in review of
// PR #6105. Proves the wrapper actually deserializes a REAL PlatformAccountsMerged payload shape (plain
// Guid fields, not value-object-wrapped) and delegates to the real handler — not a mock standing in for
// the delegation.
public sealed class PlatformAccountsMergedTelegramBindingHandlerTests
{
    private static readonly Guid SurvivorAccountId = Guid.NewGuid();
    private static readonly Guid RetiredAccountId = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 9, 23, 12, 0, 0, TimeSpan.Zero);
    private const long TelegramUserId = 552210001L;
    private const long TelegramChatId = 552210002L;

    [Fact]
    public void EventType_IsPlatformAccountsMergedsFullName()
    {
        var handler = new PlatformAccountsMergedTelegramBindingHandler(
            new TransferPlatformTelegramBindingOnMergeHandler(new FakeRepository([])));

        Assert.Equal(
            "FlowOS.Modules.Platform.Domain.Events.PlatformAccountsMerged", handler.EventType);
    }

    [Fact]
    public async Task HandleAsync_ARealPlatformAccountsMergedPayload_TransfersTheBinding()
    {
        var retiredBinding = Activated(PlatformActorId.From(RetiredAccountId));
        var repository = new FakeRepository([retiredBinding]);
        var handler = new PlatformAccountsMergedTelegramBindingHandler(
            new TransferPlatformTelegramBindingOnMergeHandler(repository));
        var message = APlatformAccountsMergedMessage(SurvivorAccountId, RetiredAccountId);

        await handler.HandleAsync(message, CancellationToken.None);

        Assert.False(retiredBinding.IsActive);
        var survivorBinding = Assert.Single(repository.Bindings, b => b.ActorId.Value == SurvivorAccountId);
        Assert.True(survivorBinding.IsActive);
        Assert.True(repository.SavedChanges);
    }

    // Not every merged pair has a Telegram binding — the outbox delivery itself must not fail on that,
    // same no-op contract as the wrapped handler's own test.
    [Fact]
    public async Task HandleAsync_NoActiveBindingOnTheRetiredAccount_IsANoOp()
    {
        var repository = new FakeRepository([]);
        var handler = new PlatformAccountsMergedTelegramBindingHandler(
            new TransferPlatformTelegramBindingOnMergeHandler(repository));
        var message = APlatformAccountsMergedMessage(SurvivorAccountId, RetiredAccountId);

        await handler.HandleAsync(message, CancellationToken.None);

        Assert.Empty(repository.Bindings);
        Assert.False(repository.SavedChanges);
    }

    // #2544/ADR-0015 — delivery is at-least-once. A redelivered message must transfer nothing a second
    // time, proving the outbox path is idempotent, not only the handler it wraps in isolation.
    [Fact]
    public async Task HandleAsync_TheSameMessageTwice_IsIdempotent()
    {
        var retiredBinding = Activated(PlatformActorId.From(RetiredAccountId));
        var repository = new FakeRepository([retiredBinding]);
        var handler = new PlatformAccountsMergedTelegramBindingHandler(
            new TransferPlatformTelegramBindingOnMergeHandler(repository));
        var message = APlatformAccountsMergedMessage(SurvivorAccountId, RetiredAccountId);

        await handler.HandleAsync(message, CancellationToken.None);
        await handler.HandleAsync(message, CancellationToken.None);

        Assert.Single(repository.Bindings, b => b.ActorId.Value == SurvivorAccountId && b.IsActive);
    }

    private static OutboxMessage APlatformAccountsMergedMessage(Guid survivorAccountId, Guid retiredAccountId)
    {
        // The real event's own shape: plain Guid fields (not { "Value": ... }-wrapped value objects) for
        // everything but OperatorId — which this handler has no use for and does not declare, matching
        // BookingCancelledStudioAnnouncementHandlerTests' own precedent for a payload the consumer narrows.
        var payload = JsonSerializer.Serialize(new
        {
            SurvivorAccountId = survivorAccountId,
            RetiredAccountId = retiredAccountId,
            MergeId = Guid.NewGuid(),
            OperatorId = new { Value = Guid.NewGuid() },
            OccurredAtUtc = Now,
        });
        return OutboxMessage.For(
            tenantId: null, // PlatformAccountsMerged is raised by an IPlatformOwned aggregate — no tenant.
            "FlowOS.Modules.Platform.Domain.Events.PlatformAccountsMerged",
            payload,
            Now);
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
