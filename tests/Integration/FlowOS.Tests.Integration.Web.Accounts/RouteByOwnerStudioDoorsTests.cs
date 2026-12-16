// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.Gamification.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using FlowOS.Web.Booking;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;
using SlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #11776, DEC-276 — the two STUDIO doors to a studio-client booking (POST /bookings and the admin client behind «+ Додати») on a
/// practitioner's class in a studio's hall, on the real graph and a real database: closed while Release.Booking.RouteByOwner is on,
/// open «as before» while it is off.
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(ScenarioCollection.Name)]
public sealed class RouteByOwnerStudioDoorsTests
{
    private readonly ScenarioWorld _world;

    public RouteByOwnerStudioDoorsTests(ScenarioWorld world) => _world = world;

    private sealed record Seeded(TenantId Tenant, Guid SlotId, Guid ClientId);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ThePostBookingsDoor_FollowsTheFlag(bool routeByOwner)
    {
        using var factory = new WidgetBookingWebFactory(_world.ConnectionString, routeByOwner);
        var seeded = await SeedAsync(factory);
        using var app = factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
        {
            services.AddAuthentication(StaffAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, StaffAuthHandler>(StaffAuthHandler.SchemeName, _ => { });
            services.PostConfigure<AuthenticationOptions>(o =>
            {
                o.DefaultAuthenticateScheme = StaffAuthHandler.SchemeName;
                o.DefaultChallengeScheme = StaffAuthHandler.SchemeName;
                o.DefaultScheme = StaffAuthHandler.SchemeName;
            });
        }));
        using var http = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        http.DefaultRequestHeaders.Add(StaffAuthHandler.TenantHeader, seeded.Tenant.Value.ToString());

        var response = await http.PostAsJsonAsync("/bookings", new { seeded.ClientId, seeded.SlotId, SlotCapacity = 12 });

        var body = await response.Content.ReadAsStringAsync();
        if (routeByOwner)
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains("booking.slot_not_found", body, StringComparison.Ordinal);
            Assert.Empty(await BookingsOfAsync(factory, seeded));
        }
        else
        {
            Assert.True(response.StatusCode == HttpStatusCode.Created, $"{response.StatusCode}: {body}");
            Assert.Equal(seeded.ClientId, Assert.Single(await BookingsOfAsync(factory, seeded)).SubjectId);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheStudiosAddDoor_FollowsTheFlag(bool routeByOwner)
    {
        using var factory = new WidgetBookingWebFactory(_world.ConnectionString, routeByOwner);
        var seeded = await SeedAsync(factory);
        using var scope = factory.Services.CreateScope();
        var door = scope.ServiceProvider.GetRequiredService<IBookingAdminClient>();

        var add = () => door.CreateBookingAsync(seeded.Tenant, seeded.ClientId, seeded.SlotId, 12, CancellationToken.None);

        if (routeByOwner)
        {
            Assert.Equal("booking.slot_not_found", (await Assert.ThrowsAsync<InvalidOperationException>(add)).Message);
            Assert.Empty(await BookingsOfAsync(factory, seeded));
        }
        else
        {
            await add();
            Assert.Equal(seeded.ClientId, Assert.Single(await BookingsOfAsync(factory, seeded)).SubjectId);
        }
    }

    // #11777 — the studio's QUEUE doors close with the booking doors: POST /bookings/waitlist and the admin waitlist client. SlotCapacity 0 puts the class at capacity, which joining a waitlist asks for.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ThePostWaitlistDoor_FollowsTheFlag(bool routeByOwner)
    {
        using var factory = new WidgetBookingWebFactory(_world.ConnectionString, routeByOwner);
        var seeded = await SeedAsync(factory);
        using var app = factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
        {
            services.AddAuthentication(StaffAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, StaffAuthHandler>(StaffAuthHandler.SchemeName, _ => { });
            services.PostConfigure<AuthenticationOptions>(o =>
            {
                o.DefaultAuthenticateScheme = StaffAuthHandler.SchemeName;
                o.DefaultChallengeScheme = StaffAuthHandler.SchemeName;
                o.DefaultScheme = StaffAuthHandler.SchemeName;
            });
        }));
        using var http = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        http.DefaultRequestHeaders.Add(StaffAuthHandler.TenantHeader, seeded.Tenant.Value.ToString());

        var response = await http.PostAsJsonAsync("/bookings/waitlist", new { seeded.ClientId, seeded.SlotId, SlotCapacity = 0 });

        var body = await response.Content.ReadAsStringAsync();
        if (routeByOwner)
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains("booking.slot_not_found", body, StringComparison.Ordinal);
            Assert.Empty(await WaitlistOfAsync(factory, seeded));
        }
        else
        {
            Assert.True(response.StatusCode == HttpStatusCode.Created, $"{response.StatusCode}: {body}");
            Assert.Single(await WaitlistOfAsync(factory, seeded));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheStudiosWaitlistDoor_FollowsTheFlag(bool routeByOwner)
    {
        using var factory = new WidgetBookingWebFactory(_world.ConnectionString, routeByOwner);
        var seeded = await SeedAsync(factory);
        using var scope = factory.Services.CreateScope();
        var door = scope.ServiceProvider.GetRequiredService<IWaitlistClient>();

        var join = () => door.JoinAsync(seeded.Tenant, new FlowOS.Modules.Booking.Domain.ValueObjects.ClientId(seeded.ClientId), new SlotId(seeded.SlotId), 0, CancellationToken.None);

        if (routeByOwner)
        {
            Assert.Equal("booking.slot_not_found", (await Assert.ThrowsAsync<InvalidOperationException>(join)).Message);
            Assert.Empty(await WaitlistOfAsync(factory, seeded));
        }
        else
        {
            await join();
            Assert.Single(await WaitlistOfAsync(factory, seeded));
        }
    }

    // The slot is owned by a practitioner (DEC-094) and held in this studio's hall (DEC-109); the studio already has the client it names.
    private async Task<Seeded> SeedAsync(WidgetBookingWebFactory factory)
    {
        // A studio booking awards points, in a schema the shared world does not stand up.
        await using (var gamification = new GamificationDbContext(
                         new DbContextOptionsBuilder<GamificationDbContext>()
                             .UseNpgsql(_world.ConnectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")).Options))
            await gamification.Database.MigrateAsync();

        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var tenant = Tenant.Create(TenantId.New(), "Rented hall", "d" + Guid.NewGuid().ToString("N")[..12]);
        var tenants = services.GetRequiredService<ITenantRepository>();
        await tenants.AddAsync(tenant, CancellationToken.None);
        await tenants.SaveChangesAsync(CancellationToken.None);

        var scheduling = services.GetRequiredService<SchedulingDbContext>();
        var hall = Hall.Create(tenant.Id, "Hall", capacity: 12);
        scheduling.Halls.Add(hall);
        await scheduling.SaveChangesAsync();

        var discipline = services.GetRequiredService<IDisciplineTaxonomyReader>().GetAll()[0].Name;
        var start = new DateTimeOffset(2099, 1, 7, 10, 0, 0, TimeSpan.Zero);
        var slot = ScheduleSlot.Create(
            tenant.Id, "Hatha", new TimeRange(start, start.AddHours(1)), 12, discipline, hall.Id,
            priceKopecks: 35000, ownedBy: SlotOwner.Practitioner(PlatformActorId.New()));
        slot.OpenBooking();
        scheduling.ScheduleSlots.Add(slot);
        await scheduling.SaveChangesAsync();

        var crm = services.GetRequiredService<CrmDbContext>();
        var client = Client.Create(tenant.Id, "Анна", "Коваль", gdprConsentGiven: true);
        crm.Clients.Add(client);
        await crm.SaveChangesAsync();

        return new Seeded(tenant.Id, slot.Id.Value, client.Id.Value);
    }

    private static async Task<IReadOnlyList<Booking>> BookingsOfAsync(WidgetBookingWebFactory factory, Seeded seeded)
    {
        using var scope = factory.Services.CreateScope();
        var slotId = new SlotId(seeded.SlotId);
        return await scope.ServiceProvider.GetRequiredService<BookingDbContext>().Bookings.AsNoTracking()
            .Where(b => b.SlotId == slotId).ToListAsync();
    }

    private static async Task<IReadOnlyList<WaitlistEntry>> WaitlistOfAsync(WidgetBookingWebFactory factory, Seeded seeded)
    {
        using var scope = factory.Services.CreateScope();
        var slotId = new SlotId(seeded.SlotId);
        return await scope.ServiceProvider.GetRequiredService<BookingDbContext>().WaitlistEntries.AsNoTracking()
            .Where(e => e.SlotId == slotId).ToListAsync();
    }

    // Signs the request in as a Host of the tenant named in a header: what the StudioStaff group asks for.
    private sealed class StaffAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "RouteByOwnerStaff";
        public const string TenantHeader = "X-Test-Tenant";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue(TenantHeader, out var tenant))
                return Task.FromResult(AuthenticateResult.NoResult());

            var actor = Guid.NewGuid().ToString();
            var identity = new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, actor), new Claim("platform_actor_id", actor), new Claim("tenant_id", tenant.ToString()), new Claim(ClaimTypes.Role, FlowOSRoles.Host)],
                SchemeName);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
        }
    }
}
