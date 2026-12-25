// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Media;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using FlowOS.Web.Privacy;
using FlowOS.Web.Seeding;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;

namespace FlowOS.Tests.Integration.Web;

// #10542 (live half of #7556, DEC-303) — the executed deletion proven on a real database, where the component test's doubles cannot reach:
// one account with a client in TWO spaces, an order and a settlement billed under the account; every step done through the real handler, the
// execution delivered through the outbox to the registered PlatformAccountErasureHandler, and the same delivery repeated.
[Trait("Category", "RequiresContainer")]
[Collection(ScenarioCollection.Name)]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "Disposable fields are released via xUnit's IAsyncLifetime.DisposeAsync.")]
public sealed class AccountDeletionExecutionScenario : IAsyncLifetime
{
    private static readonly DateTimeOffset Anchor = new(2030, 3, 4, 10, 0, 0, TimeSpan.Zero);
    private const string Reason = "verified by a copy of the passport";

    private readonly ScenarioWorld _world;
    private readonly DeletionWebFactory _app;

    public AccountDeletionExecutionScenario(ScenarioWorld world)
    {
        _world = world;
        _app = new DeletionWebFactory(world.ConnectionString, new FixedClock(Anchor));
    }

    // The execution fans out to the erasure handlers of EVERY module that holds the person's data (Zoom, Conversations, Booking notes, the
    // practitioner's integrations …), so the world needs each module's schema — the scenario world migrates only the ones the money path touches.
    // Migrating a context twice is a no-op, so the database shared by the collection stays what the other classes expect.
    public async ValueTask InitializeAsync()
    {
        // The host is built on first use, and the contexts are known only once it has been.
        _ = _app.Services;
        foreach (var context in _app.ContextTypes)
        {
            using var scope = _app.Services.CreateScope();
            // A context with no migrations of its own (the outbox's, whose table a module's migration creates) has nothing to apply,
            // and EF 11 throws on the attempt (#11153).
            var database = ((DbContext)scope.ServiceProvider.GetRequiredService(context)).Database;
            if (database.GetMigrations().Any())
                await database.MigrateAsync();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        if (Directory.Exists(_app.MediaRoot))
            Directory.Delete(_app.MediaRoot, recursive: true);
    }

    [Fact]
    public async Task AnExecutedDeletion_ErasesTheClientsInBothSpaces_AnonymisesTheLedger_TombstonesTheAccount_AndARedeliveryChangesNothing()
    {
        var spaceA = TenantId.New();
        var spaceB = TenantId.New();
        var actor = await SeedAccountAsync("deletion-live");
        var avatar = await SeedAvatarAsync(actor);
        var payer = PaymentClientId.ForPlatformActor(actor);
        var (clientA, clientB) = await SeedClientsAsync(actor, spaceA, spaceB);
        var (orderId, paymentId) = await SeedLedgerAsync(spaceA, payer);
        var (ownCard, spaceCard, savedForSpace) = await SeedProCardsAsync(actor, spaceA, spaceB);
        var requestId = await RequestDeletionAsync(actor);

        await AdvanceAsync(requestId, PrivacyRequestStepKind.Confirmed);
        await AdvanceAsync(requestId, PrivacyRequestStepKind.Found);
        await AdvanceAsync(requestId, PrivacyRequestStepKind.SpacesNotified, notified: 2, total: 2);

        // Before the execution nothing is touched — the steps record, they erase nothing.
        Assert.False((await LoadClientAsync(spaceA, clientA)).IsErased);
        Assert.False((await LoadAccountAsync(actor)).IsDeleted);
        Assert.Equal(BillingPaymentMethodStatus.Active, (await LoadCardAsync(ownCard)).Status);
        Assert.NotNull(await LoadAvatarFileAsync(avatar));

        await AdvanceAsync(requestId, PrivacyRequestStepKind.Executed);
        var delivered = await DeliverTheExecutionAsync(actor);

        var a = await LoadClientAsync(spaceA, clientA);
        var b = await LoadClientAsync(spaceB, clientB);
        Assert.True(a.IsErased);
        Assert.True(b.IsErased);
        Assert.Null(a.LinkedActorId);
        Assert.Null(b.LinkedActorId);
        Assert.Equal("[erased]", a.FirstName);
        Assert.Equal("[erased]", b.FirstName);

        var order = await LoadOrderAsync(orderId);
        var payment = await LoadPaymentAsync(paymentId);
        Assert.Equal(string.Empty, order.Description);
        Assert.Null(order.ClientDisplayName);
        Assert.NotEqual(payer, order.ClientId);
        Assert.Equal(string.Empty, payment.Description);
        Assert.Null(payment.ClientDisplayName);
        Assert.NotEqual(payer, payment.ClientId);
        Assert.Equal(10000, payment.AmountKopecks);

        var account = await LoadAccountAsync(actor);
        Assert.True(account.IsDeleted);
        Assert.Null(account.Email);
        Assert.Null(account.PhoneNumber);
        Assert.StartsWith("released-", account.UserName);

        // #12132 (owner, 04.12: «стираємо й файли, не лише посилання») — the avatar FILE is gone from the media store, not only the account's reference to it.
        Assert.Null(account.AvatarRef);
        Assert.Null(await LoadAvatarFileAsync(avatar));

        var request = await LoadRequestAsync(requestId);
        Assert.Equal(PrivacyRequestStatus.Completed, request.Status);

        // #12068 — the Pro card the person saved for their own subscription can no longer charge: revoked (the renewal sweep charges only an Active
        // one), its token and lookup hash gone; the row stays with its brand for the audit. DEC-429: so is a space's card the person saved; a space's
        // card somebody else saved is left as it was.
        var own = await LoadCardAsync(ownCard);
        Assert.Equal(BillingPaymentMethodStatus.Revoked, own.Status);
        Assert.Equal(string.Empty, own.Token.Value);
        Assert.Equal(string.Empty, own.TokenHash);
        Assert.Equal("Visa", own.Display.Brand);
        var saved = await LoadCardAsync(savedForSpace);
        Assert.Equal(BillingPaymentMethodStatus.Revoked, saved.Status);
        Assert.Equal(string.Empty, saved.Token.Value);
        var space = await LoadCardAsync(spaceCard);
        Assert.Equal(BillingPaymentMethodStatus.Active, space.Status);
        Assert.Equal("space-token-12068", space.Token.Value);

        var before = await SnapshotAsync(actor, spaceA, spaceB, clientA, clientB, orderId, paymentId, ownCard);

        // At-least-once: the same outbox row handed to the same registered handler again must find nothing left to do.
        await RedeliverAsync(delivered);

        Assert.Equal(before, await SnapshotAsync(actor, spaceA, spaceB, clientA, clientB, orderId, paymentId, ownCard));
    }

    // #12132 (Tesseract's review) — an avatar upload that loaded the live account before the deletion executed writes nothing back: the tombstone
    // moved the concurrency token, so the stale row's update fails instead of undeleting the account.
    [Fact]
    public async Task AnUpdateOfTheLiveRowLoadedBeforeTheExecution_DoesNotUndeleteTheAccount()
    {
        var actor = await SeedAccountAsync("deletion-race");
        var requestId = await RequestDeletionAsync(actor);
        await AdvanceAsync(requestId, PrivacyRequestStepKind.Confirmed);
        await AdvanceAsync(requestId, PrivacyRequestStepKind.Found);
        await AdvanceAsync(requestId, PrivacyRequestStepKind.SpacesNotified, notified: 0, total: 0);

        using var stale = _app.Services.CreateScope();
        var users = stale.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var live = (await users.FindByIdAsync(actor.Value.ToString()))!;

        await AdvanceAsync(requestId, PrivacyRequestStepKind.Executed);
        await DeliverTheExecutionAsync(actor);

        live.SetAvatar($"a.{Guid.NewGuid():N}");
        Assert.False((await users.UpdateAsync(live)).Succeeded);

        var account = await LoadAccountAsync(actor);
        Assert.True(account.IsDeleted);
        Assert.Null(account.Email);
        Assert.Null(account.AvatarRef);
    }

    private async Task<PlatformActorId> SeedAccountAsync(string name)
    {
        using var scope = _app.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var email = $"{name}-{Guid.NewGuid():N}@flowos.local";
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For(email), email);
        user.EmailConfirmed = true;
        var created = await users.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("|", created.Errors.Select(e => e.Description)));
        return new PlatformActorId(user.Id);
    }

    // A face uploaded the way the product stores one: the file under an opaque key in the registered media store, the account pointing at it.
    private async Task<MediaRef> SeedAvatarAsync(PlatformActorId actor)
    {
        using var scope = _app.Services.CreateScope();
        var avatar = MediaRef.From($"a.{Guid.NewGuid():N}");
        await scope.ServiceProvider.GetRequiredService<IMediaStore>().PutAsync(avatar, MediaVariant.Original, new MediaContent([1, 2, 3], "image/png"));
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = (await users.FindByIdAsync(actor.Value.ToString()))!;
        user.SetAvatar(avatar.Key);
        Assert.True((await users.UpdateAsync(user)).Succeeded);
        return avatar;
    }

    private async Task<MediaContent?> LoadAvatarFileAsync(MediaRef avatar)
    {
        using var scope = _app.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IMediaStore>().GetAsync(avatar, MediaVariant.Original);
    }

    private async Task<(CrmClientId A, CrmClientId B)> SeedClientsAsync(PlatformActorId actor, TenantId spaceA, TenantId spaceB)
    {
        await using var db = new CrmDbContext(_world.OptionsFor<CrmDbContext>());
        var inA = Client.CreateLinked(spaceA, actor, "ann@example.com", "Ann Teststudent");
        var inB = Client.CreateLinked(spaceB, actor, "ann@example.com", "Ann Teststudent");
        db.Clients.AddRange(inA, inB);
        await db.SaveChangesAsync();
        return (inA.Id, inB.Id);
    }

    private async Task<(OrderId Order, PaymentId Payment)> SeedLedgerAsync(TenantId space, PaymentClientId payer)
    {
        await using var db = new PaymentsDbContext(_world.OptionsFor<PaymentsDbContext>());
        var order = Order.Create(space, ConnectionOwner.Studio(space), payer, "booking-10542", 10000, "Хатха-йога", Anchor, "Ann Teststudent");
        var payment = Payment.Create(space, order.Id, payer, "order-10542", 10000, "Хатха-йога", clientDisplayName: "Ann Teststudent");
        db.Orders.Add(order);
        db.Payments.Add(payment);
        await db.SaveChangesAsync();
        return (order.Id, payment.Id);
    }

    // One Pro card saved for the person's own (practitioner) subscription, one for a space's saved by someone else, one the person saved for a space.
    private async Task<(BillingPaymentMethodId Own, BillingPaymentMethodId Space, BillingPaymentMethodId SavedForSpace)> SeedProCardsAsync(
        PlatformActorId actor, TenantId space, TenantId otherSpace)
    {
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        var own = BillingPaymentMethod.Save(SubscriptionSubject.Practitioner(actor), BillingProvider.LiqPay, new RecurringToken("own-token-12068"),
            $"own-hash-{Guid.NewGuid():N}", new CardDisplay("Visa", "4242"), Anchor);
        var spaces = BillingPaymentMethod.Save(SubscriptionSubject.Studio(space), BillingProvider.LiqPay, new RecurringToken("space-token-12068"),
            $"space-hash-{Guid.NewGuid():N}", new CardDisplay("Mastercard", "5454"), Anchor, PlatformActorId.New());
        var saved = BillingPaymentMethod.Save(SubscriptionSubject.Studio(otherSpace), BillingProvider.LiqPay, new RecurringToken("saved-token-12068"),
            $"saved-hash-{Guid.NewGuid():N}", new CardDisplay("Visa", "1111"), Anchor, actor);
        db.BillingPaymentMethods.AddRange(own, spaces, saved);
        await db.SaveChangesAsync();
        return (own.Id, spaces.Id, saved.Id);
    }

    private async Task<BillingPaymentMethod> LoadCardAsync(BillingPaymentMethodId id)
    {
        using var scope = _app.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<PlatformDbContext>().BillingPaymentMethods.AsNoTracking().SingleAsync(m => m.Id == id);
    }

    private async Task<PrivacyRequestId> RequestDeletionAsync(PlatformActorId actor)
    {
        using var scope = _app.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<RequestAccountDeletionHandler>()
            .HandleAsync(new RequestAccountDeletionCommand(actor), CancellationToken.None);
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        return await db.PrivacyRequests.Where(r => r.ActorId == actor).Select(r => r.Id).SingleAsync();
    }

    private async Task AdvanceAsync(PrivacyRequestId requestId, PrivacyRequestStepKind step, int notified = 0, int total = 0)
    {
        using var scope = _app.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AdvancePrivacyRequestStepHandler>().HandleAsync(
            new AdvancePrivacyRequestStepCommand(
                requestId, step, new OperatorContext(new PlatformActorId(Guid.NewGuid())), "Operator Test", notified, total, Reason),
            CancellationToken.None);
    }

    // The real delivery: the outbox drainer hands the PrivacyRequestCompleted row to every handler registered for it.
    private async Task<OutboxMessage> DeliverTheExecutionAsync(PlatformActorId actor)
    {
        using (var scope = _app.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<OutboxDrainer>().DrainAsync(100, CancellationToken.None);

        var type = typeof(PrivacyRequestCompleted).FullName!;
        for (var i = 0; i < 100; i++)
        {
            using var scope = _app.Services.CreateScope();
            var rows = await scope.ServiceProvider.GetRequiredService<PlatformDbContext>().Set<OutboxMessage>()
                .AsNoTracking().Where(m => m.EventType == type).ToListAsync();
            var row = rows.SingleOrDefault(m => m.Payload.Contains(actor.Value.ToString(), StringComparison.OrdinalIgnoreCase));
            Assert.NotNull(row);
            if (row.HandledAtUtc is not null)
                return row;

            Assert.True(row.Attempts < OutboxDrainer.MaxAttempts, $"the delivery was poisoned: {row.LastError}");
            await Task.Delay(200);
        }

        throw new Xunit.Sdk.XunitException("the execution row was never handled");
    }

    private async Task RedeliverAsync(OutboxMessage row)
    {
        using var scope = _app.Services.CreateScope();
        var handler = scope.ServiceProvider.GetServices<IOutboxEventHandler>().OfType<PlatformAccountErasureHandler>().Single();
        await handler.HandleAsync(row, CancellationToken.None);
    }

    private async Task<Client> LoadClientAsync(TenantId space, CrmClientId id)
    {
        await using var db = new CrmDbContext(_world.OptionsFor<CrmDbContext>());
        return await db.Clients.IgnoreQueryFilters().AsNoTracking().SingleAsync(c => c.Id == id && c.TenantId == space);
    }

    private async Task<Order> LoadOrderAsync(OrderId id)
    {
        await using var db = new PaymentsDbContext(_world.OptionsFor<PaymentsDbContext>());
        return await db.Orders.IgnoreQueryFilters().AsNoTracking().SingleAsync(o => o.Id == id);
    }

    private async Task<Payment> LoadPaymentAsync(PaymentId id)
    {
        await using var db = new PaymentsDbContext(_world.OptionsFor<PaymentsDbContext>());
        return await db.Payments.IgnoreQueryFilters().AsNoTracking().SingleAsync(p => p.Id == id);
    }

    private async Task<FlowOSUser> LoadAccountAsync(PlatformActorId actor)
    {
        using var scope = _app.Services.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>().FindByIdAsync(actor.Value.ToString()))!;
    }

    private async Task<PrivacyRequest> LoadRequestAsync(PrivacyRequestId id)
    {
        using var scope = _app.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<PlatformDbContext>().PrivacyRequests.AsNoTracking().SingleAsync(r => r.Id == id);
    }

    // Everything the execution wrote, as comparable text: a redelivery that rewrote any of it (a fresh tombstone time, another placeholder) shows here.
    private async Task<string> SnapshotAsync(
        PlatformActorId actor, TenantId spaceA, TenantId spaceB, CrmClientId clientA, CrmClientId clientB, OrderId orderId, PaymentId paymentId,
        BillingPaymentMethodId card)
    {
        var proCard = await LoadCardAsync(card);
        var a = await LoadClientAsync(spaceA, clientA);
        var b = await LoadClientAsync(spaceB, clientB);
        var order = await LoadOrderAsync(orderId);
        var payment = await LoadPaymentAsync(paymentId);
        var account = await LoadAccountAsync(actor);
        return string.Join("|",
            a.IsErased, a.Email, a.FirstName, b.IsErased, b.Email, b.FirstName,
            order.ClientId.Value, order.Description, order.ClientDisplayName,
            payment.ClientId.Value, payment.Description, payment.ClientDisplayName, payment.AmountKopecks,
            account.DeletedAtUtc, account.UserName, account.Email, account.SecurityStamp, account.AvatarRef,
            proCard.Status, proCard.RevokedAt, proCard.Token.Value, proCard.TokenHash);
    }
}

internal sealed class DeletionWebFactory(string connectionString, TimeProvider clock) : FlowOSWebFactory(connectionString)
{
    public IReadOnlyList<Type> ContextTypes { get; private set; } = [];

    public string MediaRoot { get; } = Path.Combine(Path.GetTempPath(), "flowos-deletion-media", Guid.NewGuid().ToString("N"));

    protected override void ConfigureContexts(IServiceCollection services)
    {
        RepointEveryRegisteredContext(services);

        ContextTypes = [.. services
            .Select(d => d.ServiceType)
            .Where(t => t.IsGenericType && t.GetGenericTypeDefinition() == typeof(DbContextOptions<>))
            .Select(t => t.GetGenericArguments()[0])
            .Where(t => typeof(DbContext).IsAssignableFrom(t))
            .Distinct()];

        services.RemoveAll<TimeProvider>();
        services.AddSingleton(clock);

        // #12132 — the avatar is a real file in the registered store, under a temporary root rather than the host default the test cannot write.
        services.PostConfigure<FilesystemMediaStoreOptions>(o => o.RootPath = MediaRoot);
    }
}
