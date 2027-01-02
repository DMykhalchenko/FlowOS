using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using FlowOS.Web.Adapters;
using FlowOS.Web.Booking;
using FlowOS.Web.CRM;
using FlowOS.Web.Scheduling;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #12392 — nothing retries a draw, so one that the database refuses must not take the rest of the class with it. Proved on a real
// DbContext: the failure is a trigger, and what is read back is what PostgreSQL holds.
[Trait("Category", "RequiresContainer")]
public sealed class SealedVisitDrawIsolationTests : IAsyncLifetime
{
    private static readonly DateTimeOffset ClassEndedAt = new(2026, 10, 20, 18, 0, 0, TimeSpan.Zero);

    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _databaseName = "flowos_sealed_draw_test_" + Guid.NewGuid().ToString("N");
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseAsync(_databaseName);
        _connectionString = _postgres.GetConnectionString(_databaseName);
        await using var context = NewContext();
        await context.Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync() => await _postgres.DisposeAsync();

    private MembershipsDbContext NewContext()
        => new(new DbContextOptionsBuilder<MembershipsDbContext>().UseNpgsql(_connectionString).Options);

    private static Membership AMembership(TenantId tenant)
        => Membership.Create(tenant, MembershipClientId.New(), "Monthly", 3, ClassEndedAt.AddDays(-10), ClassEndedAt.AddDays(20));

    [Fact]
    public async Task ADrawTheDatabaseRefuses_LeavesTheNextStudentsVisitDrawn()
    {
        var tenant = TenantId.New();
        var refused = AMembership(tenant);
        var good = AMembership(tenant);
        await using (var context = NewContext())
        {
            context.Memberships.AddRange(refused, good);
            await context.SaveChangesAsync();
            // DDL takes no parameters; the only value put in is this test's own Guid.
            var trigger = (
                "CREATE FUNCTION memberships.refuse_draw() RETURNS trigger LANGUAGE plpgsql AS "
                + "$$ BEGIN IF NEW.membership_id = 'REFUSED' THEN RAISE EXCEPTION 'refused by the test'; END IF; RETURN NEW; END $$; "
                + "CREATE TRIGGER refuse_draw BEFORE INSERT ON memberships.membership_consumed_visits "
                + "FOR EACH ROW EXECUTE FUNCTION memberships.refuse_draw();")
                .Replace("REFUSED", refused.Id.Value.ToString(), StringComparison.Ordinal);
            await context.Database.ExecuteSqlRawAsync(trigger);
        }

        var bookings = Substitute.For<IBookingAdminClient>();
        bookings.GetSlotBookingsAsync(tenant, Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns([]);
        var services = new ServiceCollection();
        services.AddSingleton(bookings);
        services.AddSingleton(Substitute.For<ICrmAdminClient>());
        services.AddSingleton(new StudioTime(new ConfigurationBuilder().Build()));
        services.AddDbContext<MembershipsDbContext>(o => o.UseNpgsql(_connectionString));
        services.AddScoped<IMembershipRepository, MembershipRepository>();
        services.AddScoped<ConsumeVisitHandler>();
        services.AddScoped<IMembershipConsumePort, MembershipConsumeAdapter>();
        await using var provider = services.BuildServiceProvider();
        var port = new SealedVisitConsumptionAdapter(
            provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<SealedVisitConsumptionAdapter>.Instance, TimeProvider.System,
            new TeacherVisitRedemption(
                provider.GetRequiredService<IServiceScopeFactory>(), Substitute.For<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(),
                new StudioTime(new ConfigurationBuilder().Build()), NullLogger<TeacherVisitRedemption>.Instance, TimeProvider.System));

        var failed = await port.ConsumeAsync(tenant, Guid.NewGuid(), ClassEndedAt,
            [
                new SealedPresence(Guid.NewGuid(), TrustSubjectRef.From(new(Guid.NewGuid())), refused.Id.Value),
                new SealedPresence(Guid.NewGuid(), TrustSubjectRef.From(new(Guid.NewGuid())), good.Id.Value),
            ],
            CancellationToken.None);

        Assert.Equal(refused.Id.Value, Assert.Single(failed).MembershipId);
        await using var read = NewContext();
        Assert.Equal(2, (await read.Memberships.SingleAsync(m => m.Id == good.Id)).RemainingVisits);
        Assert.Equal(3, (await read.Memberships.SingleAsync(m => m.Id == refused.Id)).RemainingVisits);
    }
}
