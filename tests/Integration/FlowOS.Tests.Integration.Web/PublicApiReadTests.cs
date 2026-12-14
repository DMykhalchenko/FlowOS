// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using FlowOS.Modules.DeveloperPlatform.Domain.Access;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;
using FlowOS.Modules.DeveloperPlatform.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Integration.Web;

// #12887 — what a token reads: only its studio's own classes, and only within the consented scopes.
[Trait("Category", "RequiresContainer")]
public sealed class PublicApiReadTests
{
    private const string Redirect = "https://app.example.com/callback";
    private const string Verifier = "a-verifier-that-is-long-enough-for-the-test-0123456789";
    private const string Window = "?from=2099-03-01T00:00:00Z&to=2099-04-01T00:00:00Z";
    private static readonly DateTimeOffset Start = new(2099, 3, 10, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Classes_AreTheStudiosOwn_AndABookingCarriesNoName()
    {
        await using var factory = await PublicApiHost.StartAsync();
        var client = factory.CreateClient();
        var studio = new TenantId(Guid.NewGuid());
        var own = Slot(studio, "Own");
        var rented = Slot(studio, "Rented", SlotOwner.Practitioner(new PlatformActorId(Guid.NewGuid())));
        var elsewhere = Slot(new TenantId(Guid.NewGuid()), "Elsewhere");
        var who = new ClientId(Guid.NewGuid());
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var scheduling = scope.ServiceProvider.GetRequiredService<SchedulingDbContext>();
            scheduling.AddRange(own, rented, elsewhere);
            await scheduling.SaveChangesAsync();
            var booking = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
            booking.Add(BookingAggregate.Create(studio, who, new SlotId(own.Id.Value), false, false, true, Start, TimeProvider.System.GetUtcNow()));
            await booking.SaveChangesAsync();
        }

        var token = await TokenFor(factory, client, studio, AppScope.SchedulingRead, AppScope.BookingRead);

        var classes = await Body(await Get(client, token, "/api/v1/classes" + Window));
        var only = Assert.Single(classes.GetProperty("classes").EnumerateArray());
        Assert.Equal("Own", only.GetProperty("title").GetString());

        var bookings = await Body(await Get(client, token, $"/api/v1/classes/{own.Id.Value}/bookings"));
        var one = Assert.Single(bookings.GetProperty("bookings").EnumerateArray());
        Assert.Equal(who.Value, one.GetProperty("client_id").GetGuid());
        Assert.DoesNotContain("name", one.EnumerateObject().Select(p => p.Name));

        foreach (var hidden in new[] { rented, elsewhere })
            Assert.Equal(HttpStatusCode.NotFound, (await Get(client, token, $"/api/v1/classes/{hidden.Id.Value}/bookings")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Get(client, token, "/api/v1/classes?from=2099-01-01&to=2099-12-01")).StatusCode);
    }

    [Fact]
    public async Task AScopeTheStudioDidNotConsentTo_IsRefused()
    {
        await using var factory = await PublicApiHost.StartAsync();
        var client = factory.CreateClient();
        var token = await TokenFor(factory, client, new TenantId(Guid.NewGuid()), AppScope.BookingRead);

        var refused = await Get(client, token, "/api/v1/classes" + Window);

        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Contains("insufficient_scope", refused.Headers.WwwAuthenticate.ToString());
    }

    private static ScheduleSlot Slot(TenantId studio, string title, SlotOwner? owner = null)
    {
        var slot = ScheduleSlot.Create(studio, title, new TimeRange(Start, Start.AddHours(1)), 10, "yoga", null, ownedBy: owner);
        slot.OpenBooking();
        return slot;
    }

    private static async Task<string> TokenFor(PublicApiHost factory, HttpClient client, TenantId studio, params AppScope[] scopes)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<DeveloperPlatformDbContext>();
        var now = TimeProvider.System.GetUtcNow();
        var developer = DeveloperAccount.Register(new PlatformActorId(Guid.NewGuid()), "Dev", now);
        var app = AppRegistration.Register(developer, "App", now);
        app.PublishSelfService(developer, scopes, now);
        app.SetRedirectUri(developer, Redirect, now);
        var (_, secret) = app.IssueSecret(developer, now);
        var installation = TenantAppInstallation.Install(studio, app, developer, true, 1, scopes, developer.ActorId, now);
        var (code, value) = AuthorizationCode.Issue(installation, app, Redirect, OpaqueSecret.ChallengeOf(Verifier), now);
        db.AddRange(developer, app, installation, code);
        await db.SaveChangesAsync();

        var response = await client.PostAsync("/api/oauth/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = value,
            ["redirect_uri"] = Redirect,
            ["code_verifier"] = Verifier,
            ["client_id"] = app.Id.Value.ToString(),
            ["client_secret"] = secret,
        }));
        return (await Body(response)).GetProperty("access_token").GetString()!;
    }

    private static Task<HttpResponseMessage> Get(HttpClient client, string token, string path)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client.SendAsync(request);
    }

    private static async Task<JsonElement> Body(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {body}");
        return JsonDocument.Parse(body).RootElement.Clone();
    }
}
