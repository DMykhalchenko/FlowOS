// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Application;

// #5975, DEC-136/DEC-137 action B. The eligibility rule this handler re-proves server-side (spec → Repair
// actions): never offered — and here, never allowed to run — for the sole active binding of its Telegram
// user, because that is a working sign-in, not the FlowOS#5876 duplicate shape this page reports.
public sealed class RevokePlatformTelegramBindingByOperatorHandlerTests
{
    private static readonly PlatformActorId Account = new(Guid.NewGuid());
    private static readonly PlatformActorId OtherAccount = new(Guid.NewGuid());
    private static readonly PlatformActorId Operator = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = new(2026, 9, 23, 12, 0, 0, TimeSpan.Zero);
    private const long TelegramUserId = 552210001L;

    [Fact]
    public async Task Handle_ADuplicatedBinding_RevokesIt()
    {
        var binding = Activated(Account);
        var repository = new FakeRepository([binding]);
        // The Telegram user is held active by TWO actors — exactly the duplicate shape the page reports.
        var reader = new FakeAdminReader([TelegramUserId]);
        var handler = new RevokePlatformTelegramBindingByOperatorHandler(repository, reader);

        await handler.HandleAsync(
            new RevokePlatformTelegramBindingByOperatorCommand(Operator, Account.Value, "duplicate, DEC-136 repair"),
            CancellationToken.None);

        Assert.False(binding.IsActive);
        Assert.True(repository.SavedChanges);
    }

    [Fact]
    public async Task Handle_TheSoleActiveBindingForItsTelegramUser_Refuses()
    {
        var binding = Activated(Account);
        var repository = new FakeRepository([binding]);
        // Not in the duplicated set: this Telegram user has exactly one active binding.
        var reader = new FakeAdminReader([]);
        var handler = new RevokePlatformTelegramBindingByOperatorHandler(repository, reader);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new RevokePlatformTelegramBindingByOperatorCommand(Operator, Account.Value, "reason enough"),
            CancellationToken.None));

        Assert.Equal("identity_repair.binding_is_only_active", ex.Message);
        Assert.True(binding.IsActive);
        Assert.False(repository.SavedChanges);
    }

    [Fact]
    public async Task Handle_NoActiveBindingForTheAccount_Refuses()
    {
        var repository = new FakeRepository([]);
        var reader = new FakeAdminReader([TelegramUserId]);
        var handler = new RevokePlatformTelegramBindingByOperatorHandler(repository, reader);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new RevokePlatformTelegramBindingByOperatorCommand(Operator, Account.Value, "reason enough"),
            CancellationToken.None));

        Assert.Equal("identity_repair.binding_not_active", ex.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("too short")]
    public async Task Handle_AReasonUnderTheMinimum_Refuses(string reason)
    {
        var binding = Activated(Account);
        var repository = new FakeRepository([binding]);
        var reader = new FakeAdminReader([TelegramUserId]);
        var handler = new RevokePlatformTelegramBindingByOperatorHandler(repository, reader);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new RevokePlatformTelegramBindingByOperatorCommand(Operator, Account.Value, reason),
            CancellationToken.None));

        Assert.Equal("identity_repair.reason_required", ex.Message);
        Assert.True(binding.IsActive);
    }

    private static PlatformTelegramBinding Activated(PlatformActorId actor)
    {
        var binding = PlatformTelegramBinding.Issue(actor, "abc123", Now);
        binding.Activate(TelegramUserId, TelegramUserId, Now);
        return binding;
    }

    private sealed class FakeRepository(List<PlatformTelegramBinding> bindings) : IPlatformTelegramBindingRepository
    {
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
                bindings.Where(b => b.IsActive && b.ActorId == actorId).ToList());

        public Task<bool> HasActiveBindingAsync(PlatformActorId actorId, CancellationToken cancellationToken) =>
            Task.FromResult(bindings.Any(b => b.IsActive && b.ActorId == actorId));

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            SavedChanges = true;
            return Task.CompletedTask;
        }
    }

    // Reports exactly the Telegram user ids that are "duplicated" (held active by more than one actor) — the
    // handler only needs to ask "is this one of them", never the full DuplicateTelegramUser shape.
    private sealed class FakeAdminReader(IReadOnlyList<long> duplicatedTelegramUserIds) : IPlatformTelegramBindingAdminReader
    {
        public Task<IReadOnlyList<ActiveTelegramBindingView>> ListActiveForActorsAsync(
            IReadOnlyCollection<Guid> actorIds, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ActiveTelegramBindingView>>([]);

        public Task<IReadOnlyList<DuplicateTelegramUser>> ListUsersActiveUnderMultipleActorsAsync(
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<DuplicateTelegramUser>>(
            [.. duplicatedTelegramUserIds.Select(id => new DuplicateTelegramUser(id,
            [
                new ActiveTelegramBindingView(Account.Value, id, Now),
                new ActiveTelegramBindingView(OtherAccount.Value, id, Now),
            ]))]);
    }
}
