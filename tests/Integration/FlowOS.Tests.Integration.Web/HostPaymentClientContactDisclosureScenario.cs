// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Compliance.Application.Commands;
using FlowOS.Modules.Compliance.Application.Queries;
using FlowOS.Modules.Compliance.Infrastructure.Persistence;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using FlowOS.Web.CRM;
using FlowOS.Web.Practitioner;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #3128/#6142 — the disclosure-audit control's write side, proven against a REAL database, not fakes.
// Exercises the actual production classes (HostPaymentClient, CrmAdminClient,
// RecordContactDisclosureHandler) through a real minimal DI container over the same Postgres instance
// every other ScenarioWorld-based test shares — never a hand-copy of their logic, so a change to any of
// them that breaks this contract fails HERE, not silently.
[Trait("Category", "RequiresContainer")]
[Collection(ScenarioCollection.Name)]
public sealed class HostPaymentClientContactDisclosureScenario
{
    private readonly ScenarioWorld _world;

    public HostPaymentClientContactDisclosureScenario(ScenarioWorld world) => _world = world;

    private ServiceProvider BuildServices()
    {
        var services = new ServiceCollection();
        var connectionString = _world.ConnectionString;

        services.AddDbContext<PaymentsDbContext>(o => o.UseNpgsql(connectionString));
        services.AddDbContext<CrmDbContext>(o => o.UseNpgsql(connectionString));
        services.AddDbContext<ComplianceDbContext>(o => o.UseNpgsql(connectionString));

        services.AddScoped<IPaymentRepository, PaymentRepository>();
        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<IClientRepository, ClientRepository>();
        services.AddScoped<GetClientQueryHandler>();
        services.AddScoped<ICrmAdminClient, CrmAdminClient>();
        services.AddScoped<IContactDisclosureRepository, EfContactDisclosureRepository>();
        services.AddScoped<RecordContactDisclosureHandler>();

        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task GetAsync_ForACrmClientWithContact_ResolvesItAndRecordsExactlyOneDisclosure()
    {
        var tenant = TenantId.New();
        var viewer = PlatformActorId.New();

        var clientId = await AClientExistsAsync(tenant, "Дарʼя", "Коваль", "+380671112233", "darya@example.test");
        var paymentId = await APendingPaymentExistsAsync(tenant, clientId);

        await using var services = BuildServices();
        var hostPayments = new HostPaymentClient(services.GetRequiredService<IServiceScopeFactory>());

        var view = await hostPayments.GetAsync(tenant.Value, paymentId.Value, viewer, CancellationToken.None);

        Assert.NotNull(view);
        Assert.Equal(clientId.Value, view!.ClientId);
        Assert.Equal("+380671112233", view.ClientPhone);
        Assert.Equal("darya@example.test", view.ClientEmail);

        var disclosures = await ReadDisclosuresAsync(tenant);
        var row = Assert.Single(disclosures);
        Assert.Equal(tenant, row.TenantId);
        Assert.Equal(viewer, row.ViewerActorId);
        Assert.Equal(paymentId.Value, row.SubjectId);
    }

    // Deferred Controls rule #4 — a refusal (here: an erased client) is not a disclosure, and writes
    // nothing. Acceptance criteria (#6142) — the reach degrades to "omit", never a broken link.
    [Fact]
    public async Task GetAsync_ForAnErasedClient_ResolvesNoContact_AndRecordsNoDisclosure()
    {
        var tenant = TenantId.New();
        var viewer = PlatformActorId.New();

        var clientId = await AClientExistsAsync(tenant, "Ганна", "Бойко", "+380671110000", "hanna@example.test");
        await EraseClientAsync(tenant, clientId);
        var paymentId = await APendingPaymentExistsAsync(tenant, clientId);

        await using var services = BuildServices();
        var hostPayments = new HostPaymentClient(services.GetRequiredService<IServiceScopeFactory>());

        var view = await hostPayments.GetAsync(tenant.Value, paymentId.Value, viewer, CancellationToken.None);

        Assert.NotNull(view);
        Assert.Equal(Guid.Empty, view!.ClientId);
        Assert.Null(view.ClientPhone);
        Assert.Null(view.ClientEmail);

        Assert.Empty(await ReadDisclosuresAsync(tenant));
    }

    // #10828 layer 4d — the credit sheet's contact row: the same disclosure as GetAsync, keyed on the ORDER.
    [Fact]
    public async Task GetOrderContactAsync_ForACrmClient_ReturnsTheContact_AndRecordsOneOrderDisclosure()
    {
        var tenant = TenantId.New();
        var viewer = PlatformActorId.New();
        var clientId = await AClientExistsAsync(tenant, "Дарʼя", "Коваль", "+380671112233", "darya@example.test");
        var orderId = await AnOrderExistsAsync(tenant, clientId);

        await using var services = BuildServices();
        var hostPayments = new HostPaymentClient(services.GetRequiredService<IServiceScopeFactory>());

        var contact = await hostPayments.GetOrderContactAsync(tenant.Value, orderId.Value, viewer, CancellationToken.None);

        Assert.NotNull(contact);
        Assert.Equal(clientId.Value, contact!.ClientId);
        Assert.Equal("+380671112233", contact.Phone);
        Assert.Equal("darya@example.test", contact.Email);

        var row = Assert.Single(await ReadDisclosuresAsync(tenant));
        Assert.Equal(viewer, row.ViewerActorId);
        Assert.Equal(orderId.Value, row.SubjectId);
        Assert.Equal(FlowOS.Modules.Compliance.Domain.ValueObjects.DisclosedSubjectKind.Order, row.Subject.Kind);
    }

    [Fact]
    public async Task GetOrderContactAsync_ForAnErasedClient_ReturnsNull_AndRecordsNoDisclosure()
    {
        var tenant = TenantId.New();
        var clientId = await AClientExistsAsync(tenant, "Ганна", "Бойко", "+380671110000", "hanna@example.test");
        await EraseClientAsync(tenant, clientId);
        var orderId = await AnOrderExistsAsync(tenant, clientId);

        await using var services = BuildServices();
        var hostPayments = new HostPaymentClient(services.GetRequiredService<IServiceScopeFactory>());

        var contact = await hostPayments.GetOrderContactAsync(tenant.Value, orderId.Value, PlatformActorId.New(), CancellationToken.None);

        Assert.Null(contact);
        Assert.Empty(await ReadDisclosuresAsync(tenant));
    }

    [Fact]
    public async Task GetOrderContactAsync_ForAnOrderOfAnotherTenant_ReturnsNull_AndRecordsNoDisclosure()
    {
        var owner = TenantId.New();
        var other = TenantId.New();
        var clientId = await AClientExistsAsync(owner, "Олена", "Шевченко", "+380671119999", "olena@example.test");
        var orderId = await AnOrderExistsAsync(owner, clientId);

        await using var services = BuildServices();
        var hostPayments = new HostPaymentClient(services.GetRequiredService<IServiceScopeFactory>());

        var contact = await hostPayments.GetOrderContactAsync(other.Value, orderId.Value, PlatformActorId.New(), CancellationToken.None);

        Assert.Null(contact);
        Assert.Empty(await ReadDisclosuresAsync(other));
        Assert.Empty(await ReadDisclosuresAsync(owner));
    }

    private async Task<OrderId> AnOrderExistsAsync(TenantId tenant, FlowOS.Modules.CRM.Domain.ValueObjects.ClientId clientId)
    {
        await using var db = new PaymentsDbContext(_world.OptionsFor<PaymentsDbContext>());
        var orders = new OrderRepository(db);

        var order = Order.Create(
            tenant, ConnectionOwner.Studio(tenant), PaymentClientId.ForCrmClient(clientId.Value),
            $"booking-{Guid.NewGuid():N}", 30000, "Vinyasa drop-in", _world.Clock.Now);
        await orders.AddAsync(order, CancellationToken.None);
        await orders.SaveChangesAsync(CancellationToken.None);

        return order.Id;
    }

    private async Task<FlowOS.Modules.CRM.Domain.ValueObjects.ClientId> AClientExistsAsync(
        TenantId tenant, string firstName, string lastName, string phone, string email)
    {
        await using var db = new CrmDbContext(_world.OptionsFor<CrmDbContext>());
        var clients = new ClientRepository(db);

        var client = Client.Create(tenant, firstName, lastName, email, phone, gdprConsentGiven: true);
        await clients.AddAsync(client, CancellationToken.None);
        await clients.SaveChangesAsync(CancellationToken.None);

        return client.Id;
    }

    private async Task EraseClientAsync(TenantId tenant, FlowOS.Modules.CRM.Domain.ValueObjects.ClientId clientId)
    {
        await using var db = new CrmDbContext(_world.OptionsFor<CrmDbContext>());
        var clients = new ClientRepository(db);
        var client = await clients.FindAsync(clientId, tenant, CancellationToken.None) ?? throw new InvalidOperationException("client missing");

        client.Erase(_world.Clock.Now);
        await clients.SaveChangesAsync(CancellationToken.None);
    }

    private async Task<PaymentId> APendingPaymentExistsAsync(TenantId tenant, FlowOS.Modules.CRM.Domain.ValueObjects.ClientId clientId)
    {
        await using var db = new PaymentsDbContext(_world.OptionsFor<PaymentsDbContext>());
        var payments = new PaymentRepository(db);

        var payment = Payment.Create(
            tenant, OrderId.New(), PaymentClientId.ForCrmClient(clientId.Value),
            $"order-{Guid.NewGuid():N}", 25000, "Vinyasa drop-in");
        await payments.AddAsync(payment, CancellationToken.None);
        await payments.SaveChangesAsync(CancellationToken.None);

        return payment.Id;
    }

    // Filtered by tenant — ScenarioWorld's database is shared across every test in this collection
    // (one Postgres per collection, not per test), so an unfiltered read would see other tests' rows too.
    private async Task<List<FlowOS.Modules.Compliance.Domain.Aggregates.ContactDisclosure>> ReadDisclosuresAsync(TenantId tenant)
    {
        await using var db = new ComplianceDbContext(_world.OptionsFor<ComplianceDbContext>());
        return await db.ContactDisclosures.AsNoTracking().Where(d => d.TenantId == tenant).ToListAsync();
    }
}
