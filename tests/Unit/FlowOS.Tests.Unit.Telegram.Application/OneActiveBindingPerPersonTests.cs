using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Domain.Entities;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Application;

// #2685 — one active binding per person, per tenant.
//
// A binding's natural key is (tenant, telegram_user_id) — one row per TELEGRAM ACCOUNT. Since #2671 it
// names a PERSON, so one person can own two rows, and nothing stopped both being Active. Delivery resolves
// with FirstOrDefault, so it would send to whichever row the scan met first: connect a new account and you
// might keep receiving on the old one. No error, no duplicate — just the wrong chat.
public sealed class OneActiveBindingPerPersonTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private const long OldAccount = 111L;
    private const long NewAccount = 222L;

    private static BindTelegramIdentityHandler Handler(FakeTelegramBindingRepository repo) => new(repo);

    private static BindTelegramIdentityCommand Bind(long telegramUserId, PlatformActorId actor) =>
        new(Tenant, telegramUserId, telegramUserId, actor, null, null);

    [Fact]
    public async Task ConnectingASecondAccount_RevokesTheFirst_SoDeliveryHasOneAnswer()
    {
        var repo = new FakeTelegramBindingRepository();
        var person = new PlatformActorId(Guid.NewGuid());

        await Handler(repo).HandleAsync(Bind(OldAccount, person), CancellationToken.None);
        await Handler(repo).HandleAsync(Bind(NewAccount, person), CancellationToken.None);

        var old = await repo.FindAsync(Tenant, OldAccount, CancellationToken.None);
        var @new = await repo.FindAsync(Tenant, NewAccount, CancellationToken.None);

        Assert.Equal(TelegramBindingStatus.Revoked, old!.Status);
        Assert.Equal(TelegramBindingStatus.Active, @new!.Status);

        // And the resolution delivery performs now has exactly one answer, not «whichever the scan met».
        var active = await repo.FindActiveByActorIdAsync(Tenant, person, CancellationToken.None);
        Assert.Equal(NewAccount, active!.TelegramUserId);
    }

    // The move is REVOKE-THE-OLD, never REFUSE-THE-NEW. Refusing is a cliff, and this aggregate learned
    // that once already (#2570): someone who loses access to their old Telegram — the ordinary reason to
    // connect a new one — could never receive anything again, and could not fix it themselves, because the
    // only disconnect control hangs off the account they no longer have.
    [Fact]
    public async Task ConnectingASecondAccount_IsNotRefused()
    {
        var repo = new FakeTelegramBindingRepository();
        var person = new PlatformActorId(Guid.NewGuid());

        await Handler(repo).HandleAsync(Bind(OldAccount, person), CancellationToken.None);

        var dto = await Handler(repo).HandleAsync(Bind(NewAccount, person), CancellationToken.None);

        Assert.Equal(TelegramBindingStatus.Active, dto.Status);
        Assert.Equal(person, dto.ActorId);
    }

    // Re-binding the SAME account is a reconnect, not a move — it must not revoke the row it is about to
    // activate. (Telegram redelivers webhooks, so this exact call happens twice for one tap.)
    [Fact]
    public async Task ReBindingTheSameAccount_DoesNotRevokeItself()
    {
        var repo = new FakeTelegramBindingRepository();
        var person = new PlatformActorId(Guid.NewGuid());

        await Handler(repo).HandleAsync(Bind(OldAccount, person), CancellationToken.None);

        // Already active — the handler refuses a re-bind of an active row (Telegram's redelivery), and the
        // point here is that it did not revoke itself on the way to refusing.
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler(repo).HandleAsync(Bind(OldAccount, person), CancellationToken.None));

        var binding = await repo.FindAsync(Tenant, OldAccount, CancellationToken.None);
        Assert.Equal(TelegramBindingStatus.Active, binding!.Status);
    }

    // Two DIFFERENT people keep their own bindings. The invariant is per person, not per tenant.
    [Fact]
    public async Task AnotherPersonsBinding_IsUntouched()
    {
        var repo = new FakeTelegramBindingRepository();
        var alice = new PlatformActorId(Guid.NewGuid());
        var bob = new PlatformActorId(Guid.NewGuid());

        await Handler(repo).HandleAsync(Bind(OldAccount, alice), CancellationToken.None);
        await Handler(repo).HandleAsync(Bind(NewAccount, bob), CancellationToken.None);

        var alicesBinding = await repo.FindActiveByActorIdAsync(Tenant, alice, CancellationToken.None);
        var bobsBinding = await repo.FindActiveByActorIdAsync(Tenant, bob, CancellationToken.None);

        Assert.Equal(OldAccount, alicesBinding!.TelegramUserId);
        Assert.Equal(NewAccount, bobsBinding!.TelegramUserId);
    }
}
