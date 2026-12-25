// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// #11061 — «Мої оплати» reads a person's payments through ONE query over the person's CRM clients (one per space) and the person themselves (a payment to a teacher with no space). Against a
// real database because a Contains over a converted value object, and a match on a complex property's two columns, translate only here — a fake repository would pass a query that cannot run.
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class PersonPaymentsReadTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"person_payments_read_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new PaymentsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>().UseNpgsql(_connectionString).Options;

    private async Task<Payment> SeedAsync(TenantId tenant, ConnectionOwner payee, PaymentClientId client, string subject, long amount, PaymentClientId? paidAs = null)
    {
        await using var ctx = new PaymentsDbContext(Options());
        var order = Order.Create(tenant, payee, client, subject, amount, "Клас", Now);
        await new OrderRepository(ctx).AddAsync(order, CancellationToken.None);
        var payment = Payment.Create(tenant, order.Id, paidAs ?? client, $"ref-{subject}", amount, "Клас", provider: PaymentProvider.LiqPay);
        payment.MarkCompleted("callback", Now);
        await new PaymentRepository(ctx).AddAsync(payment, CancellationToken.None);
        await ctx.SaveChangesAsync();
        return payment;
    }

    private async Task<IReadOnlyList<PersonSettlement>> ReadAsync(Guid person, params Guid[] crmClients)
    {
        await using var ctx = new PaymentsDbContext(Options());
        return await new PaymentRepository(ctx).GetByPersonAsync(person, crmClients, CancellationToken.None);
    }

    [Fact]
    public async Task AllOfAPersonsRows_AreFound_AcrossSpaces_AndNothingOfAnyoneElse()
    {
        var person = PlatformActorId.New();
        var clientInA = Guid.NewGuid();
        var clientInB = Guid.NewGuid();
        var spaceA = TenantId.New();
        var spaceB = TenantId.New();
        var teacher = PlatformActorId.New();

        var inA = await SeedAsync(spaceA, ConnectionOwner.Studio(spaceA), PaymentClientId.ForCrmClient(clientInA), "a", 10_000);
        var inB = await SeedAsync(spaceB, ConnectionOwner.Studio(spaceB), PaymentClientId.ForCrmClient(clientInB), "b", 20_000);
        var toTeacher = await SeedAsync(spaceA, ConnectionOwner.Practitioner(teacher), PaymentClientId.ForPlatformActor(person), "t", 30_000);
        await SeedAsync(spaceA, ConnectionOwner.Studio(spaceA), PaymentClientId.ForCrmClient(Guid.NewGuid()), "someone-else-in-a", 40_000);
        await SeedAsync(spaceB, ConnectionOwner.Studio(spaceB), PaymentClientId.ForPlatformActor(PlatformActorId.New()), "another-person", 50_000);

        var rows = await ReadAsync(person.Value, clientInA, clientInB);

        Assert.Equal(
            new[] { inA.Id.Value, inB.Id.Value, toTeacher.Id.Value }.OrderBy(g => g),
            rows.Select(r => r.Payment.Id.Value).OrderBy(g => g));
    }

    [Fact]
    public async Task ASpacesRows_AreNotReadableThroughAClientOfAnotherSpace()
    {
        var spaceA = TenantId.New();
        var clientInA = Guid.NewGuid();
        var someoneElseInB = Guid.NewGuid();
        await SeedAsync(spaceA, ConnectionOwner.Studio(spaceA), PaymentClientId.ForCrmClient(clientInA), "a", 10_000);

        Assert.Empty(await ReadAsync(Guid.NewGuid(), someoneElseInB));
    }

    // The sharpest case: a CRM client id and a platform actor id are both Guids in one column, so a match on the value alone — ignoring the kind — would hand one person's payments to another.
    [Fact]
    public async Task ACrmClientAndAnActorSharingAGuid_DoNotSeeEachOthersRows()
    {
        var shared = Guid.NewGuid();
        var space = TenantId.New();
        var asClient = await SeedAsync(space, ConnectionOwner.Studio(space), PaymentClientId.ForCrmClient(shared), "as-client", 10_000);
        var asActor = await SeedAsync(space, ConnectionOwner.Studio(space), PaymentClientId.ForPlatformActor(PlatformActorId.From(shared)), "as-actor", 20_000);

        var actorWithUnrelatedClient = await ReadAsync(shared, Guid.NewGuid());
        var clientWithUnrelatedActor = await ReadAsync(Guid.NewGuid(), shared);

        Assert.Equal(asActor.Id.Value, Assert.Single(actorWithUnrelatedClient).Payment.Id.Value);
        Assert.Equal(asClient.Id.Value, Assert.Single(clientWithUnrelatedActor).Payment.Id.Value);
    }

    // #11596 — rows already stored wrong: the debt is the person's, the money on it carries their id under the CRM kind.
    [Fact]
    public async Task MoneyFiledUnderTheCrmKind_OnAPersonsOwnDebt_IsTheirs()
    {
        var person = PlatformActorId.New();
        var space = TenantId.New();
        var misfiled = await SeedAsync(space, ConnectionOwner.Studio(space), PaymentClientId.ForPlatformActor(person), "misfiled", 10_000, paidAs: PaymentClientId.ForCrmClient(person.Value));

        Assert.Equal(misfiled.Id.Value, Assert.Single(await ReadAsync(person.Value)).Payment.Id.Value);
    }

    [Fact]
    public async Task WhoWasPaid_IsReadThroughTheOrder_ByKindAndId()
    {
        var space = TenantId.New();
        var teacher = PlatformActorId.New();
        var client = Guid.NewGuid();
        var toStudio = await SeedAsync(space, ConnectionOwner.Studio(space), PaymentClientId.ForCrmClient(client), "studio", 10_000);
        var toTeacher = await SeedAsync(space, ConnectionOwner.Practitioner(teacher), PaymentClientId.ForCrmClient(client), "teacher", 20_000);

        var rows = await ReadAsync(Guid.NewGuid(), client);

        var studioRow = rows.Single(r => r.Payment.Id == toStudio.Id);
        var teacherRow = rows.Single(r => r.Payment.Id == toTeacher.Id);
        Assert.Equal((ConnectionOwnerKind.Studio, space.Value), (studioRow.PayeeKind, studioRow.PayeeId));
        Assert.Equal((ConnectionOwnerKind.Practitioner, teacher.Value), (teacherRow.PayeeKind, teacherRow.PayeeId));
    }

    // A payment of a merged-away client is found through the survivor: the client merge repoints the row (RepointClientOnMerge), and the read needs no path of its own for it.
    [Fact]
    public async Task APaymentOfAMergedAwayClient_IsFoundThroughTheSurvivor_AndNoLongerThroughTheRetired()
    {
        var space = TenantId.New();
        var retired = Guid.NewGuid();
        var survivor = Guid.NewGuid();
        var payment = await SeedAsync(space, ConnectionOwner.Studio(space), PaymentClientId.ForCrmClient(retired), "merged", 10_000);

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var loaded = await ctx.Payments.SingleAsync(p => p.Id == payment.Id);
            loaded.RepointClientOnMerge(PaymentClientId.ForCrmClient(survivor), Now);
            await ctx.SaveChangesAsync();
        }

        Assert.Equal(payment.Id.Value, Assert.Single(await ReadAsync(Guid.NewGuid(), survivor)).Payment.Id.Value);
        Assert.Empty(await ReadAsync(Guid.NewGuid(), retired));
    }

    [Fact]
    public async Task AnEmptyClientList_StillFindsWhatWasBilledToThePersonThemselves()
    {
        var person = PlatformActorId.New();
        var space = TenantId.New();
        var payment = await SeedAsync(space, ConnectionOwner.Practitioner(PlatformActorId.New()), PaymentClientId.ForPlatformActor(person), "solo", 10_000);

        Assert.Equal(payment.Id.Value, Assert.Single(await ReadAsync(person.Value)).Payment.Id.Value);
    }
}
