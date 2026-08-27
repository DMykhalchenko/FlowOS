// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Application;

public sealed class IssueTelegramBindingAdoptionCodeHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 8, 27, 10, 0, 0, TimeSpan.Zero);
    private const long TelegramUserId = 987654321;

    [Fact]
    public async Task Handle_FirstCall_MintsAFreshRedeemableCode()
    {
        var repository = new FakeAdoptionCodeRepository();
        var handler = new IssueTelegramBindingAdoptionCodeHandler(repository, new FakeTimeProvider(Now));

        var code = await handler.HandleAsync(
            new IssueTelegramBindingAdoptionCodeCommand(Tenant, TelegramUserId), CancellationToken.None);

        Assert.False(string.IsNullOrWhiteSpace(code));
        var stored = await repository.FindByCodeAsync(Tenant, code, CancellationToken.None);
        Assert.NotNull(stored);
        Assert.True(stored!.IsRedeemable(Now));
    }

    // A redelivered webhook — or the same still-Pending account sending /start twice — must not pile up
    // live codes: each is a chance to leak, and Confirm should still match the code an earlier reply
    // already carried.
    [Fact]
    public async Task Handle_CalledTwiceForTheSameAccount_ReturnsTheSameCode()
    {
        var repository = new FakeAdoptionCodeRepository();
        var handler = new IssueTelegramBindingAdoptionCodeHandler(repository, new FakeTimeProvider(Now));

        var first = await handler.HandleAsync(
            new IssueTelegramBindingAdoptionCodeCommand(Tenant, TelegramUserId), CancellationToken.None);
        var second = await handler.HandleAsync(
            new IssueTelegramBindingAdoptionCodeCommand(Tenant, TelegramUserId), CancellationToken.None);

        Assert.Equal(first, second);
    }

    [Fact]
    public async Task Handle_ForADifferentAccount_MintsADistinctCode()
    {
        var repository = new FakeAdoptionCodeRepository();
        var handler = new IssueTelegramBindingAdoptionCodeHandler(repository, new FakeTimeProvider(Now));

        var first = await handler.HandleAsync(
            new IssueTelegramBindingAdoptionCodeCommand(Tenant, TelegramUserId), CancellationToken.None);
        var second = await handler.HandleAsync(
            new IssueTelegramBindingAdoptionCodeCommand(Tenant, TelegramUserId + 1), CancellationToken.None);

        Assert.NotEqual(first, second);
    }

    private sealed class FakeAdoptionCodeRepository : ITelegramBindingAdoptionCodeRepository
    {
        private readonly List<TelegramBindingAdoptionCode> _store = [];

        public Task<TelegramBindingAdoptionCode?> FindByCodeAsync(
            TenantId tenantId, string code, CancellationToken cancellationToken) =>
            Task.FromResult(_store.FirstOrDefault(c => c.TenantId == tenantId && c.Code == code));

        public Task<TelegramBindingAdoptionCode?> FindRedeemableForTelegramUserAsync(
            TenantId tenantId, long telegramUserId, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult(_store.FirstOrDefault(c =>
                c.TenantId == tenantId && c.TelegramUserId == telegramUserId && c.IsRedeemable(now)));

        public Task AddAsync(TelegramBindingAdoptionCode code, CancellationToken cancellationToken)
        {
            _store.Add(code);
            return Task.CompletedTask;
        }

        public Task<bool> SaveChangesAsync(CancellationToken cancellationToken) => Task.FromResult(true);
    }

    private sealed class FakeTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
