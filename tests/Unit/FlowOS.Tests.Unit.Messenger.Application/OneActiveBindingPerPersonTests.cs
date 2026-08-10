using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Commands;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Messenger.Application;

// #3858 — mirrors Telegram's OneActiveBindingPerPersonTests (#2685) exactly. A binding's natural key is
// (tenant, page, surface, page-scoped id) — one row per Facebook/Instagram ACCOUNT. Since a binding
// names a PERSON, one person can own two rows on the same Page+Surface, and delivery resolves with
// FindActiveByActorIdAsync → whichever the caller treats as "the" active row — so two Active rows for
// one (actor, page, surface) is the same silent-wrong-recipient hazard #2685 fixed for Telegram.
public sealed class OneActiveBindingPerPersonTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly MetaPageId PageA = new("page-a");
    private const string OldPsid = "psid-old";
    private const string NewPsid = "psid-new";

    private static BindMessengerIdentityHandler Handler(FakeMessengerBindingRepository repo) => new(repo);

    private static BindMessengerIdentityCommand Bind(string psid, PlatformActorId actor) =>
        new(Tenant, PageA, MessengerSurface.Facebook, psid, actor, null, null);

    [Fact]
    public async Task ConnectingASecondAccount_RevokesTheFirst_SoDeliveryHasOneAnswer()
    {
        var repo = new FakeMessengerBindingRepository();
        var person = new PlatformActorId(Guid.NewGuid());

        await Handler(repo).HandleAsync(Bind(OldPsid, person), CancellationToken.None);
        await Handler(repo).HandleAsync(Bind(NewPsid, person), CancellationToken.None);

        var old = await repo.FindAsync(Tenant, PageA, MessengerSurface.Facebook, OldPsid, CancellationToken.None);
        var @new = await repo.FindAsync(Tenant, PageA, MessengerSurface.Facebook, NewPsid, CancellationToken.None);

        Assert.Equal(MessengerBindingStatus.Revoked, old!.Status);
        Assert.Equal(MessengerBindingStatus.Active, @new!.Status);

        var active = await repo.FindActiveByActorIdAsync(Tenant, person, PageA, MessengerSurface.Facebook, CancellationToken.None);
        Assert.Equal(NewPsid, active!.PageScopedUserId);
    }

    // The move is REVOKE-THE-OLD, never REFUSE-THE-NEW — same reasoning as Telegram (#2570/#2685).
    [Fact]
    public async Task ConnectingASecondAccount_IsNotRefused()
    {
        var repo = new FakeMessengerBindingRepository();
        var person = new PlatformActorId(Guid.NewGuid());

        await Handler(repo).HandleAsync(Bind(OldPsid, person), CancellationToken.None);

        var binding = await Handler(repo).HandleAsync(Bind(NewPsid, person), CancellationToken.None);

        Assert.Equal(MessengerBindingStatus.Active, binding.Status);
        Assert.Equal(person, binding.ActorId);
    }

    // Re-binding the SAME PSID is a reconnect, not a move — must not revoke the row it is about to
    // activate. (Meta redelivers webhooks, so this exact call happens twice for one contact.)
    [Fact]
    public async Task ReBindingTheSamePsid_DoesNotRevokeItself()
    {
        var repo = new FakeMessengerBindingRepository();
        var person = new PlatformActorId(Guid.NewGuid());

        await Handler(repo).HandleAsync(Bind(OldPsid, person), CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler(repo).HandleAsync(Bind(OldPsid, person), CancellationToken.None));

        var binding = await repo.FindAsync(Tenant, PageA, MessengerSurface.Facebook, OldPsid, CancellationToken.None);
        Assert.Equal(MessengerBindingStatus.Active, binding!.Status);
    }

    // Two DIFFERENT people keep their own bindings. The invariant is per person, not per tenant.
    [Fact]
    public async Task AnotherPersonsBinding_IsUntouched()
    {
        var repo = new FakeMessengerBindingRepository();
        var alice = new PlatformActorId(Guid.NewGuid());
        var bob = new PlatformActorId(Guid.NewGuid());

        await Handler(repo).HandleAsync(Bind(OldPsid, alice), CancellationToken.None);
        await Handler(repo).HandleAsync(Bind(NewPsid, bob), CancellationToken.None);

        var alicesBinding = await repo.FindActiveByActorIdAsync(Tenant, alice, PageA, MessengerSurface.Facebook, CancellationToken.None);
        var bobsBinding = await repo.FindActiveByActorIdAsync(Tenant, bob, PageA, MessengerSurface.Facebook, CancellationToken.None);

        Assert.Equal(OldPsid, alicesBinding!.PageScopedUserId);
        Assert.Equal(NewPsid, bobsBinding!.PageScopedUserId);
    }

    // No ref code at all (a stranger just messages the Page) — a Pending binding is created, nobody
    // is bound, and no exception is thrown (mirrors TelegramBotStartCommandHandler's bare /start path).
    [Fact]
    public async Task NoActorId_CreatesAPendingBinding_BindsNobody()
    {
        var repo = new FakeMessengerBindingRepository();

        var binding = await Handler(repo).HandleAsync(
            new BindMessengerIdentityCommand(Tenant, PageA, MessengerSurface.Facebook, OldPsid, null, null, null),
            CancellationToken.None);

        Assert.Equal(MessengerBindingStatus.Pending, binding.Status);
        Assert.Null(binding.ActorId);
    }
}
