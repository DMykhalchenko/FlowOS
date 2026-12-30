using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// #7311 slice 2b — what each of a SET of payments was paid FOR, in one read across tenants, against the real server: the last element of the
// order's subject refs (the booking it covers NOW), read through the shadow-named primitive collection the way OrderRepository reads it. A fake
// cannot say whether that translates to SQL — this runs the actual query, with a rescheduled order so «last» and «first» differ.
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class PaymentOrderSubjectLookupTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"pay_order_subject_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new PaymentsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>().UseNpgsql(_connectionString).Options;

    private async Task<Payment> PaidAsync(TenantId tenant, string subjectRef)
    {
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        await using var ctx = new PaymentsDbContext(Options());
        var order = Order.Create(tenant, ConnectionOwner.Studio(tenant), client, subjectRef, 30000, "Хатха-йога", DateTimeOffset.UtcNow);
        ctx.Orders.Add(order);
        var payment = Payment.Create(tenant, order.Id, client, subjectRef, 30000, "Хатха-йога");
        payment.MarkCompleted("{}", DateTimeOffset.UtcNow);
        ctx.Payments.Add(payment);
        await ctx.SaveChangesAsync();
        return payment;
    }

    [Fact]
    public async Task PaymentsOfTwoStudios_AnswerTogether_WithTheCurrentSubject_AndAnUnknownIdIsAbsent()
    {
        const string first = "booking-11111111-1111-1111-1111-111111111111";
        const string rescheduledTo = "booking-22222222-2222-2222-2222-222222222222";
        const string other = "booking-33333333-3333-3333-3333-333333333333";
        var tenantA = TenantId.New();
        var tenantB = TenantId.New();
        var rescheduled = await PaidAsync(tenantA, first);
        var plain = await PaidAsync(tenantB, other);
        var unknown = new PaymentId(Guid.NewGuid());

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            await new RepointOrderSubjectHandler(new OrderRepository(ctx), new PaymentRepository(ctx), new DiscountCouponRepository(ctx))
                .HandleAsync(new RepointOrderSubjectCommand(tenantA, first, rescheduledTo, 30000, "Хатха-йога"), CancellationToken.None);
        }

        await using var read = new PaymentsDbContext(Options());
        var refs = await new PaymentOrderSubjectLookup(read).GetCurrentSubjectRefsAsync([rescheduled.Id, plain.Id, unknown], CancellationToken.None);

        Assert.Equal(2, refs.Count);
        Assert.Equal(rescheduledTo, refs[rescheduled.Id]);
        Assert.Equal(other, refs[plain.Id]);
        Assert.False(refs.ContainsKey(unknown));
    }

    [Fact]
    public async Task NoIds_IsAnEmptyAnswer()
    {
        await using var read = new PaymentsDbContext(Options());

        Assert.Empty(await new PaymentOrderSubjectLookup(read).GetCurrentSubjectRefsAsync([], CancellationToken.None));
    }
}
