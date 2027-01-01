// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.Integrations.Application.AdsConversions;
using FlowOS.Modules.Integrations.Domain.AdsConversions;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using FlowOS.Web.Embed;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;
using SlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #7480, DEC-276 items 2–4 — the three public doors, on the real graph and a real database, with Release.Booking.RouteByOwner on: a
/// practitioner's class in a studio's hall is booked as the visitor's own actor under the hall's tenant, and the studio gets NO CRM client.
/// Each test reads the rows back — a returned «booked» is only a claim until the booking row is there and the client table is still empty.
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(ScenarioCollection.Name)]
public sealed class RouteByOwnerPublicDoorsTests : IDisposable
{
    private static int _phoneSeed = 7480000;

    private readonly WidgetBookingWebFactory _factory;

    private readonly ScenarioWorld _world;

    public RouteByOwnerPublicDoorsTests(ScenarioWorld world)
    {
        _world = world;
        _factory = new WidgetBookingWebFactory(world.ConnectionString, routeByOwner: true);
    }

    public void Dispose() => _factory.Dispose();

    private static string NewPhone() => $"+38067{Interlocked.Increment(ref _phoneSeed):D7}";

    private sealed record Hall(TenantId Tenant, string Slug, Guid SlotId, PlatformActorId Practitioner);

    // The slot is owned by a practitioner (DEC-094) and held in this studio's hall — the owner and the place are independent (DEC-109).
    private async Task<Hall> SeedPractitionersClassInAHallAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var slug = "r" + Guid.NewGuid().ToString("N")[..12];
        var tenant = Tenant.Create(TenantId.New(), "Rented hall", slug);
        var tenants = services.GetRequiredService<ITenantRepository>();
        await tenants.AddAsync(tenant, CancellationToken.None);
        await tenants.SaveChangesAsync(CancellationToken.None);

        var scheduling = services.GetRequiredService<SchedulingDbContext>();
        var hall = FlowOS.Modules.Scheduling.Domain.Entities.Hall.Create(tenant.Id, "Hall", capacity: 12);
        scheduling.Halls.Add(hall);
        await scheduling.SaveChangesAsync();

        var practitioner = PlatformActorId.New();
        var discipline = services.GetRequiredService<IDisciplineTaxonomyReader>().GetAll()[0].Name;
        var start = new DateTimeOffset(2099, 1, 7, 10, 0, 0, TimeSpan.Zero);
        var slot = ScheduleSlot.Create(
            tenant.Id, "Hatha", new TimeRange(start, start.AddHours(1)), 12, discipline, hall.Id,
            priceKopecks: 35000, ownedBy: SlotOwner.Practitioner(practitioner));
        slot.OpenBooking();
        scheduling.ScheduleSlots.Add(slot);
        await scheduling.SaveChangesAsync();
        return new Hall(tenant.Id, slug, slot.Id.Value, practitioner);
    }

    private async Task<IReadOnlyList<Booking>> BookingsOfAsync(Hall hall)
    {
        using var scope = _factory.Services.CreateScope();
        var slotId = new SlotId(hall.SlotId);
        return await scope.ServiceProvider.GetRequiredService<BookingDbContext>().Bookings.AsNoTracking()
            .Where(b => b.SlotId == slotId).ToListAsync();
    }

    private async Task<int> StudioClientsAsync(Hall hall)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<CrmDbContext>().Clients.AsNoTracking().CountAsync(c => c.TenantId == hall.Tenant);
    }

    private async Task AssertBookedAsTheActorAsync(Hall hall, Guid actor)
    {
        var booking = Assert.Single(await BookingsOfAsync(hall));
        Assert.Equal(BookingSubjectKind.PlatformActor, booking.SubjectKind);
        Assert.Equal(actor, booking.SubjectId);
        Assert.Equal(hall.Tenant, booking.TenantIdOrNull);
        Assert.Equal(0, await StudioClientsAsync(hall));
    }

    [Fact]
    public async Task TheWidget_HandsAPractitionersHallClassToTheBookingPage_AndMintsNoStudioClient()
    {
        var hall = await SeedPractitionersClassInAHallAsync();
        var phone = NewPhone();
        var client = _factory.Services.GetRequiredService<IWidgetBookingClient>();

        Assert.Equal(WidgetPhoneStep.NeedName, (await client.SubmitPhoneAsync(phone, "198.51.100.71", CancellationToken.None)).Step);
        Assert.Equal(WidgetPhoneStep.CodeSent, (await client.SendCodeAsync(phone, "Olha Koval", CancellationToken.None)).Step);
        var verified = await client.VerifyAsync(phone, CodeSentTo(phone), CancellationToken.None);
        Assert.NotNull(verified.Proof);

        var result = await client.BookAsync(hall.Slug, hall.SlotId, verified.Proof, "Olha Koval", attribution: null, news: null, CancellationToken.None);

        Assert.False(result.Booked);
        Assert.Equal(WidgetBookingClient.HandOffRequired, result.Refusal);
        Assert.Empty(await BookingsOfAsync(hall));
        Assert.Equal(0, await StudioClientsAsync(hall));
    }

    [Fact]
    public async Task ThePublicBookDoor_BooksASignedInVisitorAsTheirActor_AndMintsNoStudioClient()
    {
        var hall = await SeedPractitionersClassInAHallAsync();
        var visitor = Guid.NewGuid();
        using var app = _factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
        {
            services.AddAuthentication(BookerAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, BookerAuthHandler>(BookerAuthHandler.SchemeName, _ => { });
            services.PostConfigure<AuthenticationOptions>(o =>
            {
                o.DefaultAuthenticateScheme = BookerAuthHandler.SchemeName;
                o.DefaultChallengeScheme = BookerAuthHandler.SchemeName;
                o.DefaultScheme = BookerAuthHandler.SchemeName;
            });
        }));
        using var http = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        http.DefaultRequestHeaders.Add(BookerAuthHandler.ActorHeader, visitor.ToString());
        http.DefaultRequestHeaders.Add("CF-Connecting-IP", "198.51.100.72");

        var response = await http.PostAsync($"/public/{hall.Slug}/book/{hall.SlotId}", content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await AssertBookedAsTheActorAsync(hall, visitor);
    }

    [Fact]
    public async Task TheGuestRegisterDoor_CreatesTheAccountThenBooksItAsTheActor_AndMintsNoStudioClient()
    {
        // The account a guest gets is a student: the door provisions a StudentProfile, whose schema the shared world does not stand up.
        await using (var relationships = new FlowOS.Modules.Relationships.Infrastructure.Persistence.RelationshipsDbContext(
                         new DbContextOptionsBuilder<FlowOS.Modules.Relationships.Infrastructure.Persistence.RelationshipsDbContext>()
                             .UseNpgsql(_world.ConnectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")).Options))
            await relationships.Database.MigrateAsync();

        var hall = await SeedPractitionersClassInAHallAsync();
        var phone = NewPhone();
        // The door signs the new account in, and the app's own key ring lives under /var/flowos, which a test process cannot write.
        var keyDir = Path.Combine(Path.GetTempPath(), "flowos-route-by-owner-tests", Guid.NewGuid().ToString("N"));
        // #13976 — the visitor of an ad: this door has no circuit, so the click comes with the form and the key with the cookie.
        var visitor = Guid.NewGuid();
        var now = _factory.Services.GetRequiredService<TimeProvider>().GetUtcNow();
        var connection = TeacherAdsConversionConnection.For(hall.Practitioner);
        connection.Connect(MetaDatasetId.Parse("123456789012345"), "cipher", AcceptedProcessingTerms.Accept(AdsConversionTerms.CurrentVersion, hall.Practitioner.Value, now), now);
        var connections = Substitute.For<IAdsConversionConnectionRepository>();
        connections.FindForTeacherAsync(hall.Practitioner, Arg.Any<CancellationToken>()).Returns(connection);
        var permissions = Substitute.For<IAdClickPermissionRepository>();
        permissions.FindAsync(new AdsRecipient.Teacher(hall.Practitioner), visitor, Arg.Any<CancellationToken>()).Returns(TeacherAdClickPermission.Of(hall.Practitioner, visitor));
        var conversions = Substitute.For<IPendingAdsConversionRepository>();
        conversions.ListAsync(Arg.Any<CancellationToken>()).Returns([]);
        using var app = _factory.WithWebHostBuilder(b =>
        {
            b.UseSetting("Release:Integrations:AdsConversions", "true");
            b.ConfigureTestServices(services =>
            {
                services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(keyDir)).SetApplicationName("FlowOS");
                services.AddSingleton(permissions).AddSingleton(conversions).AddSingleton(connections);
            });
        });
        using var http = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false });
        http.DefaultRequestHeaders.Add("Cookie", $"flowos_ad_visitor={visitor}");
        http.DefaultRequestHeaders.Add("CF-Connecting-IP", "198.51.100.73");
        http.DefaultRequestHeaders.Add("CF-IPCountry", "UA");

        var send = await http.PostAsJsonAsync("/public/book/phone-otp/send", new { PhoneNumber = phone });
        Assert.Equal(HttpStatusCode.OK, send.StatusCode);
        var fields = new Dictionary<string, string>
        {
            ["Slug"] = hall.Slug,
            ["SlotId"] = hall.SlotId.ToString(),
            ["PhoneNumber"] = phone,
            ["FullName"] = "Olha Koval",
            ["Email"] = string.Empty,
            ["Code"] = CodeSentTo(phone),
            ["PaymentWay"] = string.Empty,
            ["MarketingNews"] = string.Empty,
            // #7789 — a form posts a line break as CR LF.
            ["Note"] = "Коліно\r\nболить",
            ["AdClick"] = $"teacher:{hall.Practitioner.Value:N}|click",
        };

        var response = await http.PostAsync("/public/book/register", new FormUrlEncodedContent(fields));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("?booked=", response.Headers.Location!.ToString());
        using var scope = _factory.Services.CreateScope();
        var account = await scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>().FindByNameAsync(phone);
        Assert.NotNull(account);
        await AssertBookedAsTheActorAsync(hall, account.Id);
        // #7789 — the note is on the booking, and no URL carries it.
        Assert.Equal("Коліно\nболить", Assert.Single(await BookingsOfAsync(hall)).StudentNote);
        var bookingId = Assert.Single(await BookingsOfAsync(hall)).Id.Value;
        await conversions.Received(1).RecordAsync(
            Arg.Is<PendingAdsConversion>(c => ((TeacherPendingAdsConversion)c).ActorId == hall.Practitioner && c.SubjectId == bookingId), Arg.Any<CancellationToken>());
        Assert.DoesNotContain("Note", response.Headers.Location!.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    private string CodeSentTo(string phone)
    {
        var message = _factory.Sms.Sent.Last(m => m.To == phone);
        var match = Regex.Match(message.Text, @"\d{4,8}");
        Assert.True(match.Success, $"No code found in the message body: {message.Text}");
        return match.Value;
    }

    // Signs the request in as the actor named in a header, with an email, so the door under test sees an ordinary authenticated visitor.
    private sealed class BookerAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
        : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
    {
        public const string SchemeName = "RouteByOwnerBooker";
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
