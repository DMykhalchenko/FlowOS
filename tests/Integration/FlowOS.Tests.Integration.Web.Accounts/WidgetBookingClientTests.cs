// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Tests.TestKit;
using FlowOS.Web.Embed;
using FlowOS.Web.Telegram;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;
using SlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #7250, ADR-0024 §5 — booking from inside the widget's frame, through the app's own DI graph and a real
/// database. The frame has no cookie, so the path under test signs nobody in: a phone is proven by a
/// code, and the booking lands on the CRM client that phone belongs to. Each test reads the booking row
/// (or its absence) back from a fresh context — a returned "Booked" is only a claim until the row is there.
/// </summary>
/// <remarks>
/// The whole point of running on the real graph is the account branch (owner ruling 2026-10-10): a number
/// keyed to one account must book as THAT account's linked client, with no authenticated actor anywhere in
/// the call — a path no other surface takes, and one a fake repository could not show to be wrong.
/// </remarks>
[Trait("Category", "RequiresContainer")]
[Collection(ScenarioCollection.Name)]
public sealed class WidgetBookingClientTests : IDisposable
{
    private static int _phoneSeed = 7250000;

    private readonly WidgetBookingWebFactory _factory;

    public WidgetBookingClientTests(ScenarioWorld world) => _factory = new WidgetBookingWebFactory(world.ConnectionString);

    public void Dispose() => _factory.Dispose();

    private static string NewPhone() => $"+38067{Interlocked.Increment(ref _phoneSeed):D7}";

    private IWidgetBookingClient Client => _factory.Services.GetRequiredService<IWidgetBookingClient>();

    [Fact]
    public async Task ANumberWithNoAccount_IsBookedAsAnUnlinkedClient_AfterNameAndCode()
    {
        var studio = await SeedStudioAsync();
        var phone = NewPhone();

        var submitted = await Client.SubmitPhoneAsync(phone, "198.51.100.1", CancellationToken.None);
        Assert.Equal(WidgetPhoneStep.NeedName, submitted.Step);
        Assert.Empty(_factory.Sms.Sent);

        var sent = await Client.SendCodeAsync(phone, "Olha Koval", CancellationToken.None);
        Assert.Equal(WidgetPhoneStep.CodeSent, sent.Step);
        var verified = await Client.VerifyAsync(phone, CodeSentTo(phone), CancellationToken.None);
        Assert.NotNull(verified.Proof);
        Assert.False(verified.Proof.HasAccount);

        var attribution = WidgetAttribution.From("instagram", "social", "blogger_x", null, null, "https://studio.example");
        var result = await Client.BookAsync(studio.Slug, studio.SlotId, verified.Proof, "Olha Koval", attribution, news: null, CancellationToken.None);

        Assert.True(result.Booked, result.Refusal);
        // #7256 — the campaign is on the stored booking, in the shape every other booking uses.
        Assert.Equal(attribution, await AttributionOfTheOnlyBookingAsync(studio));
        Assert.Equal((WidgetSettlement.PayAtStudio, 35000L), (result.Settlement, result.AmountKopecks!.Value));
        var client = await ClientOfTheOnlyBookingAsync(studio);
        Assert.Equal(("Olha", "Koval", phone), (client.FirstName, client.LastName, client.Phone));
        Assert.Null(client.LinkedActorId);
        // No account was created for the visitor: the frame cannot hold one.
        Assert.Null(await FindUserAsync(phone));
    }

    // DEC-281 / DEC-298 — consent by the act of booking at the widget: the platform terms and policy in force, the time, the door.
    [Fact]
    public async Task ABookingAtTheWidget_StoresThePlatformTermsAndPolicyInForce()
    {
        var inForce = await PublishedPlatformLegalDocuments.EnsureAsync(_factory.Services);
        var studio = await SeedStudioAsync();
        var phone = NewPhone();
        await Client.SubmitPhoneAsync(phone, "198.51.100.1", CancellationToken.None);
        await Client.SendCodeAsync(phone, "Olha Koval", CancellationToken.None);
        var verified = await Client.VerifyAsync(phone, CodeSentTo(phone), CancellationToken.None);

        var result = await Client.BookAsync(studio.Slug, studio.SlotId, verified.Proof!, "Olha Koval", null, news: null, CancellationToken.None);

        Assert.True(result.Booked, result.Refusal);
        var consent = (await ConsentOfTheOnlyBookingAsync(studio))!;
        Assert.Equal((inForce.Terms, inForce.Policy, FlowOS.Modules.Booking.Domain.ValueObjects.ConsentChannel.Widget), (consent.TermsVersion, consent.PolicyVersion, consent.Channel));
        Assert.NotEqual(default, consent.AtUtc);
    }

    // DEC-413 item 4 — the facts both public pages build the business markup from are read from the space's stated premises in a real host: the handler resolves, only the kinds the markup names come back, and a space that
    // stated nothing carries no amenity.
    [Fact]
    public async Task TheBusinessFacts_CarryOnlyTheAmenitiesTheSpaceStated_ReadThroughTheHost()
    {
        var studio = await SeedStudioAsync();
        using var scope = _factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var tenant = await services.GetRequiredService<ITenantRepository>().FindAsync(studio.Id, CancellationToken.None);

        var before = await FlowOS.Web.SEO.StudioBusinessFactsReader.ReadAsync(services, tenant!, CancellationToken.None);
        Assert.True(before.Amenities is null or { Count: 0 });

        await services.GetRequiredService<FlowOS.Modules.Platform.Application.Places.SetPlaceAmenitiesHandler>().HandleAsync(
            new FlowOS.Modules.Platform.Application.Places.SetPlaceAmenitiesCommand(
                studio.Id,
                [new("power.generator", 6, null, null, null, null, null, null), new("comfort.towels", null, null, null, null, null, null, null)],
                [], "test"),
            CancellationToken.None);

        var after = await FlowOS.Web.SEO.StudioBusinessFactsReader.ReadAsync(services, tenant!, CancellationToken.None);
        var feature = Assert.Single(after.Amenities!);
        Assert.Contains("6", feature.Detail);
    }

    // Owner ruling 2026-10-10: a known phone books as its account, on the code alone.
    [Fact]
    public async Task ANumberKeyedToOneAccount_IsBookedAsThatAccountsLinkedClient_WithNoNameAsked()
    {
        var studio = await SeedStudioAsync();
        var phone = NewPhone();
        var user = await SeedPhoneKeyedAccountAsync(phone);

        var submitted = await Client.SubmitPhoneAsync(phone, "198.51.100.2", CancellationToken.None);
        Assert.Equal(WidgetPhoneStep.CodeSent, submitted.Step);
        var verified = await Client.VerifyAsync(phone, CodeSentTo(phone), CancellationToken.None);
        Assert.NotNull(verified.Proof);
        Assert.True(verified.Proof.HasAccount);

        var result = await Client.BookAsync(studio.Slug, studio.SlotId, verified.Proof, fullName: null, attribution: null, news: null, CancellationToken.None);

        Assert.True(result.Booked, result.Refusal);
        var client = await ClientOfTheOnlyBookingAsync(studio);
        Assert.Equal(PlatformActorId.From(user.Id), client.LinkedActorId);
    }

    [Fact]
    public async Task ANumberHeldByAnEmailKeyedAccount_IsHandedOff_BeforeAnyCodeIsSent()
    {
        var phone = NewPhone();
        await SeedEmailKeyedAccountHoldingAsync($"legacy-{Guid.NewGuid():N}@example.com", phone);

        var submitted = await Client.SubmitPhoneAsync(phone, "198.51.100.3", CancellationToken.None);

        Assert.Equal(WidgetPhoneStep.HandOff, submitted.Step);
        Assert.DoesNotContain(_factory.Sms.Sent, m => m.To == phone);
    }

    [Fact]
    public async Task AWrongCode_YieldsNoProof()
    {
        var phone = NewPhone();
        await Client.SubmitPhoneAsync(phone, "198.51.100.4", CancellationToken.None);
        await Client.SendCodeAsync(phone, "Olha", CancellationToken.None);
        var real = CodeSentTo(phone);

        var verified = await Client.VerifyAsync(phone, real == "000000" ? "111111" : "000000", CancellationToken.None);

        Assert.Null(verified.Proof);
        Assert.Equal("auth.phone_otp_incorrect", verified.Refusal);
    }

    // Tenant isolation: a class is bookable only through the studio it belongs to. A proof is about a
    // PHONE; it must not carry a visitor into another studio's class by pairing its id with a foreign slug.
    [Fact]
    public async Task AClassOfOneStudio_CannotBeBookedThroughAnotherStudiosSlug()
    {
        var studio = await SeedStudioAsync();
        var other = await SeedStudioAsync();
        var proof = await ProveNewPhoneAsync("198.51.100.5");

        var result = await Client.BookAsync(other.Slug, studio.SlotId, proof, "Olha", attribution: null, news: null, CancellationToken.None);

        Assert.False(result.Booked);
        Assert.Equal("booking.slot_not_open_for_booking", result.Refusal);
        Assert.Equal(WidgetBookingPath.Gone, (await Client.GetTermsAsync(other.Slug, studio.SlotId, CancellationToken.None)).Path);
        Assert.Equal(0, await BookingCountAsync(studio));
    }

    [Fact]
    public async Task TheLastSeat_GoesToTheFirstVisitor_AndTheSecondIsToldTheClassIsFull()
    {
        var studio = await SeedStudioAsync(capacity: 1);
        var first = await ProveNewPhoneAsync("198.51.100.6");
        var second = await ProveNewPhoneAsync("198.51.100.7");

        var booked = await Client.BookAsync(studio.Slug, studio.SlotId, first, "First", attribution: null, news: null, CancellationToken.None);
        var refused = await Client.BookAsync(studio.Slug, studio.SlotId, second, "Second", attribution: null, news: null, CancellationToken.None);

        Assert.True(booked.Booked, booked.Refusal);
        Assert.False(refused.Booked);
        Assert.Equal(1, await BookingCountAsync(studio));
    }

    [Fact]
    public async Task AnExpiredProof_BooksNothing()
    {
        var studio = await SeedStudioAsync();
        var expired = new WidgetPhoneProof(NewPhone(), hasAccount: false, DateTimeOffset.UtcNow.AddSeconds(-1));

        var result = await Client.BookAsync(studio.Slug, studio.SlotId, expired, "Olha", attribution: null, news: null, CancellationToken.None);

        Assert.Equal(WidgetBookingClient.ProofExpired, result.Refusal);
        Assert.Equal(0, await BookingCountAsync(studio));
    }

    // A proof minted for a guest must not book once an account has come to hold that number — and the
    // reverse: the standing is asked again at the write, never trusted from when the code was typed.
    [Fact]
    public async Task AGuestProof_IsNotHonoured_OnceAnAccountHoldsTheNumber()
    {
        var studio = await SeedStudioAsync();
        var phone = NewPhone();
        await Client.SubmitPhoneAsync(phone, "198.51.100.8", CancellationToken.None);
        await Client.SendCodeAsync(phone, "Olha", CancellationToken.None);
        var proof = (await Client.VerifyAsync(phone, CodeSentTo(phone), CancellationToken.None)).Proof;
        Assert.NotNull(proof);
        await SeedEmailKeyedAccountHoldingAsync($"late-{Guid.NewGuid():N}@example.com", phone);

        var result = await Client.BookAsync(studio.Slug, studio.SlotId, proof, "Olha", attribution: null, news: null, CancellationToken.None);

        Assert.Equal(WidgetBookingClient.HandOffRequired, result.Refusal);
        Assert.Equal(0, await BookingCountAsync(studio));
    }

    // ── helpers ──────────────────────────────────────────────────────────────────────────────────────

    private sealed record Studio(TenantId Id, string Slug, Guid SlotId);

    private async Task<Studio> SeedStudioAsync(int capacity = 12)
    {
        using var scope = _factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var slug = "w" + Guid.NewGuid().ToString("N")[..12];
        var tenant = Tenant.Create(TenantId.New(), "Widget studio", slug);
        var tenants = services.GetRequiredService<ITenantRepository>();
        await tenants.AddAsync(tenant, CancellationToken.None);
        await tenants.SaveChangesAsync(CancellationToken.None);

        var scheduling = services.GetRequiredService<SchedulingDbContext>();
        scheduling.Halls.Add(Hall.Create(tenant.Id, "Hall", capacity: 12));
        await scheduling.SaveChangesAsync();

        // A real discipline from the real taxonomy: the handler rejects any other (#2093). Real time, not
        // the scenario clock: Booking.Create checks the class has not started against the actual clock.
        var discipline = services.GetRequiredService<IDisciplineTaxonomyReader>().GetAll()[0].Name;
        var start = DateTimeOffset.UtcNow.AddDays(2);
        var slot = await services.GetRequiredService<CreateScheduleSlotHandler>().HandleAsync(
            new CreateScheduleSlotCommand(tenant.Id, "Hatha", start, start.AddHours(1), capacity, discipline, PriceKopecks: 35000),
            CancellationToken.None);

        var stored = await scheduling.ScheduleSlots.SingleAsync(s => s.Id == new ScheduleSlotId(slot.Id));
        stored.OpenBooking();
        await scheduling.SaveChangesAsync();
        return new Studio(tenant.Id, slug, slot.Id);
    }

    private async Task<WidgetPhoneProof> ProveNewPhoneAsync(string ip)
    {
        var phone = NewPhone();
        await Client.SubmitPhoneAsync(phone, ip, CancellationToken.None);
        await Client.SendCodeAsync(phone, "Guest", CancellationToken.None);
        var proof = (await Client.VerifyAsync(phone, CodeSentTo(phone), CancellationToken.None)).Proof;
        Assert.NotNull(proof);
        return proof;
    }

    private string CodeSentTo(string phone)
    {
        var message = _factory.Sms.Sent.Last(m => m.To == phone);
        var match = Regex.Match(message.Text, @"\d{4,8}");
        Assert.True(match.Success, $"No code found in the message body: {message.Text}");
        return match.Value;
    }

    private async Task<FlowOS.Modules.Booking.Domain.ValueObjects.ConsentRecord?> ConsentOfTheOnlyBookingAsync(Studio studio)
    {
        using var scope = _factory.Services.CreateScope();
        var slotId = new SlotId(studio.SlotId);
        return (await scope.ServiceProvider.GetRequiredService<BookingDbContext>()
            .Bookings.AsNoTracking().SingleAsync(b => b.SlotId == slotId)).Consent;
    }

    private async Task<FlowOS.BuildingBlocks.Domain.Attribution.AttributionInfo?> AttributionOfTheOnlyBookingAsync(Studio studio)
    {
        using var scope = _factory.Services.CreateScope();
        var slotId = new SlotId(studio.SlotId);
        return (await scope.ServiceProvider.GetRequiredService<BookingDbContext>()
            .Bookings.AsNoTracking().SingleAsync(b => b.SlotId == slotId)).Attribution;
    }

    private async Task<FlowOS.Modules.CRM.Domain.Aggregates.Client> ClientOfTheOnlyBookingAsync(Studio studio)
    {
        using var scope = _factory.Services.CreateScope();
        var bookings = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
        var slotId = new SlotId(studio.SlotId);
        var booking = await bookings.Bookings.AsNoTracking().SingleAsync(b => b.SlotId == slotId);
        var crm = scope.ServiceProvider.GetRequiredService<CrmDbContext>();
        var clientId = new FlowOS.Modules.CRM.Domain.ValueObjects.ClientId(booking.SubjectId);
        return await crm.Clients.AsNoTracking().SingleAsync(c => c.Id == clientId && c.TenantId == studio.Id);
    }

    private async Task<int> BookingCountAsync(Studio studio)
    {
        using var scope = _factory.Services.CreateScope();
        var slotId = new SlotId(studio.SlotId);
        return await scope.ServiceProvider.GetRequiredService<BookingDbContext>().Bookings.AsNoTracking().CountAsync(b => b.SlotId == slotId);
    }

    private async Task<FlowOSUser?> FindUserAsync(string phone)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>().FindByNameAsync(phone);
    }

    private async Task<FlowOSUser> SeedPhoneKeyedAccountAsync(string phone)
    {
        using var scope = _factory.Services.CreateScope();
        // Resolving an account's linked client reads its student profile, and the scenario world does not
        // stand the Relationships schema up. Migrated through the app's own registration, so the history
        // table is the one the module pins; idempotent, so the shared world is unharmed by a repeat.
        await scope.ServiceProvider
            .GetRequiredService<FlowOS.Modules.Relationships.Infrastructure.Persistence.RelationshipsDbContext>()
            .Database.MigrateAsync();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create(phone));
        var created = await users.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("|", created.Errors.Select(e => e.Description)));
        return user;
    }

    // The pre-#5135 legacy shape — an account keyed by an email that HOLDS the number (BookingGuestRegisterDoorTests).
    private async Task SeedEmailKeyedAccountHoldingAsync(string email, string phone)
    {
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = FlowOSUser.CreatePlatformUser(AccountPhoneKey.Create(NewPhone()), email);
        var created = await users.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("|", created.Errors.Select(e => e.Description)));

        user.UserName = email;
        user.NormalizedUserName = email.ToUpperInvariant();
        user.PhoneNumber = phone;
        user.PhoneNumberConfirmed = true;
        var updated = await users.UpdateAsync(user);
        Assert.True(updated.Succeeded, string.Join("|", updated.Errors.Select(e => e.Description)));
    }
}

// The app's own DI graph over the scenario world's database: every module on real Postgres, the two
// outbound senders captured. Nothing here authenticates anyone — that is the surface under test.
internal sealed class WidgetBookingWebFactory(string connectionString, bool routeByOwner = false) : WebApplicationFactory<Program>
{
    public CapturingSmsSender Sms { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        // UseSetting, not ConfigureAppConfiguration: Program reads its connection strings while it BUILDS the
        // service collection, and with minimal hosting a ConfigureAppConfiguration source is applied after
        // that — every module would be registered with an empty connection string (measured: "The
        // ConnectionString property has not been initialized"). Host settings are in place before Program runs.
        foreach (var module in new[]
                 {
                     "Platform", "Attendance", "Booking", "CRM", "ContentHub", "Gamification", "Integrations",
                     "LearningPaths", "Memberships", "Notifications", "Payments", "Scheduling", "Shop", "Telegram",
                 })
            builder.UseSetting($"ConnectionStrings:{module}", connectionString);

        if (routeByOwner)
            builder.UseSetting("Release:Booking:RouteByOwner", "true");

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ISmsSender>();
            services.AddSingleton<ISmsSender>(Sms);
            services.RemoveAll<IPlatformTelegramBotSender>();
            services.AddSingleton<IPlatformTelegramBotSender>(new CapturingTelegramBotSender());
            // The Telegram schema is not part of the scenario world; no visitor here has a binding.
            services.RemoveAll<IPlatformTelegramBindingRepository>();
            services.AddSingleton<IPlatformTelegramBindingRepository>(new FakePlatformTelegramBindingRepository());
            services.AddSingleton<IDataProtectionProvider, EphemeralDataProtectionProvider>();
        });
    }
}
