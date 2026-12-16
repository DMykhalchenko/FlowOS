// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.Gamification.Infrastructure.Persistence;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Modules.Telegram.Application.Ports;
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
/// #12059 — the four doors that wrote an ordinary booking for a newcomer: the Telegram bot, <c>POST /public/{tenantSlug}/book/{slotId}</c>,
/// the host's add (<c>IBookingAdminClient.CreateBookingAsync</c>, owner 03.12) and <c>POST /bookings</c>. On the real graph and a real
/// database, at a studio whose first class costs 300 ₴ and a class of 500 ₴: each door books a newcomer as the discounted first class, and
/// the ORDER the outbox writes for it is 300 ₴ — the figure the checkout charges and the roster compares the desk's money against.
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(ScenarioCollection.Name)]
public sealed class FirstClassOnEveryDoorTests : IDisposable
{
    private const long ClassPrice = 50_000;
    private const long FirstClassPrice = 30_000;

    private readonly ScenarioWorld _world;
    private readonly WidgetBookingWebFactory _factory;

    public FirstClassOnEveryDoorTests(ScenarioWorld world)
    {
        _world = world;
        _factory = new WidgetBookingWebFactory(world.ConnectionString);
    }

    public void Dispose() => _factory.Dispose();

    private sealed record Studio(TenantId Tenant, string Slug, Guid SlotId, Guid SecondSlotId, Guid ClientId);

    // A studio's own weekly class and a second one in the same discipline, the studio's discounted first class, and one client it already has.
    private async Task<Studio> SeedAsync()
    {
        // A studio booking awards points, in a schema the shared world does not stand up.
        await using (var gamification = new GamificationDbContext(
                         new DbContextOptionsBuilder<GamificationDbContext>()
                             .UseNpgsql(_world.ConnectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")).Options))
            await gamification.Database.MigrateAsync();

        using var scope = _factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var slug = "f" + Guid.NewGuid().ToString("N")[..12];
        var tenant = Tenant.Create(TenantId.New(), "First class", slug);
        var tenants = services.GetRequiredService<ITenantRepository>();
        await tenants.AddAsync(tenant, CancellationToken.None);
        await tenants.SaveChangesAsync(CancellationToken.None);

        var policies = services.GetRequiredService<ITenantTrialPolicyRepository>();
        await policies.AddAsync(
            TenantTrialPolicy.Create(tenant.Id, enabled: true, TrialPricingMode.Discounted, FirstClassPrice, new DateTimeOffset(2026, 12, 3, 9, 0, 0, TimeSpan.Zero)),
            CancellationToken.None);
        await policies.SaveChangesAsync(CancellationToken.None);

        var scheduling = services.GetRequiredService<SchedulingDbContext>();
        var hall = Hall.Create(tenant.Id, "Hall", capacity: 12);
        scheduling.Halls.Add(hall);
        await scheduling.SaveChangesAsync();

        var discipline = services.GetRequiredService<IDisciplineTaxonomyReader>().GetAll()[0].Name;
        var first = new DateTimeOffset(2099, 1, 7, 10, 0, 0, TimeSpan.Zero);
        var slots = new[] { first, first.AddDays(7) }.Select(start =>
        {
            var slot = ScheduleSlot.Create(
                tenant.Id, "Hatha", new TimeRange(start, start.AddHours(1)), 12, discipline, hall.Id, priceKopecks: ClassPrice);
            slot.OpenBooking();
            return slot;
        }).ToList();
        scheduling.ScheduleSlots.AddRange(slots);
        await scheduling.SaveChangesAsync();

        var crm = services.GetRequiredService<CrmDbContext>();
        var client = Client.Create(tenant.Id, "Анна", "Коваль", gdprConsentGiven: true);
        crm.Clients.Add(client);
        await crm.SaveChangesAsync();

        return new Studio(tenant.Id, slug, slots[0].Id.Value, slots[1].Id.Value, client.Id.Value);
    }

    private async Task<Booking> TheBookingOnAsync(Guid slotId)
    {
        using var scope = _factory.Services.CreateScope();
        var id = new SlotId(slotId);
        return Assert.Single(await scope.ServiceProvider.GetRequiredService<BookingDbContext>().Bookings.AsNoTracking()
            .Where(b => b.SlotId == id).ToListAsync());
    }

    // The order is written by the outbox (OrderOnBookingConfirmedHandler); the host's own drain worker may hold the batch, so drain and wait for it.
    private async Task<long> OrderDueAsync(TenantId tenant, Guid bookingId)
    {
        for (var i = 0; i < 60; i++)
        {
            await using var scope = _factory.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<FlowOS.BuildingBlocks.Infrastructure.Outbox.OutboxDrainer>().DrainAsync(100, CancellationToken.None);
            var order = await scope.ServiceProvider.GetRequiredService<IOrderRepository>()
                .FindBySubjectRefAsync(tenant, $"booking-{bookingId}", CancellationToken.None);
            if (order is not null)
                return order.AmountDueKopecks;
            await Task.Delay(500);
        }

        throw new Xunit.Sdk.XunitException($"No order was written for booking {bookingId}.");
    }

    private async Task AssertTheDiscountedFirstClassAsync(Studio studio, Guid slotId)
    {
        var booking = await TheBookingOnAsync(slotId);
        Assert.True(booking.IsTrial);
        Assert.True(booking.IsDiscountedTrial);
        Assert.Equal(FirstClassPrice, await OrderDueAsync(studio.Tenant, booking.Id.Value));
    }

    [Fact]
    public async Task TheStudiosAddDoor_BooksANewcomerAtTheFirstClassPrice_AndTheirNextClassAtTheClassPrice()
    {
        var studio = await SeedAsync();
        using var scope = _factory.Services.CreateScope();
        var door = scope.ServiceProvider.GetRequiredService<IBookingAdminClient>();

        await door.CreateBookingAsync(studio.Tenant, studio.ClientId, studio.SlotId, 12, CancellationToken.None);
        await AssertTheDiscountedFirstClassAsync(studio, studio.SlotId);

        // The live first-class booking holds the right (DEC-423), so the second class in the discipline is an ordinary one.
        await door.CreateBookingAsync(studio.Tenant, studio.ClientId, studio.SecondSlotId, 12, CancellationToken.None);
        var second = await TheBookingOnAsync(studio.SecondSlotId);
        Assert.False(second.IsTrial);
        Assert.Equal(ClassPrice, await OrderDueAsync(studio.Tenant, second.Id.Value));
    }

    [Fact]
    public async Task ThePostBookingsDoor_BooksANewcomerAtTheFirstClassPrice()
    {
        var studio = await SeedAsync();
        using var app = WithScheme<StaffAuthHandler>(StaffAuthHandler.SchemeName);
        using var http = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        http.DefaultRequestHeaders.Add(StaffAuthHandler.TenantHeader, studio.Tenant.Value.ToString());

        var response = await http.PostAsJsonAsync("/bookings", new { studio.ClientId, studio.SlotId, SlotCapacity = 12 });

        Assert.True(response.StatusCode == HttpStatusCode.Created, $"{response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        await AssertTheDiscountedFirstClassAsync(studio, studio.SlotId);
    }

    [Fact]
    public async Task ThePublicBookDoor_BooksANewcomerAtTheFirstClassPrice()
    {
        var studio = await SeedAsync();
        // #12166 — the door reads the booker's ACCOUNT (ILinkedClientCommandLookup), not the claims, so the booker is a real account.
        var booker = FlowOSUser.CreateEmailKeyedUser($"visitor-{Guid.NewGuid():N}@example.com");
        using (var seed = _factory.Services.CreateScope())
        {
            var created = await seed.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<FlowOSUser>>().CreateAsync(booker);
            Assert.True(created.Succeeded, string.Join("|", created.Errors.Select(e => e.Description)));
        }

        using var app = WithScheme<BookerAuthHandler>(BookerAuthHandler.SchemeName);
        using var http = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        http.DefaultRequestHeaders.Add(BookerAuthHandler.ActorHeader, booker.Id.ToString());
        http.DefaultRequestHeaders.Add("CF-Connecting-IP", "198.51.100.73");

        var response = await http.PostAsync($"/public/{studio.Slug}/book/{studio.SlotId}", content: null);

        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        await AssertTheDiscountedFirstClassAsync(studio, studio.SlotId);
    }

    [Fact]
    public async Task TheTelegramBot_BooksANewcomerAtTheFirstClassPrice()
    {
        var studio = await SeedAsync();
        var actor = PlatformActorId.New();
        using (var seed = _factory.Services.CreateScope())
        {
            var crm = seed.ServiceProvider.GetRequiredService<CrmDbContext>();
            crm.Clients.Add(Client.CreateLinked(studio.Tenant, actor, "bot@example.com"));
            await crm.SaveChangesAsync();
        }

        using var scope = _factory.Services.CreateScope();
        var result = await scope.ServiceProvider.GetRequiredService<ITelegramBookingPort>()
            .RequestBookingAsync(studio.Tenant, actor, studio.SlotId, CancellationToken.None);

        Assert.Equal(TelegramBookingOutcome.Confirmed, result.Outcome);
        await AssertTheDiscountedFirstClassAsync(studio, studio.SlotId);
    }

    private WebApplicationFactory<Program> WithScheme<THandler>(string scheme) where THandler : AuthenticationHandler<AuthenticationSchemeOptions>
        => _factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
        {
            services.AddAuthentication(scheme).AddScheme<AuthenticationSchemeOptions, THandler>(scheme, _ => { });
            services.PostConfigure<AuthenticationOptions>(o =>
            {
                o.DefaultAuthenticateScheme = scheme;
                o.DefaultChallengeScheme = scheme;
                o.DefaultScheme = scheme;
            });
        }));

    // Signs the request in as a Host of the tenant named in a header: what the StudioStaff group asks for.
    private sealed class StaffAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "FirstClassStaff";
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

    // Signs the request in as the actor named in a header, with an email, so the door under test sees an ordinary signed-in visitor.
    private sealed class BookerAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "FirstClassBooker";
        public const string ActorHeader = "X-Test-Actor";

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            if (!Request.Headers.TryGetValue(ActorHeader, out var actor))
                return Task.FromResult(AuthenticateResult.NoResult());

            var identity = new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, actor.ToString()), new Claim("platform_actor_id", actor.ToString()), new Claim(ClaimTypes.Email, "visitor@example.com")],
                SchemeName);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
        }
    }
}
