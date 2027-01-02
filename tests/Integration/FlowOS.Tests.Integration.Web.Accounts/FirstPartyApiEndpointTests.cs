// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Feedback;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Web.Seeding;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #11867 / ADR-0032 §5-6 — the routes the shell calls as the signed-in person. For each one: no token, a token of the wrong kind and a stopped session are refused,
// and the person is the token's, never the request's.
[Trait("Category", "RequiresContainer")]
public sealed class FirstPartyApiEndpointTests(FirstPartyApiEndpointTests.RefusalHost shared)
    : IClassFixture<FirstPartyApiEndpointTests.RefusalHost>
{
    private const string Client = "flowos-shell-android";
    private const string Redirect = "https://flowos.in.ua/app-link/callback";
    private const string Verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
    private const string Challenge = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";

    // #14049 — a refused request changes nothing, so every route is asked of one host with one signed-in person: a host for each route made this class the
    // longest part of the ci job.
    public sealed class RefusalHost : IAsyncLifetime
    {
        private FirstPartyHost? _factory;
        private int _callers;

        public string Refresh { get; private set; } = string.Empty;

        public async ValueTask InitializeAsync()
        {
            _factory = await FirstPartyHost.StartAsync();
            Refresh = (await SignInAsync(_factory, CreateClient())).Refresh;
        }

        // Each caller comes from an address of its own, as with a host of its own: the limit on one address would answer 429 in place of the refusal.
        public HttpClient CreateClient()
        {
            var caller = Interlocked.Increment(ref _callers);
            var client = _factory!.CreateClient();
            client.DefaultRequestHeaders.Add("CF-Connecting-IP", $"10.0.{caller / 256}.{caller % 256}");
            return client;
        }

        public async ValueTask DisposeAsync()
        {
            if (_factory is not null)
                await _factory.DisposeAsync();
        }
    }

    public static TheoryData<string, string> Routes => new()
    {
        { "GET", "/api/me" },
        { "GET", "/api/me/person" },
        { "GET", "/api/me/actions" },
        { "GET", "/api/me/settings/profile" },
        { "PUT", "/api/me/settings/name" },
        { "PUT", "/api/me/settings/city" },
        { "PUT", "/api/me/settings/photo" },
        { "DELETE", "/api/me/settings/photo" },
        { "GET", "/api/me/settings/notices?zone=Europe/Kyiv" },
        { "POST", "/api/me/settings/notices/link" },
        { "PUT", "/api/me/settings/quiet-hours" },
        { "PUT", "/api/me/settings/quiet-hours/pass-through" },
        { "GET", "/api/me/security" },
        { "PUT", "/api/me/security/sharing" },
        { "GET", "/api/me/privacy" },
        { "POST", "/api/me/privacy/copy" },
        { "POST", "/api/me/privacy/correction" },
        { "GET", "/api/me/help" },
        { "GET", "/api/me/help/choice" },
        { "POST", "/api/me/help/create-series/vote" },
        { "GET", "/api/me/whats-new" },
        { "POST", "/api/me/whats-new/viewed" },
        { "GET", "/api/me/payments" },
        { "GET", "/api/me/orders" },
        { "DELETE", "/api/me/orders/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b?space=6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b" },
        { "GET", "/api/me/calendar" },
        { "GET", "/api/me/calendar/followed" },
        { "GET", "/api/me/conversations" },
        { "GET", "/api/me/conversations/unread" },
        { "GET", "/api/me/conversations/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b" },
        { "POST", "/api/me/conversations/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/search" },
        { "POST", "/api/me/conversations/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/messages" },
        { "POST", "/api/me/conversations/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/read" },
        { "PUT", "/api/me/conversations/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/block" },
        { "DELETE", "/api/me/conversations/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/block" },
        { "POST", "/api/me/conversations/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/reports" },
        { "GET", "/api/me/people/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/conversation" },
        { "POST", "/api/me/people/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/messages" },
        { "GET", "/api/me/spaces/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/conversation" },
        { "POST", "/api/me/spaces/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/messages" },
        { "GET", "/api/me/support" },
        { "POST", "/api/me/support/messages" },
        { "GET", "/api/me/disciplines" },
        { "PUT", "/api/me/disciplines" },
        { "GET", "/api/me/catalogue" },
        { "GET", "/api/me/catalogue/totals" },
        { "POST", "/api/me/catalogue/teachers" },
        { "GET", "/api/me/catalogue/teachers/olena" },
        { "GET", "/api/me/catalogue/spaces/lotus" },
        { "GET", "/api/me/catalogue/spaces/lotus/classes" },
        { "GET", "/api/me/catalogue/teachers/olena/pages/about" },
        { "GET", "/api/me/catalogue/spaces/lotus/pages/about" },
        { "PUT", "/api/me/catalogue/spaces/lotus/favorite" },
        { "POST", "/api/me/catalogue/spaces/lotus/propose" },
        { "POST", "/api/me/catalogue/spaces" },
        { "POST", "/api/me/catalogue/schedule" },
        { "GET", "/api/me/classes" },
        { "GET", "/api/me/classes/calendar" },
        { "GET", "/api/me/classes/peek" },
        { "GET", "/api/me/teachers" },
        { "GET", "/api/me/teachers/nearby" },
        { "GET", "/api/me/teachers/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b" },
        { "DELETE", "/api/me/teachers/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b" },
        { "PUT", "/api/me/teachers/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/contacts/phone" },
        { "PUT", "/api/me/teachers/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/favorite" },
        { "GET", "/api/me/teachers/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/schedule" },
        { "GET", "/api/me/teachers/spaces/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/schedule" },
        { "GET", "/api/me/memberships" },
        { "GET", "/api/me/memberships/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b" },
        { "POST", "/api/me/memberships/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/invites" },
        { "POST", "/api/me/memberships/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/children" },
        { "DELETE", "/api/me/memberships/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/members/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b" },
        { "POST", "/api/me/memberships/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/leave" },
        { "GET", "/api/me/plans" },
        { "GET", "/api/me/plans/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b" },
        { "POST", "/api/me/plans/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/steps/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/complete" },
        { "POST", "/api/me/plans/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/withdraw" },
        { "GET", "/api/me/plan-paths/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/steps" },
        { "GET", "/api/me/requests" },
        { "POST", "/api/me/requests" },
        { "GET", "/api/me/requests/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b" },
        { "GET", "/api/me/catalogue/spaces/lotus/request" },
        { "POST", "/api/me/catalogue/spaces/lotus/request" },
        { "GET", "/api/me/catalogue/spaces/lotus/request/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b" },
        { "GET", "/api/me/catalogue/teachers/olena/request" },
        { "POST", "/api/me/catalogue/teachers/olena/request" },
        { "GET", "/api/me/catalogue/teachers/olena/request/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b" },
        { "GET", "/api/me/catalogue/teachers/olena/plans/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/gift" },
        { "GET", "/api/me/catalogue/teachers/olena/plans/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/gift/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b" },
        { "PUT", "/api/me/catalogue/teachers/olena/plans/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/gift/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b" },
        { "POST", "/api/me/feedback" },
        { "POST", "/api/me/requests/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/renew" },
        { "POST", "/api/me/requests/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/withdraw" },
        { "GET", "/api/me/team-chats" },
        { "POST", "/api/me/team-chats/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/read" },
        { "GET", "/api/me/message-templates" },
        { "POST", "/api/me/message-templates" },
        { "PUT", "/api/me/message-templates/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b" },
        { "DELETE", "/api/me/message-templates/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b" },
        { "GET", "/api/me/reflections/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b" },
        { "POST", "/api/me/reflections/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/presence" },
        { "POST", "/api/me/reflections/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/signals" },
        { "POST", "/api/me/reflections/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/finish" },
        { "GET", "/api/me/reflections/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/credit" },
        { "GET", "/api/me/events" },
        { "GET", "/api/me/events/unread" },
        { "POST", "/api/me/events/read" },
        { "POST", "/api/me/events/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/read" },
        { "DELETE", "/api/me/events/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b" },
        { "GET", "/api/me/devices" },
        { "DELETE", "/api/me/devices/" + "6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b" },
        { "GET", "/api/me/bookings" },
        { "GET", "/api/me/bookings/history" },
        { "POST", "/api/me/bookings" },
        { "DELETE", "/api/me/bookings/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b" },
        { "GET", "/api/me/next-class" },
        { "DELETE", "/api/me/next-class/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b" },
        { "GET", "/api/me/classes/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b" },
        { "GET", "/api/me/classes/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/booking" },
        { "POST", "/api/me/classes/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/queue" },
        { "DELETE", "/api/me/queue/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b" },
        { "DELETE", "/api/me/classes/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/offer/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b" },
        { "PUT", "/api/me/classes/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/booking/note" },
        { "GET", "/api/me/classes/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/booking/move" },
        { "POST", "/api/me/classes/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/booking/move" },
        { "GET", "/api/me/studios/any-studio/classes" },
        { "GET", "/api/me/studios/any-studio/plans/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b" },
        { "POST", "/api/me/studios/any-studio/plans/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/purchase" },
        { "GET", "/api/me/gift/Ab3_efgh-j0123456789AB" },
        { "POST", "/api/me/gift/Ab3_efgh-j0123456789AB/activation" },
        { "GET", "/api/me/m/Ab3_efgh-j0123456789AB" },
        { "POST", "/api/me/m/Ab3_efgh-j0123456789AB/joining" },
        { "GET", "/api/me/invite/Ab3_efgh-j0123456789AB" },
        { "POST", "/api/me/invite/Ab3_efgh-j0123456789AB/acceptance" },
        { "POST", "/api/me/studios/any-studio/plans/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/card" },
        { "POST", "/api/me/studios/any-studio/plans/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/gift" },
        { "GET", "/api/me/studios/any-studio/plans/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/gift/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b" },
        { "PUT", "/api/me/push-token" },
        { "DELETE", "/api/me/push-token" },
    };

    [Theory]
    [MemberData(nameof(Routes))]
    public async Task EveryRoute_RefusesNoTokenAndTheWrongKindOfToken(string method, string path)
    {
        var client = shared.CreateClient();

        var none = await SendAsync(client, method, path, token: null);
        Assert.Equal(HttpStatusCode.Unauthorized, none.StatusCode);
        Assert.Contains("invalid_token", none.Headers.WwwAuthenticate.ToString());

        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, method, path, shared.Refresh)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, method, path, "fos_ft_not-a-real-token")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, method, path, "something-else")).StatusCode);
    }

    [Fact]
    public async Task Me_IsTheTokensPerson_AndTheListsOfTwoPeopleAreTheirOwn()
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);
        var bob = await SignInAsync(factory, client);

        using (var me = await Json(await SendAsync(client, "GET", "/api/me", ann.Access)))
            Assert.Equal(ann.UserId, me.RootElement.GetProperty("actor_id").GetGuid());

        using var annDevices = await Json(await SendAsync(client, "GET", "/api/me/devices", ann.Access));
        var only = Assert.Single(annDevices.RootElement.EnumerateArray().ToList());
        Assert.True(only.GetProperty("this_device").GetBoolean());
        Assert.Equal("Pixel", only.GetProperty("label").GetString());

        using var bobBookings = await Json(await SendAsync(client, "GET", "/api/me/bookings", bob.Access));
        Assert.Equal(JsonValueKind.Array, bobBookings.RootElement.ValueKind);
        Assert.Empty(bobBookings.RootElement.EnumerateArray());
    }

    [Fact]
    public async Task EndingADevice_IsForTheOwnerOnly_AndTheTokenStopsAtOnce()
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);
        var bob = await SignInAsync(factory, client);
        var annDevice = (await DeviceIdAsync(client, ann.Access));

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "DELETE", "/api/me/devices/" + annDevice, bob.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "GET", "/api/me", ann.Access)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "DELETE", "/api/me/devices/" + annDevice, ann.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, "GET", "/api/me", ann.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "GET", "/api/me", bob.Access)).StatusCode);
    }

    [Fact]
    public async Task APushToken_IsStoredForTheCallersOwnSession_AndRotatedInPlace()
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);

        Assert.Equal(HttpStatusCode.NoContent, (await PutPushTokenAsync(client, ann.Access, "fcm", "token-1")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PutPushTokenAsync(client, ann.Access, "apns", "token-2")).StatusCode);

        var rows = await TokensAsync(factory);
        var row = Assert.Single(rows);
        Assert.Equal(Guid.Parse(await DeviceIdAsync(client, ann.Access)), row.DeviceSessionId);
        Assert.Equal(ann.UserId, row.ActorId.Value);
        Assert.Equal(DevicePushTokenProvider.Apns, row.Provider);
        Assert.Equal("token-2", row.Token);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"provider\":\"sms\",\"token\":\"t\"}")]
    [InlineData("{\"provider\":\"fcm\",\"token\":\"\"}")]
    [InlineData("{\"provider\":\"fcm\"}")]
    [InlineData("not json")]
    public async Task APushTokenRequestThatCannotBeRead_IsRefused_AndStoresNothing(string body)
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);

        var response = await PutJsonAsync(client, "/api/me/push-token", ann.Access, body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(await TokensAsync(factory));
    }

    [Fact]
    public async Task AnOversizedPushToken_IsRefused_AndOneAtTheWidthIsKept()
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);

        Assert.Equal(HttpStatusCode.BadRequest, (await PutPushTokenAsync(client, ann.Access, "fcm", new string('a', 1025))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PutPushTokenAsync(client, ann.Access, "fcm", new string('a', 1024))).StatusCode);
        Assert.Equal(1024, Assert.Single(await TokensAsync(factory)).Token.Length);
    }

    [Fact]
    public async Task RemovingAPushToken_IsTheCallersOwn_AndIdempotent()
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);
        var bob = await SignInAsync(factory, client);
        await PutPushTokenAsync(client, ann.Access, "fcm", "ann-token");
        await PutPushTokenAsync(client, bob.Access, "fcm", "bob-token");

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "DELETE", "/api/me/push-token", ann.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "DELETE", "/api/me/push-token", ann.Access)).StatusCode);

        var left = Assert.Single(await TokensAsync(factory));
        Assert.Equal("bob-token", left.Token);
    }

    [Fact]
    public async Task AChangedSecurityStamp_StopsTheNextRequest()
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "GET", "/api/me", ann.Access)).StatusCode);

        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            var user = await users.FindByIdAsync(ann.UserId.ToString());
            Assert.True((await users.UpdateSecurityStampAsync(user!)).Succeeded);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, "GET", "/api/me", ann.Access)).StatusCode);
    }

    [Fact]
    public async Task SigningOutInTheShell_StopsTheAccessToken()
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);

        await client.PostAsync("/connect/revoke", new FormUrlEncodedContent(new Dictionary<string, string> { ["client_id"] = Client, ["token"] = ann.Refresh }));

        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, "GET", "/api/me", ann.Access)).StatusCode);
    }

    [Fact]
    public async Task APerson_IsLimitedByTheirOwnBucket_NotByTheirNeighbours()
    {
        await using var factory = await FirstPartyHost.StartAsync(("FirstPartyAuth:RateLimit:Burst", "2"), ("FirstPartyAuth:RateLimit:RequestsPerMinute", "1"));
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);
        var bob = await SignInAsync(factory, client);

        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "GET", "/api/me", ann.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "GET", "/api/me", ann.Access)).StatusCode);
        var limited = await SendAsync(client, "GET", "/api/me", ann.Access);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.NotNull(limited.Headers.RetryAfter);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "GET", "/api/me", bob.Access)).StatusCode);
    }

    [Fact]
    public async Task Booking_NeedsASlot_AndAnUnknownSlotIsNotFound()
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);

        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(client, "/api/me/bookings", ann.Access, "{}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(client, "/api/me/bookings", ann.Access, "not json")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await PostJsonAsync(client, "/api/me/bookings", ann.Access, $"{{\"slot_id\":\"{Guid.NewGuid()}\"}}")).StatusCode);
        // #14075 — the hall or online is one of two words; anything else is refused before the class is read.
        Assert.Equal(HttpStatusCode.BadRequest,
            (await PostJsonAsync(client, "/api/me/bookings", ann.Access, $"{{\"slot_id\":\"{Guid.NewGuid()}\",\"attendance\":\"1\"}}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await PostJsonAsync(client, "/api/me/bookings", ann.Access, $"{{\"slot_id\":\"{Guid.NewGuid()}\",\"attendance\":\"Online\"}}")).StatusCode);
    }

    // #13817 — the app's row says «Оплатіть до …» from this answer. The order is made by the host's own outbox worker, so the test waits for it, as the app would on a refresh.
    [Fact]
    public async Task TheBookings_SayWhatIsOwed_AndByWhen()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        using var calendar = await Json(await SendAsync(client, "GET", "/api/me/studios/demo-stand/classes", student.Access));
        var slotId = calendar.RootElement.GetProperty("slots").EnumerateArray().First().GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", student.Access, $"{{\"slot_id\":\"{slotId}\"}}")).StatusCode);

        var (mark, due) = (string.Empty, 0L);
        for (var i = 0; i < 60 && mark != "AwaitingPayment"; i++)
        {
            using var list = await Json(await SendAsync(client, "GET", "/api/me/bookings", student.Access));
            var payment = Assert.Single(list.RootElement.EnumerateArray().ToList()).GetProperty("payment");
            mark = payment.GetProperty("mark").GetString()!;
            if (payment.GetProperty("dueKopecks") is { ValueKind: JsonValueKind.Number } owed)
                due = owed.GetInt64();
            if (mark != "AwaitingPayment")
                await Task.Delay(500);
        }

        Assert.Equal("AwaitingPayment", mark);
        Assert.True(due > 0);

        using var history = await Json(await SendAsync(client, "GET", "/api/me/bookings/history", student.Access));
        Assert.All(history.RootElement.EnumerateArray().ToList(), b => Assert.Equal(JsonValueKind.Null, b.GetProperty("payment").ValueKind));
    }

    // #14075 — the app books a hybrid class online, and the booking keeps that choice.
    [Fact]
    public async Task AHybridClass_IsBookedForTheChosenWayOfAttending()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        using var calendar = await Json(await SendAsync(client, "GET", "/api/me/studios/demo-stand/classes", student.Access));
        var slotId = calendar.RootElement.GetProperty("slots").EnumerateArray().First().GetProperty("id").GetGuid();
        using (var scope = factory.Services.CreateScope())
        {
            var schedule = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Scheduling.Infrastructure.Persistence.SchedulingDbContext>();
            Assert.Equal(1, await schedule.Database.ExecuteSqlAsync($"UPDATE scheduling.schedule_slots SET format = 'Hybrid', meeting_link = 'https://meet.google.com/abc-defg-hij' WHERE id = {slotId}"));
        }

        Assert.Equal(HttpStatusCode.Created,
            (await PostJsonAsync(client, "/api/me/bookings", student.Access, $"{{\"slot_id\":\"{slotId}\",\"attendance\":\"Online\"}}")).StatusCode);

        using var after = factory.Services.CreateScope();
        var bookings = after.ServiceProvider.GetRequiredService<FlowOS.Modules.Booking.Infrastructure.Persistence.BookingDbContext>();
        var kept = await bookings.Database.SqlQuery<int>($"SELECT attendance_mode AS \"Value\" FROM booking.bookings WHERE slot_id = {slotId}").ToListAsync();
        Assert.Equal([(int)FlowOS.Modules.Booking.Domain.ValueObjects.AttendanceMode.Online], kept);
    }

    // #14075 / DEC-451 — the owner of a shared membership books a class for their child in the app; a person who is not of the membership is refused, and so is another account.
    [Fact]
    public async Task AChildOfTheCallersMembership_IsBookedAndCancelled_AndNobodyElse()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync(("Release:Memberships:Shared", "true"));
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var stranger = await SignInAsync(factory, client);
        using var calendar = await Json(await SendAsync(client, "GET", "/api/me/studios/demo-stand/classes", student.Access));
        var slotId = calendar.RootElement.GetProperty("slots").EnumerateArray().First().GetProperty("id").GetGuid();
        var path = $"/api/me/classes/{slotId}/family";
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", path, student.Access)).StatusCode);

        var childId = await SeedSharedMembershipAsync(factory, student.UserId);

        using var family = await Json(await SendAsync(client, "GET", path, student.Access));
        Assert.Equal(childId, Assert.Single(family.RootElement.GetProperty("children").EnumerateArray().ToList()).GetProperty("clientId").GetGuid());
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", path, stranger.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(client, path, student.Access, "{\"children\":[]}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync(client, path, stranger.Access, $"{{\"children\":[\"{childId}\"]}}")).StatusCode);
        // One stranger in the list refuses the whole request: the child is not booked either.
        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync(client, path, student.Access, $"{{\"children\":[\"{childId}\",\"{Guid.NewGuid()}\"]}}")).StatusCode);

        using var booked = await Json(await PostJsonAsync(client, path, student.Access, $"{{\"children\":[\"{childId}\"]}}"));
        Assert.Equal(1, booked.RootElement.GetProperty("booked").GetInt32());
        using var again = await Json(await PostJsonAsync(client, path, student.Access, $"{{\"children\":[\"{childId}\"]}}"));
        Assert.Equal(0, again.RootElement.GetProperty("booked").GetInt32());

        using var after = await Json(await SendAsync(client, "GET", path, student.Access));
        var bookingId = Assert.Single(after.RootElement.GetProperty("children").EnumerateArray().ToList()).GetProperty("bookingId").GetGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "DELETE", $"{path}/{bookingId}", stranger.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "DELETE", $"{path}/{Guid.NewGuid()}", student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "DELETE", $"{path}/{bookingId}", student.Access)).StatusCode);
    }

    private static async Task<Guid> SeedSharedMembershipAsync(FirstPartyHost factory, Guid person)
    {
        using var scope = factory.Services.CreateScope();
        var sp = scope.ServiceProvider;
        var now = sp.GetRequiredService<TimeProvider>().GetUtcNow();
        var clients = sp.GetRequiredService<FlowOS.Modules.CRM.Application.Queries.IClientRepository>();
        var me = (await clients.GetByLinkedActorAcrossTenantsAsync(PlatformActorId.From(person), CancellationToken.None))[0];
        var child = FlowOS.Modules.CRM.Domain.Aggregates.Client.Create(me.TenantId, "Марко", "Коваль", gdprConsentGiven: true);
        await clients.AddAsync(child, CancellationToken.None);
        await clients.SaveChangesAsync(CancellationToken.None);

        var membership = FlowOS.Modules.Memberships.Domain.Aggregates.Membership.Create(
            me.TenantId, new FlowOS.Modules.Memberships.Domain.ValueObjects.MembershipClientId(me.Id.Value), "Сімейний", 8, now.AddDays(-1), now.AddDays(90), seats: 3, allowsChildren: true);
        membership.AddMember(new FlowOS.Modules.Memberships.Domain.ValueObjects.MembershipClientId(child.Id.Value), isChild: true, now);
        var memberships = sp.GetRequiredService<FlowOS.Modules.Memberships.Application.Queries.IMembershipRepository>();
        await memberships.AddAsync(membership, CancellationToken.None);
        await memberships.SaveChangesAsync(CancellationToken.None);
        return child.Id.Value;
    }

    // #13903 — «Мої оплати» of the app: the payments and the waiting order are the caller's own, and another person cannot cancel the order.
    [Fact]
    public async Task ThePaymentsAndTheOrders_AreTheCallersOwn()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var other = await SignInAsync(factory, client);
        var (space, paymentId, orderId) = await SeedMoneyAsync(factory, student.UserId);

        using (var mine = await Json(await SendAsync(client, "GET", "/api/me/payments", student.Access)))
        {
            var rows = mine.RootElement.GetProperty("months").EnumerateArray().SelectMany(m => m.GetProperty("rows").EnumerateArray());
            var row = Assert.Single(rows, r => r.GetProperty("id").GetGuid() == paymentId);
            Assert.Equal(("Payment", 35_000L, "Paid"), (row.GetProperty("kind").GetString(), row.GetProperty("amountKopecks").GetInt64(), row.GetProperty("status").GetString()));
        }

        using (var orders = await Json(await SendAsync(client, "GET", "/api/me/orders", student.Access)))
            Assert.Equal(orderId, Assert.Single(orders.RootElement.EnumerateArray().ToList()).GetProperty("orderId").GetGuid());

        using (var theirs = await Json(await SendAsync(client, "GET", "/api/me/payments", other.Access)))
            Assert.Empty(theirs.RootElement.GetProperty("months").EnumerateArray());
        using (var theirs = await Json(await SendAsync(client, "GET", "/api/me/orders", other.Access)))
            Assert.Empty(theirs.RootElement.EnumerateArray());

        var path = $"/api/me/orders/{orderId}";
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(client, "DELETE", $"{path}?space={space}", other.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, "DELETE", path, student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, "GET", "/api/me/payments?before=yesterday", student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "DELETE", $"{path}?space={space}", student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(client, "DELETE", $"{path}?space={space}", student.Access)).StatusCode);

        using var after = await Json(await SendAsync(client, "GET", "/api/me/orders", student.Access));
        Assert.Empty(after.RootElement.EnumerateArray());
    }

    private static async Task<(Guid Space, Guid Payment, Guid Order)> SeedMoneyAsync(FirstPartyHost factory, Guid person)
    {
        using var scope = factory.Services.CreateScope();
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
        var clients = await scope.ServiceProvider.GetRequiredService<FlowOS.Modules.CRM.Application.Queries.IClientRepository>()
            .GetByLinkedActorAcrossTenantsAsync(PlatformActorId.From(person), CancellationToken.None);
        var me = clients[0];

        var charge = FlowOS.Modules.Payments.Domain.Aggregates.Order.Create(
            me.TenantId, ConnectionOwner.Studio(me.TenantId), PaymentClientId.ForCrmClient(me.Id.Value), "ref-13903", 35_000, "Йога", now);
        var payment = FlowOS.Modules.Payments.Domain.Aggregates.Payment.Create(
            me.TenantId, charge.Id, PaymentClientId.ForCrmClient(me.Id.Value), "ref-13903", 35_000, "Йога", provider: PaymentProvider.LiqPay);
        payment.MarkCompleted("callback", now.AddMinutes(-5));
        var payments = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Payments.Infrastructure.Persistence.PaymentsDbContext>();
        payments.Add(charge);
        payments.Add(payment);
        await payments.SaveChangesAsync();

        var shop = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Shop.Infrastructure.Persistence.ShopDbContext>();
        var product = FlowOS.Modules.Shop.Domain.Aggregates.Product.Create(me.TenantId, "Килимок", "Equipment", 85_000, 5);
        shop.Products.Add(product);
        var order = FlowOS.Modules.Shop.Domain.Aggregates.Order.Place(me.TenantId, new FlowOS.Modules.Shop.Domain.ValueObjects.ShopClientId(me.Id.Value), [new(product.Id, "Килимок", 1, 85_000)], now);
        shop.Orders.Add(order);
        await shop.SaveChangesAsync();
        return (me.TenantId.Value, payment.Id.Value, order.Id.Value);
    }

    // #14101 — the note and the move are of the caller's own booking: another person's token changes nothing, and the classes offered are of the same space.
    [Fact]
    public async Task ABookedClass_TakesANote_AndIsMoved_ByItsPersonOnly()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var other = await SignInAsync(factory, client);
        using var calendar = await Json(await SendAsync(client, "GET", "/api/me/studios/demo-stand/classes", student.Access));
        var slot = calendar.RootElement.GetProperty("slots").EnumerateArray().First().GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", student.Access, $"{{\"slot_id\":\"{slot}\"}}")).StatusCode);
        var path = $"/api/me/classes/{slot}/booking";

        Assert.Equal(HttpStatusCode.NotFound, (await PutJsonAsync(client, path + "/note", other.Access, "{\"note\":\"чужа\"}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PutJsonAsync(client, path + "/note", student.Access, "{}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PutJsonAsync(client, path + "/note", student.Access, JsonSerializer.Serialize(new { note = new string('я', 501) }))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PutJsonAsync(client, path + "/note", student.Access, "{\"note\":\" Болить коліно \"}")).StatusCode);
        using (var mine = await Json(await SendAsync(client, "GET", path, student.Access)))
        {
            Assert.Equal("Болить коліно", mine.RootElement.GetProperty("note").GetString());
            Assert.True(mine.RootElement.GetProperty("canMove").GetBoolean());
        }

        using (var nobody = await Json(await SendAsync(client, "GET", path + "/move", other.Access)))
            Assert.Empty(nobody.RootElement.EnumerateArray());
        using var classes = await Json(await SendAsync(client, "GET", path + "/move", student.Access));
        var to = classes.RootElement.EnumerateArray().First().GetProperty("slotId").GetGuid();
        Assert.NotEqual(slot, to);

        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(client, path + "/move", student.Access, "{}")).StatusCode);
        Assert.Equal("NotFound", await MoveAsync(other.Access, to));
        Assert.Equal("NotFound", await MoveAsync(student.Access, Guid.NewGuid()));
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "GET", path, student.Access)).StatusCode);

        Assert.Equal("Rescheduled", await MoveAsync(student.Access, to));
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", path, student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "GET", $"/api/me/classes/{to}/booking", student.Access)).StatusCode);

        async Task<string?> MoveAsync(string token, Guid target)
        {
            using var answer = await Json(await PostJsonAsync(client, path + "/move", token, $"{{\"toSlotId\":\"{target}\"}}"));
            return answer.RootElement.GetProperty("outcome").GetString();
        }
    }

    // #13825 — the booked sheet's facts are the caller's own: a class they booked is answered, the same class for another person is not, and a cancelled booking is gone.
    [Fact]
    public async Task ABookedClass_IsToldToItsPersonOnly_UntilItIsCancelled()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var other = await SignInAsync(factory, client);
        using var calendar = await Json(await SendAsync(client, "GET", "/api/me/studios/demo-stand/classes", student.Access));
        var slot = calendar.RootElement.GetProperty("slots").EnumerateArray().First();
        var path = $"/api/me/classes/{slot.GetProperty("id").GetGuid()}/booking";

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", path, student.Access)).StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var stand = (await scope.ServiceProvider.GetRequiredService<ITenantRepository>().FindBySlugAsync("demo-stand", CancellationToken.None))!;
            var places = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Platform.Application.Places.IPlaceCharacteristicsRepository>();
            var place = await places.GetOrCreateAsync(stand.Id, CancellationToken.None);
            place.SetAmenities([FlowOS.Modules.Platform.Domain.Places.PlaceAmenity.Plain("power.generator")], [], "owner", scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow());
            await places.SaveChangesAsync(CancellationToken.None);
        }

        // #13932 — what the hall has is named in the language asked for, before the booking and after it.
        await AssertTheHallIsNamedInBothLanguagesAsync(path[..^"/booking".Length]);
        // #13836 — before the booking the class itself is answered, and there is nothing to come back to.
        using (var open = await Json(await SendAsync(client, "GET", path[..^"/booking".Length], student.Access)))
            Assert.Equal("Book", open.RootElement.GetProperty("action").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", "/api/me/classes/" + Guid.NewGuid(), student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "GET", "/api/me/next-class", student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "DELETE", "/api/me/next-class/" + Guid.NewGuid(), student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", student.Access, $"{{\"slot_id\":\"{slot.GetProperty("id").GetGuid()}\"}}")).StatusCode);

        // #14041 — «Чим допомогти?» offers the class booked by the token's person, and nothing of it to another.
        using (var choice = await Json(await SendAsync(client, "GET", "/api/me/help/choice", student.Access)))
        {
            Assert.Equal(slot.GetProperty("id").GetGuid(), choice.RootElement.GetProperty("next").GetProperty("slotId").GetGuid());
            Assert.True(choice.RootElement.GetProperty("hasClasses").GetBoolean());
        }
        using (var nobody = await Json(await SendAsync(client, "GET", "/api/me/help/choice", other.Access)))
        {
            Assert.Equal(JsonValueKind.Null, nobody.RootElement.GetProperty("next").ValueKind);
            Assert.False(nobody.RootElement.GetProperty("hasClasses").GetBoolean());
        }

        await AssertTheHallIsNamedInBothLanguagesAsync(path);
        using var mine = await Json(await SendAsync(client, "GET", path, student.Access));
        var booked = mine.RootElement;
        Assert.Equal(slot.GetProperty("id").GetGuid(), booked.GetProperty("slotId").GetGuid());
        Assert.NotEqual(string.Empty, booked.GetProperty("title").GetString());
        Assert.NotEqual(string.Empty, booked.GetProperty("spaceName").GetString());
        Assert.True(booked.GetProperty("freeCancelUntilUtc").GetDateTimeOffset() <= booked.GetProperty("startUtc").GetDateTimeOffset());
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", path, other.Access)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "DELETE", "/api/me/bookings/" + booked.GetProperty("bookingId").GetGuid(), student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", path, student.Access)).StatusCode);

        async Task AssertTheHallIsNamedInBothLanguagesAsync(string address)
        {
            using var uk = await JsonInAsync(client, "uk", address, student.Access);
            using var en = await JsonInAsync(client, "en", address, student.Access);
            var (ukrainian, english) = (uk.RootElement.GetProperty("conditions").EnumerateArray().Single().GetString(), en.RootElement.GetProperty("conditions").EnumerateArray().Single().GetString());
            Assert.Contains(ukrainian!, c => c is >= 'а' and <= 'я');
            Assert.All(english!, c => Assert.True(char.IsAscii(c)));
        }
    }

    // #14003 — a plan paid at the space is bought by its person only, once however often the key is pressed, and a plan is never sold under the name of another space.
    [Fact]
    public async Task APlan_IsBoughtByItsPersonOnly_Once_AndUnderItsOwnSpace()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var other = await SignInAsync(factory, client);
        Guid sold, withdrawn, foreign;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var stand = (await scope.ServiceProvider.GetRequiredService<ITenantRepository>().FindBySlugAsync("demo-stand", CancellationToken.None))!;
            var plans = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Memberships.Infrastructure.Persistence.MembershipsDbContext>();
            var (ours, gone, theirs) = (Plan(stand.Id), Plan(stand.Id), Plan(new TenantId(Guid.NewGuid())));
            gone.Deactivate();
            plans.AddRange(ours, gone, theirs);
            await plans.SaveChangesAsync();
            (sold, withdrawn, foreign) = (ours.Id.Value, gone.Id.Value, theirs.Id.Value);
        }

        static string At(Guid plan) => $"/api/me/studios/demo-stand/plans/{plan}";

        foreach (var nothing in new[] { At(foreign), At(Guid.NewGuid()), $"/api/me/studios/no-such-space/plans/{sold}" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", nothing, student.Access)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "POST", nothing + "/purchase", student.Access)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(client, "POST", At(withdrawn) + "/purchase", student.Access)).StatusCode);

        using (var offer = await Json(await SendAsync(client, "GET", At(sold), student.Access)))
        {
            Assert.Equal(sold, offer.RootElement.GetProperty("plan").GetProperty("id").GetGuid());
            Assert.True(offer.RootElement.GetProperty("acceptsAtTheSpace").GetBoolean());
            Assert.Equal(JsonValueKind.Null, offer.RootElement.GetProperty("attempt").ValueKind);
        }

        Guid bought;
        using (var first = await Json(await SendAsync(client, "POST", At(sold) + "/purchase", student.Access)))
            bought = Attempt(first).GetProperty("purchase").GetProperty("id").GetGuid();
        using (var again = await Json(await SendAsync(client, "POST", At(sold) + "/purchase", student.Access)))
            Assert.Equal(bought, Attempt(again).GetProperty("purchase").GetProperty("id").GetGuid());
        using (var read = await Json(await SendAsync(client, "GET", At(sold), student.Access)))
        {
            Assert.Equal(bought, Attempt(read).GetProperty("purchase").GetProperty("id").GetGuid());
            Assert.Equal("Requested", Attempt(read).GetProperty("purchase").GetProperty("status").GetString());
            Assert.False(Attempt(read).GetProperty("cardBegun").GetBoolean());
        }

        using var theirRead = await Json(await SendAsync(client, "GET", At(sold), other.Access));
        Assert.Equal(JsonValueKind.Null, theirRead.RootElement.GetProperty("attempt").ValueKind);

        static JsonElement Attempt(JsonDocument answer) => answer.RootElement.GetProperty("attempt");

        static FlowOS.Modules.Memberships.Domain.Aggregates.MembershipPlan Plan(TenantId tenant) =>
            FlowOS.Modules.Memberships.Domain.Aggregates.MembershipPlan.Create(tenant, "Абонемент 8", 8, false, 30, 240_000);
    }

    // #14019 — the shelf is what anybody sees, an order is the token's person's own and is one however often it is sent, and a space that is closed or another's product gives nothing.
    [Fact]
    public async Task TheShopOfASpace_IsRead_AndOrderedFrom_ByTheTokensPersonOnly_Once()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync(("Release:Platform:ProLimits", "true"));
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var other = await SignInAsync(factory, client);
        Guid mat, foreign;
        TenantId stand;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            stand = (await scope.ServiceProvider.GetRequiredService<ITenantRepository>().FindBySlugAsync("demo-stand", CancellationToken.None))!.Id;
            var shop = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Shop.Infrastructure.Persistence.ShopDbContext>();
            var ours = FlowOS.Modules.Shop.Domain.Aggregates.Product.Create(stand, "Килимок", "Equipment", 85_000, 3);
            var theirs = FlowOS.Modules.Shop.Domain.Aggregates.Product.Create(new TenantId(Guid.NewGuid()), "Чужий", "Equipment", 85_000, 3);
            shop.AddRange(ours, theirs);
            await shop.SaveChangesAsync();
            (mat, foreign) = (ours.Id.Value, theirs.Id.Value);
        }

        const string Shop = "/api/me/studios/demo-stand/shop";
        foreach (var (method, path) in new[] { ("GET", Shop), ("GET", Shop + "/terms"), ("PUT", $"{Shop}/orders/{Guid.NewGuid()}") })
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), path))).StatusCode);

        using (var shelf = await Json(await SendAsync(client, "GET", Shop, student.Access)))
        {
            var product = shelf.RootElement.GetProperty("products").EnumerateArray().Single(p => p.GetProperty("id").GetGuid() == mat);
            Assert.Equal(3, product.GetProperty("stockCount").GetInt32());
            Assert.Equal(JsonValueKind.Null, product.GetProperty("lowStockThreshold").ValueKind);
            Assert.DoesNotContain(shelf.RootElement.GetProperty("products").EnumerateArray(), p => p.GetProperty("id").GetGuid() == foreign);
        }

        var order = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.BadRequest, (await OrderAsync(student.Access, order, mat, 0, 85_000)).StatusCode);
        foreach (var (product, quantity, price) in new[] { (foreign, 1, 85_000), (mat, 4, 85_000), (mat, 1, 1) })
            Assert.Equal(HttpStatusCode.Conflict, (await OrderAsync(student.Access, order, product, quantity, price)).StatusCode);
        for (var press = 0; press < 2; press++)
        {
            using var placed = await Json(await OrderAsync(student.Access, order, mat, 3, 85_000));
            Assert.Equal(255_000, placed.RootElement.GetProperty("placed").GetProperty("totalKopecks").GetInt64());
        }

        Assert.Equal(HttpStatusCode.Conflict, (await OrderAsync(other.Access, order, mat, 3, 85_000)).StatusCode);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var shop = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Shop.Infrastructure.Persistence.ShopDbContext>();
            var orders = await shop.Orders.AsNoTracking().ToListAsync();
            Assert.Equal(order, Assert.Single(orders, o => o.LineItems.Any(l => l.ProductName == "Килимок")).Id.Value);
            var platform = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Platform.Infrastructure.Persistence.PlatformDbContext>();
            (await platform.Tenants.SingleAsync(t => t.Id == stand)).Suspend("test", "Closed by the test of the shop.", DateTimeOffset.UnixEpoch);
            await platform.SaveChangesAsync();
        }

        foreach (var nothing in new[] { Shop, Shop + "/terms", "/api/me/studios/no-such-space/shop" })
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", nothing, student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await OrderAsync(student.Access, Guid.NewGuid(), mat, 1, 85_000)).StatusCode);

        Task<HttpResponseMessage> OrderAsync(string access, Guid name, Guid product, int quantity, long price)
        {
            var request = new HttpRequestMessage(HttpMethod.Put, $"{Shop}/orders/{name}") { Content = System.Net.Http.Json.JsonContent.Create(new { productId = product, quantity, shownPriceKopecks = price }) };
            request.Headers.Authorization = new("Bearer", access);
            return client.SendAsync(request);
        }
    }


    // #14024 — a gift is activated by the person of the token, once; to anybody else it is then a spent gift, and a code no gift has is told apart from nothing else.
    [Fact]
    public async Task AGift_IsActivatedByThePersonOfTheToken_Once()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var other = await SignInAsync(factory, client);
        var at = "/api/me/gift/" + await SellAGiftAsync(factory);

        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, "GET", at, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, "POST", at + "/activation", null)).StatusCode);
        foreach (var nothing in new[] { "/api/me/gift/not-a-code", "/api/me/gift/" + FlowOS.Modules.Memberships.Domain.ValueObjects.GiftCode.New().Value })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", nothing, student.Access)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "POST", nothing + "/activation", student.Access)).StatusCode);
        }

        Assert.Equal("Offer", await ViewAsync("GET", at, student));
        Assert.Equal("Activated", await ViewAsync("POST", at + "/activation", student));
        Assert.Equal("Mine", await ViewAsync("POST", at + "/activation", student));
        Assert.Equal("Mine", await ViewAsync("GET", at, student));
        Assert.Equal("Taken", await ViewAsync("GET", at, other));
        Assert.Equal("Taken", await ViewAsync("POST", at + "/activation", other));

        async Task<string?> ViewAsync(string method, string path, Shell person)
        {
            using var sheet = await Json(await SendAsync(client, method, path, person.Access));
            Assert.Equal("demo-stand", sheet.RootElement.GetProperty("gift").GetProperty("studioSlug").GetString());
            return sheet.RootElement.GetProperty("view").GetString();
        }
    }

    // #14024 — looks and presses spend one count, and past it nothing is said about the code: a gift that exists and one that does not are refused alike.
    [Fact]
    public async Task TooManyGiftLinks_AreRefused_WhetherOrNotTheGiftExists()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync(("RateLimiting:GiftLink:LookupPerIpPermitLimit", "2"));
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var at = "/api/me/gift/" + await SellAGiftAsync(factory);

        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "GET", at, student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "POST", "/api/me/gift/not-a-code/activation", student.Access)).StatusCode);

        foreach (var (method, path) in new[] { ("GET", at), ("POST", at + "/activation"), ("GET", "/api/me/gift/not-a-code") })
        {
            var refused = await SendAsync(client, method, path, student.Access);
            Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
            using var body = await Json(refused);
            Assert.Equal("gift_lookups_spent", body.RootElement.GetProperty("error").GetString());
        }
    }

    // #14077 — the link ties the person of the access token to the teacher, once; to the next one it is an accepted invitation, and the teacher cannot accept their own.
    [Fact]
    public async Task ATeachersInvitation_IsAcceptedByThePersonOfTheToken_Once()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var teacher = await SignInAsync(factory, client);
        var student = await SignInAsync(factory, client);
        var late = await SignInAsync(factory, client);
        var at = "/api/me/invite/" + await InviteAStudentAsync(factory, teacher.UserId);

        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, "GET", at, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, "POST", at + "/acceptance", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", "/api/me/invite/nobody-sent-this", student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "POST", "/api/me/invite/nobody-sent-this/acceptance", student.Access)).StatusCode);

        var own = await SendAsync(client, "POST", at + "/acceptance", teacher.Access);
        Assert.Equal((HttpStatusCode.Conflict, "relationships.self_edge_forbidden"), (own.StatusCode, (await Json(own)).RootElement.GetProperty("error").GetString()));

        Assert.Equal(("Pending", false), await StateAsync("GET", at, student));
        Assert.Equal(("Accepted", true), await StateAsync("POST", at + "/acceptance", student));
        Assert.Equal(("Accepted", false), await StateAsync("POST", at + "/acceptance", late));

        await using var scope = factory.Services.CreateAsyncScope();
        var edges = scope.ServiceProvider.GetRequiredService<IEdgeRepository>();
        Assert.NotNull(await edges.FindTeacherEdgeAsync(new PlatformActorId(teacher.UserId), new PlatformActorId(student.UserId), CancellationToken.None));
        Assert.Null(await edges.FindTeacherEdgeAsync(new PlatformActorId(teacher.UserId), new PlatformActorId(late.UserId), CancellationToken.None));

        async Task<(string?, bool)> StateAsync(string method, string path, Shell person)
        {
            using var landing = await Json(await SendAsync(client, method, path, person.Access));
            Assert.Equal("Teacher", landing.RootElement.GetProperty("kind").GetString());
            return (landing.RootElement.GetProperty("state").GetString(), landing.RootElement.GetProperty("byThisPress").GetBoolean());
        }
    }

    // #14077 — looks and presses spend the count of the site's page, and past it nothing is said about the link.
    [Fact]
    public async Task TooManyInvitations_AreRefused_WithoutSayingWhetherTheLinkExists()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync(("RateLimiting:TeacherInvitation:LookupPerIpPermitLimit", "1"));
        var client = factory.CreateClient();
        var person = await SignInAsync(factory, client);

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", "/api/me/invite/nobody-sent-this", person.Access)).StatusCode);

        foreach (var (method, path) in new[] { ("GET", "/api/me/invite/nobody-sent-this"), ("POST", "/api/me/invite/nobody-sent-this/acceptance") })
        {
            var refused = await SendAsync(client, method, path, person.Access);
            Assert.Equal((HttpStatusCode.TooManyRequests, "invitation_lookups_spent"), (refused.StatusCode, (await Json(refused)).RootElement.GetProperty("error").GetString()));
        }
    }

    private static async Task<string> InviteAStudentAsync(FirstPartyHost factory, Guid teacher)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var invitations = scope.ServiceProvider.GetRequiredService<ITeacherStudentInvitationRepository>();
        var invitation = TeacherStudentInvitation.Issue(new PlatformActorId(teacher), "Марія", "maria@example.com", scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow());
        await invitations.AddAsync(invitation, CancellationToken.None);
        await invitations.SaveChangesAsync(CancellationToken.None);
        return invitation.Token.Value;
    }

    private static async Task<string> SellAGiftAsync(FirstPartyHost factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var stand = (await scope.ServiceProvider.GetRequiredService<ITenantRepository>().FindBySlugAsync("demo-stand", CancellationToken.None))!;
        var db = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Memberships.Infrastructure.Persistence.MembershipsDbContext>();
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
        var buyer = new PlatformActorId(Guid.NewGuid());
        var plan = FlowOS.Modules.Memberships.Domain.Aggregates.MembershipPlan.Create(stand.Id, "Абонемент 8", 8, false, 30, 240_000, giftValidMonths: 6);
        var purchase = FlowOS.Modules.Memberships.Domain.Aggregates.MembershipPurchase.RequestGift(
            plan, FlowOS.Modules.Memberships.Domain.ValueObjects.MembershipClientId.New(), buyer, "Марія", "Більше руху", now);
        var code = FlowOS.Modules.Memberships.Domain.ValueObjects.GiftCode.New();
        db.AddRange(plan, purchase);
        db.Add(purchase.IssueGift(code, now, TimeZoneInfo.Utc, now, buyer));
        await db.SaveChangesAsync();
        return code.Value;
    }

    // #14033 — a gift is bought by the token's person and read by them only. The stand has no Pro and takes no card, so the payment is refused and the purchase stays unpaid.
    [Fact]
    public async Task AGift_IsToldToItsBuyerOnly_AndAPlanNotSoldAsOneIsRefused()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync(("Release:Memberships:Gift", "true"));
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var other = await SignInAsync(factory, client);
        Guid plain, gift;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var stand = (await scope.ServiceProvider.GetRequiredService<ITenantRepository>().FindBySlugAsync("demo-stand", CancellationToken.None))!;
            var plans = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Memberships.Infrastructure.Persistence.MembershipsDbContext>();
            var (ordinary, giftable) = (Plan(stand.Id, null), Plan(stand.Id, 6));
            plans.AddRange(ordinary, giftable);
            await plans.SaveChangesAsync();
            (plain, gift) = (ordinary.Id.Value, giftable.Id.Value);
        }

        static string At(Guid plan) => $"/api/me/studios/demo-stand/plans/{plan}/gift";
        const string Words = "{\"recipientName\":\"Оля\",\"wish\":\"Вітаю\"}";

        Assert.Equal("membership.plan_not_giftable", await RefusalAsync(At(plain), Words, HttpStatusCode.Conflict));
        Assert.Equal("gift.recipient_name_invalid", await RefusalAsync(At(gift), "{\"recipientName\":\" \"}", HttpStatusCode.Conflict));
        Assert.Equal("invalid_request", await RefusalAsync(At(gift), "not json", HttpStatusCode.BadRequest));
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, "POST", At(gift), student.Access)).StatusCode);
        Assert.Equal("not_found", await RefusalAsync(At(Guid.NewGuid()), Words, HttpStatusCode.NotFound));
        Assert.Equal("platform.pro_required", await RefusalAsync(At(gift), Words, HttpStatusCode.Conflict));

        Guid bought;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var purchases = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Memberships.Infrastructure.Persistence.MembershipsDbContext>();
            bought = (await purchases.Set<FlowOS.Modules.Memberships.Domain.Aggregates.MembershipPurchase>().ToListAsync()).Single(p => p.PlanId.Value == gift).Id.Value;
        }

        using (var mine = await Json(await SendAsync(client, "GET", $"{At(gift)}/{bought}", student.Access)))
        {
            Assert.Equal("Оля", mine.RootElement.GetProperty("purchase").GetProperty("gift").GetProperty("recipientName").GetString());
            Assert.False(mine.RootElement.GetProperty("cardBegun").GetBoolean());
            Assert.Equal(JsonValueKind.Null, mine.RootElement.GetProperty("code").ValueKind);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", $"{At(gift)}/{bought}", other.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", $"{At(plain)}/{bought}", student.Access)).StatusCode);

        async Task<string?> RefusalAsync(string path, string body, HttpStatusCode status)
        {
            var answer = await PostJsonAsync(client, path, student.Access, body);
            Assert.Equal(status, answer.StatusCode);
            using var read = await Json(answer);
            return read.RootElement.GetProperty("error").GetString();
        }

        static FlowOS.Modules.Memberships.Domain.Aggregates.MembershipPlan Plan(TenantId tenant, int? months) =>
            FlowOS.Modules.Memberships.Domain.Aggregates.MembershipPlan.Create(tenant, "Абонемент 8", 8, false, 30, 240_000, giftValidMonths: months);
    }

    // #14051 — a teacher's plan is ordered by the token's person, once under one name, and told to them only.
    [Theory]
    [InlineData("true")]
    [InlineData("false")]
    public async Task ATeachersGift_IsOrderedOnce_AndToldToItsBuyerOnly(string on)
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync(("Release:Memberships:TeacherGift", on));
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var teacher = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);
        var other = await SignInAsync(factory, client);
        string slug;
        Guid plain, sold;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var actor = new PlatformActorId(teacher.UserId);
            var people = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Practitioner.Infrastructure.Persistence.PractitionerDbContext>();
            var profile = await people.Set<FlowOS.Modules.Practitioner.Domain.Aggregates.PractitionerProfile>().SingleAsync(p => p.ActorId == actor);
            if (!profile.IsLinkable)
                profile.Activate();
            slug = profile.Slug.Value;
            await people.SaveChangesAsync();

            var plans = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Memberships.Infrastructure.Persistence.MembershipsDbContext>();
            var at = new DateTimeOffset(2027, 1, 4, 9, 0, 0, TimeSpan.Zero);
            var ordinary = FlowOS.Modules.Memberships.Domain.Aggregates.TeacherMembershipPlan.Create(actor, "Пакет", 4, false, 30, 80_000, at);
            var giftable = FlowOS.Modules.Memberships.Domain.Aggregates.TeacherMembershipPlan.Create(actor, "Подарунковий", 4, false, 30, 80_000, at);
            giftable.SetGiftOffer(6, at);
            plans.AddRange(ordinary, giftable);
            await plans.SaveChangesAsync();
            (plain, sold) = (ordinary.Id.Value, giftable.Id.Value);
        }

        string At(Guid plan, string by = "") => $"/api/me/catalogue/teachers/{(by.Length > 0 ? by : slug)}/plans/{plan}/gift";
        const string Words = "{\"recipientName\":\"Оля\",\"wish\":\"Вітаю\"}";
        var order = Guid.CreateVersion7();

        if (on == "false")
        {
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", At(sold), student.Access)).StatusCode);
            Assert.Equal("membership.plan_not_giftable", await RefusalAsync($"{At(sold)}/{order}", Words, student.Access, HttpStatusCode.Conflict));
            return;
        }

        using (var offer = await Json(await SendAsync(client, "GET", At(sold), student.Access)))
        {
            Assert.Equal(teacher.UserId, offer.RootElement.GetProperty("teacherId").GetGuid());
            Assert.Equal(80_000, offer.RootElement.GetProperty("plan").GetProperty("priceKopecks").GetInt64());
            Assert.Equal(JsonValueKind.Null, offer.RootElement.GetProperty("order").ValueKind);
        }

        using (var page = await Json(await SendAsync(client, "GET", $"/api/me/catalogue/teachers/{slug}", student.Access)))
            Assert.Equal(sold, Assert.Single(page.RootElement.GetProperty("gifts").EnumerateArray()).GetProperty("id").GetGuid());

        foreach (var nothing in new[] { At(plain), At(Guid.NewGuid()), At(sold, "nobody-has-this"), $"{At(plain)}/{order}" })
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", nothing, student.Access)).StatusCode);

        Assert.Equal("membership.plan_not_giftable", await RefusalAsync($"{At(plain)}/{order}", Words, student.Access, HttpStatusCode.Conflict));
        Assert.Equal("gift.recipient_name_invalid", await RefusalAsync($"{At(sold)}/{order}", "{\"recipientName\":\" \"}", student.Access, HttpStatusCode.Conflict));
        Assert.Equal("membership.sale_to_self", await RefusalAsync($"{At(sold)}/{order}", Words, teacher.Access, HttpStatusCode.Conflict));
        Assert.Equal("invalid_request", await RefusalAsync($"{At(sold)}/{order}", "not json", student.Access, HttpStatusCode.BadRequest));
        Assert.Equal("invalid_request", await RefusalAsync($"{At(sold)}/{Guid.Empty}", Words, student.Access, HttpStatusCode.BadRequest));
        Assert.Equal("not_found", await RefusalAsync($"{At(sold, "nobody-has-this")}/{order}", Words, student.Access, HttpStatusCode.NotFound));

        for (var press = 0; press < 2; press++)
        {
            var answer = await PutJsonAsync(client, $"{At(sold)}/{order}", student.Access, Words);
            Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
            using var placed = await Json(answer);
            Assert.Equal(order, placed.RootElement.GetProperty("id").GetGuid());
        }

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var stored = await scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Memberships.Infrastructure.Persistence.MembershipsDbContext>()
                .Set<FlowOS.Modules.Memberships.Domain.Aggregates.TeacherGiftOrder>().ToListAsync();
            Assert.Equal((order, student.UserId), (Assert.Single(stored).Id.Value, stored[0].Buyer.Value));
        }

        using (var mine = await Json(await SendAsync(client, "GET", $"{At(sold)}/{order}", student.Access)))
        {
            Assert.Equal("Оля", mine.RootElement.GetProperty("order").GetProperty("recipientName").GetString());
            Assert.Equal(JsonValueKind.Null, mine.RootElement.GetProperty("order").GetProperty("giftCode").ValueKind);
        }

        using (var theirs = await Json(await SendAsync(client, "GET", $"{At(sold)}/{order}", other.Access)))
            Assert.Equal(JsonValueKind.Null, theirs.RootElement.GetProperty("order").ValueKind);

        async Task<string?> RefusalAsync(string path, string body, string access, HttpStatusCode status)
        {
            var answer = await PutJsonAsync(client, path, access, body);
            Assert.Equal(status, answer.StatusCode);
            using var read = await Json(answer);
            return read.RootElement.GetProperty("error").GetString();
        }
    }

    private static async Task<JsonDocument> JsonInAsync(HttpClient client, string language, string path, string access)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new("Bearer", access);
        request.Headers.AcceptLanguage.ParseAdd(language);
        return await Json(await client.SendAsync(request));
    }

    // #13850 — «Події» are the token's own: what another person marks, hides or reads leaves them as they were. The booking's event is written by the host's own outbox worker, so the test waits for it.
    [Fact]
    public async Task TheEvents_AreReadMarkedAndHidden_ByTheirPersonOnly()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var other = await SignInAsync(factory, client);
        using var calendar = await Json(await SendAsync(client, "GET", "/api/me/studios/demo-stand/classes", student.Access));
        var slotId = calendar.RootElement.GetProperty("slots").EnumerateArray().First().GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", student.Access, $"{{\"slot_id\":\"{slotId}\"}}")).StatusCode);

        for (var i = 0; i < 60 && await CountAsync(student.Access) == 0; i++)
            await Task.Delay(500);
        var before = await ListAsync(student.Access);
        var told = before.First(e => e.GetProperty("kind").GetString() == "Notification" && !e.GetProperty("isRead").GetBoolean());
        var id = told.GetProperty("id").GetGuid();
        Assert.Equal($"/me/event/{slotId}", told.GetProperty("detail").GetProperty("targetHref").GetString());

        Assert.DoesNotContain(await ListAsync(other.Access), e => e.GetProperty("id").GetGuid() == id);
        await TellAsync("POST", $"/api/me/events/{id}/read", other.Access);
        await TellAsync("POST", "/api/me/events/read", other.Access);
        await TellAsync("DELETE", $"/api/me/events/{id}", other.Access);
        Assert.Contains(await ListAsync(student.Access), e => e.GetProperty("id").GetGuid() == id && !e.GetProperty("isRead").GetBoolean());

        await TellAsync("POST", $"/api/me/events/{id}/read", student.Access);
        Assert.Contains(await ListAsync(student.Access), e => e.GetProperty("id").GetGuid() == id && e.GetProperty("isRead").GetBoolean());
        await TellAsync("DELETE", $"/api/me/events/{id}", student.Access);
        Assert.DoesNotContain(await ListAsync(student.Access), e => e.GetProperty("id").GetGuid() == id);

        async Task<int> CountAsync(string token)
        {
            using var count = await Json(await SendAsync(client, "GET", "/api/me/events/unread", token));
            return count.RootElement.GetProperty("count").GetInt32();
        }

        async Task<List<JsonElement>> ListAsync(string token)
        {
            using var list = await Json(await SendAsync(client, "GET", "/api/me/events", token));
            return [.. list.RootElement.EnumerateArray().Select(e => e.Clone())];
        }

        async Task TellAsync(string method, string path, string token) =>
            Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, method, path, token)).StatusCode);
    }

    // The words are the server's, so the caller says in which language.
    [Theory]
    [InlineData("uk")]
    [InlineData("en")]
    public async Task TheEvents_AreInTheLanguageAskedFor(string language)
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        using var calendar = await Json(await SendAsync(client, "GET", "/api/me/studios/demo-stand/classes", student.Access));
        var slotId = calendar.RootElement.GetProperty("slots").EnumerateArray().First().GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", student.Access, $"{{\"slot_id\":\"{slotId}\"}}")).StatusCode);

        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd(language);
        JsonElement? detail = null;
        for (var i = 0; i < 60 && detail is null; i++)
        {
            using var list = await Json(await SendAsync(client, "GET", "/api/me/events", student.Access));
            detail = list.RootElement.EnumerateArray().Where(e => e.GetProperty("detail").ValueKind == JsonValueKind.Object).Select(e => (JsonElement?)e.GetProperty("detail").Clone()).FirstOrDefault();
            if (detail is null)
                await Task.Delay(500);
        }

        Assert.StartsWith(language == "uk" ? "Подія · " : "Event · ", detail!.Value.GetProperty("when").GetString(), StringComparison.Ordinal);
    }

    // #13856 — «Потребує дії» is the token's own, in the language asked for: a booking that owes money is a row for the person who made it and for nobody else.
    [Theory]
    [InlineData("uk", "Профіль")]
    [InlineData("en", "Profile")]
    public async Task TheActions_AreTheTokensOwn_InTheLanguageAskedFor(string language, string profile)
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        await TakeCardsAsync(factory);
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var other = await SignInAsync(factory, client);
        using var calendar = await Json(await SendAsync(client, "GET", "/api/me/studios/demo-stand/classes", student.Access));
        var slotId = calendar.RootElement.GetProperty("slots").EnumerateArray().First().GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", student.Access, $"{{\"slot_id\":\"{slotId}\"}}")).StatusCode);
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd(language);

        // The order of a new booking is opened a moment after it.
        var hers = await ActionsAsync(client, student.Access);
        for (var i = 0; i < 60 && !hers.Any(a => a.GetProperty("classId").ValueKind == JsonValueKind.String); i++)
        {
            await Task.Delay(500);
            hers = await ActionsAsync(client, student.Access);
        }

        using var theirs = await Json(await SendAsync(client, "GET", "/api/me/actions", other.Access));

        Assert.Contains(hers, a => a.GetProperty("classId").ValueKind == JsonValueKind.String && a.GetProperty("classId").GetGuid() == slotId);
        Assert.Contains(hers, a => a.GetProperty("kind").GetString() == "Profile" && a.GetProperty("name").GetString() == profile);
        Assert.DoesNotContain(theirs.RootElement.EnumerateArray(), a => a.GetProperty("classId").ValueKind == JsonValueKind.String);
    }

    // The stand's own key is a declared placeholder, so its classes are paid at the place and ask nobody to pay; a made-up pair is never sent anywhere here.
    private static async Task TakeCardsAsync(FirstPartyHost factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var studio = await scope.ServiceProvider.GetRequiredService<ITenantRepository>().FindBySlugAsync("demo-stand", CancellationToken.None);
        await scope.ServiceProvider.GetRequiredService<RotatePaymentProviderCredentialHandler>().HandleAsync(
            new RotatePaymentProviderCredentialCommand(ConnectionOwner.Studio(studio!.Id), PaymentProvider.LiqPay, LiqPayCredential.Create("made-up-private", "made-up-public").Encode()),
            CancellationToken.None);
    }

    private static async Task<IReadOnlyList<JsonElement>> ActionsAsync(HttpClient client, string token)
    {
        using var answer = await Json(await SendAsync(client, "GET", "/api/me/actions", token));
        return [.. answer.RootElement.EnumerateArray().Select(a => a.Clone())];
    }

    // #13864 — the question about a finished class is asked of those who were there: another person neither reads it nor answers it, and their attempts leave the student's own question open.
    [Fact]
    public async Task HowItWent_IsAnsweredByTheOneWhoWasThere_AndByNobodyElse()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client);
        var other = await SignInAsync(factory, client);
        var teacher = Guid.NewGuid();
        var question = "/api/me/reflections/" + await FinishAClassAsync(factory, student.UserId, teacher);
        var choice = $"{{\"subject\":\"{teacher}\",\"edgeKind\":\"Teacher\",\"sentiment\":\"Strengthened\"}}";

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", question, other.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await PostJsonAsync(client, question + "/signals", other.Access, choice)).StatusCode);
        using (var presence = await Json(await SendAsync(client, "POST", question + "/presence", other.Access)))
            Assert.NotEqual("Confirmed", presence.RootElement.GetProperty("outcome").GetString());
        await SendAsync(client, "POST", question + "/finish", other.Access);

        using (var asked = await Json(await SendAsync(client, "GET", question, student.Access)))
        {
            Assert.Equal("Settled", asked.RootElement.GetProperty("presence").GetString());
            Assert.Contains(asked.RootElement.GetProperty("edges").EnumerateArray(), e => e.GetProperty("subject").GetGuid() == teacher && e.GetProperty("edgeKind").GetString() == "Teacher");
        }

        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(client, question + "/signals", student.Access, "{\"edgeKind\":\"Teacher\"}")).StatusCode);
        var self = $"{{\"subject\":\"{student.UserId}\",\"edgeKind\":\"Student\",\"sentiment\":\"Strengthened\"}}";
        Assert.Equal(HttpStatusCode.Conflict, (await PostJsonAsync(client, question + "/signals", student.Access, self)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PostJsonAsync(client, question + "/signals", student.Access, choice)).StatusCode);
        var again = await PostJsonAsync(client, question + "/signals", student.Access, choice);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        using (var word = await Json(again))
            Assert.Equal("already_answered", word.RootElement.GetProperty("error").GetString());

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "POST", question + "/finish", student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "POST", question + "/finish", student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", question, student.Access)).StatusCode);
        using var credit = await Json(await SendAsync(client, "GET", question + "/credit", student.Access));
        Assert.Equal(JsonValueKind.Array, credit.RootElement.GetProperty("badges").ValueKind);
    }

    // #14071 — the class of a teacher with no space: booked by the token's person in one press, on their list and nobody else's (#14076), and cancelled from there. A draft is no class to book.
    [Fact]
    public async Task AClassWithNoSpace_IsBooked_Listed_AndCancelled()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client);
        var other = await SignInAsync(factory, client);
        var (open, draft) = (await ATeachersClassAsync(factory, published: true), await ATeachersClassAsync(factory, published: false));

        using (var class_ = await Json(await SendAsync(client, "GET", "/api/me/classes/" + open, student.Access)))
            Assert.Equal(("Book", "AtThePlace", "Стрийський парк"), (class_.RootElement.GetProperty("action").GetString(), class_.RootElement.GetProperty("payment").GetString(), class_.RootElement.GetProperty("address").GetString()));
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", "/api/me/classes/" + draft, student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(client, "/api/me/bookings", student.Access, $$"""{"slot_id":"{{draft}}"}""")).StatusCode);

        // The second press is told the seat is theirs, and makes no second booking.
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", student.Access, $$"""{"slot_id":"{{open}}"}""")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", student.Access, $$"""{"slot_id":"{{open}}"}""")).StatusCode);

        using var mine = await Json(await SendAsync(client, "GET", "/api/me/bookings", student.Access));
        var row = Assert.Single(mine.RootElement.EnumerateArray().ToList());
        Assert.Equal(open, row.GetProperty("slotId").GetGuid());
        using (var theirs = await Json(await SendAsync(client, "GET", "/api/me/bookings", other.Access)))
            Assert.Equal(0, theirs.RootElement.GetArrayLength());

        var booking = "/api/me/bookings/" + row.GetProperty("bookingId").GetGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "DELETE", booking, other.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "DELETE", booking, student.Access)).StatusCode);
        using var after = await Json(await SendAsync(client, "GET", "/api/me/bookings", student.Access));
        Assert.Equal(0, after.RootElement.GetArrayLength());
    }

    // #14073 — the queue of a full class and the seat held when a place frees up: the token's person's own, once however often it is pressed, and nobody else's to leave or decline.
    [Fact]
    public async Task AFullClass_IsQueuedFor_AndTheSeatHeldIsTakenOrDeclined()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var (holder, other) = (await SignInAsync(factory, client), await SignInAsync(factory, client));
        var slot = await ASpacesClassForOneAsync(factory);
        var (path, book) = ("/api/me/classes/" + slot, $$"""{"slot_id":"{{slot}}"}""");

        // Not full yet, so there is no queue.
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, "POST", path + "/queue", student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "POST", $"/api/me/classes/{Guid.NewGuid()}/queue", student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", holder.Access, book)).StatusCode);

        var entry = await JoinAsync(student.Access, 1);
        Assert.Equal(entry, await JoinAsync(student.Access, 1));
        await JoinAsync(other.Access, 2);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "DELETE", "/api/me/queue/" + entry, other.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "DELETE", "/api/me/queue/" + entry, student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "DELETE", "/api/me/queue/" + entry, student.Access)).StatusCode);
        await JoinAsync(student.Access, 2);

        // The place frees up: it is held for the first in the queue, who declines it, and then for the second, who takes it.
        using (var mine = await Json(await SendAsync(client, "GET", path + "/booking", holder.Access)))
            Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "DELETE", "/api/me/bookings/" + mine.RootElement.GetProperty("bookingId").GetGuid(), holder.Access)).StatusCode);
        var offered = await OfferAsync(other.Access);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "DELETE", $"{path}/offer/{offered}", student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "DELETE", $"{path}/offer/{offered}", other.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "DELETE", $"{path}/offer/{offered}", other.Access)).StatusCode);

        var held = await OfferAsync(student.Access);
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", student.Access, book)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", student.Access, book)).StatusCode);
        // Answered by the booking: there is no offer left to decline or to hand on.
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "DELETE", $"{path}/offer/{held}", student.Access)).StatusCode);
        using var list = await Json(await SendAsync(client, "GET", "/api/me/bookings", student.Access));
        Assert.Single(list.RootElement.EnumerateArray().ToList(), b => b.GetProperty("slotId").GetGuid() == slot);

        async Task<Guid> JoinAsync(string token, int place)
        {
            Assert.Equal(HttpStatusCode.Accepted, (await SendAsync(client, "POST", path + "/queue", token)).StatusCode);
            using var open = await Json(await SendAsync(client, "GET", path, token));
            Assert.Equal("Waiting", open.RootElement.GetProperty("action").GetString());
            var queue = open.RootElement.GetProperty("queue");
            Assert.Equal(place, queue.GetProperty("place").GetInt32());
            return queue.GetProperty("entryId").GetGuid();
        }

        async Task<Guid> OfferAsync(string token)
        {
            // The cancelled booking's event is handed on by the outbox, whose worker does not run in this host.
            await using (var scope = factory.Services.CreateAsyncScope())
                await scope.ServiceProvider.GetRequiredService<FlowOS.BuildingBlocks.Infrastructure.Outbox.OutboxDrainer>().DrainAsync(100, CancellationToken.None);

            using var open = await Json(await SendAsync(client, "GET", path, token));
            Assert.Equal("TakeSeat", open.RootElement.GetProperty("action").GetString());
            return open.RootElement.GetProperty("offer").GetProperty("entryId").GetGuid();
        }
    }

    private static async Task<Guid> ASpacesClassForOneAsync(FirstPartyHost factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var space = (await scope.ServiceProvider.GetRequiredService<ITenantRepository>().FindBySlugAsync("demo-stand", CancellationToken.None))!;
        var start = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().AddDays(5);
        var slot = FlowOS.Modules.Scheduling.Domain.Entities.ScheduleSlot.Create(
            space.Id, "Мала група", new FlowOS.Modules.Scheduling.Domain.ValueObjects.TimeRange(start, start.AddHours(1)), capacity: 1, discipline: "hatha-yoga", hallId: null, priceKopecks: null);
        slot.OpenBooking();
        var slots = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Scheduling.Application.Queries.IScheduleSlotRepository>();
        await slots.AddAsync(slot, CancellationToken.None);
        await slots.SaveChangesAsync(CancellationToken.None);
        return slot.Id.Value;
    }

    // #14075 — a hybrid class with no space keeps the way of attending the person picked: online is taken while the hall is full.
    [Fact]
    public async Task AHybridClassWithNoSpace_IsBookedOnline_WhileTheHallIsFull()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client);
        var other = await SignInAsync(factory, client);
        var slotId = await ATeachersClassAsync(factory, published: true);
        using (var scope = factory.Services.CreateScope())
        {
            var schedule = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Scheduling.Infrastructure.Persistence.SchedulingDbContext>();
            Assert.Equal(1, await schedule.Database.ExecuteSqlAsync($"UPDATE scheduling.schedule_slots SET format = 'Hybrid', capacity = 1, meeting_link = 'https://meet.google.com/abc-defg-hij' WHERE id = {slotId}"));
        }

        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", other.Access, $$"""{"slot_id":"{{slotId}}","attendance":"InPerson"}""")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", student.Access, $$"""{"slot_id":"{{slotId}}","attendance":"Online"}""")).StatusCode);

        using var after = factory.Services.CreateScope();
        var bookings = after.ServiceProvider.GetRequiredService<FlowOS.Modules.Booking.Infrastructure.Persistence.BookingDbContext>();
        var kept = await bookings.Database.SqlQuery<int>($"SELECT attendance_mode AS \"Value\" FROM booking.bookings WHERE slot_id = {slotId} ORDER BY attendance_mode").ToListAsync();
        Assert.Equal([(int)FlowOS.Modules.Booking.Domain.ValueObjects.AttendanceMode.InPerson, (int)FlowOS.Modules.Booking.Domain.ValueObjects.AttendanceMode.Online], kept.Order());
    }

    private static async Task<Guid> ATeachersClassAsync(FirstPartyHost factory, bool published)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var start = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().AddDays(5);
        var slot = FlowOS.Modules.Scheduling.Domain.Entities.ScheduleSlot.Create(
            tenantId: null, "Йога в парку", new FlowOS.Modules.Scheduling.Domain.ValueObjects.TimeRange(start, start.AddHours(1)), capacity: 5, discipline: "hatha-yoga", hallId: null, priceKopecks: 35_000,
            location: "Стрийський парк", ownedBy: FlowOS.Modules.Scheduling.Domain.ValueObjects.SlotOwner.Practitioner(new PlatformActorId(Guid.NewGuid())));
        if (published)
            slot.OpenBooking();
        // A class led by a person is shown to nobody until it is known who is hidden.
        await scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Scheduling.Application.Hiding.IHiddenActorProjection>().MarkSeededAsync(CancellationToken.None);
        var slots = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Scheduling.Application.Queries.IScheduleSlotRepository>();
        await slots.AddAsync(slot, CancellationToken.None);
        await slots.SaveChangesAsync(CancellationToken.None);
        return slot.Id.Value;
    }

    private static async Task<Guid> FinishAClassAsync(FirstPartyHost factory, Guid student, Guid teacher)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var host = TrustSubjectRef.From(PlatformActorId.New());
        var occurrence = ActOccurrence.Open(TenantId.New(), SlotId.New(), host, scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow());
        occurrence.RecordTeacherPresent(TrustSubjectRef.From(new PlatformActorId(teacher)), host);
        occurrence.RecordStudentPresent(TrustSubjectRef.From(new PlatformActorId(student)), host, CommitKind.Booked);
        occurrence.SealOnTimeout(scope.ServiceProvider.GetRequiredService<IPresenceProof>());
        var occurrences = scope.ServiceProvider.GetRequiredService<IActOccurrenceRepository>();
        await occurrences.AddAsync(occurrence, CancellationToken.None);
        await occurrences.SaveChangesAsync(CancellationToken.None);
        return occurrence.Id.Value;
    }

    // #13874 — a class a person books stands in their own calendar and in nobody else's; who leads and hosts classes is told apart from who only comes to them.
    // #13923 — what a person has with a teacher is read and changed by that person alone: for anybody else the teacher is not theirs, and nothing they send touches the first one's contact.
    [Fact]
    public async Task ATeacher_IsReadAndChangedByTheirOwnStudentOnly()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync(("Release:Relationships:TeachersPage", "true"));
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var teacher = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);
        var stranger = await SignInAsync(factory, client);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Relationships.Application.Commands.EstablishTeacherEdgeHandler>()
                .HandleAsync(new(new PlatformActorId(teacher.UserId), new PlatformActorId(student.UserId)), CancellationToken.None);
            await scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Relationships.Application.Commands.ProvisionStudentProfileHandler>()
                .HandleAsync(new(new PlatformActorId(student.UserId), "Учень"), CancellationToken.None);
            await scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Relationships.Application.Commands.SetStudentContactSharingHandler>()
                .HandleAsync(new(new PlatformActorId(student.UserId), FlowOS.Modules.Relationships.Domain.ValueObjects.TeacherContactDisclosureKind.Email, true), CancellationToken.None);
        }

        var path = $"/api/me/teachers/{teacher.UserId}";
        using var mine = await Json(await SendAsync(client, "GET", "/api/me/teachers", student.Access));
        Assert.False(mine.RootElement.GetProperty("settingsOnly").GetBoolean());
        Assert.True(Row(mine).GetProperty("emailVisible").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "GET", path, student.Access)).StatusCode);

        // The stranger has nothing with the teacher, so there is nothing for them to change.
        using var theirs = await Json(await SendAsync(client, "GET", "/api/me/teachers", stranger.Access));
        Assert.Empty(theirs.RootElement.GetProperty("mine").GetProperty("teachers").EnumerateArray());
        await RefusedAsync(await PutJsonAsync(client, path + "/contacts/email", stranger.Access, "{\"show\":false}"), "relationships.edge_not_found");
        await RefusedAsync(await SendAsync(client, "DELETE", path, stranger.Access), "relationships.edge_not_found");

        Assert.Equal(HttpStatusCode.NotFound, (await PutJsonAsync(client, path + "/contacts/telegram", student.Access, "{\"show\":false}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PutJsonAsync(client, path + "/contacts/email", student.Access, "no")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PutJsonAsync(client, path + "/contacts/email", student.Access, "{\"show\":false}")).StatusCode);
        using (var hidden = await Json(await SendAsync(client, "GET", "/api/me/teachers", student.Access)))
            Assert.False(Row(hidden).GetProperty("emailVisible").GetBoolean());

        Assert.Equal(HttpStatusCode.BadRequest, (await PutJsonAsync(client, path + "/favorite", student.Access, "{}")).StatusCode);
        using (var marked = await Json(await PutJsonAsync(client, path + "/favorite", student.Access, "{\"favorite\":true}")))
            Assert.Equal(teacher.UserId, Assert.Single(marked.RootElement.EnumerateArray()).GetProperty("actorId").GetProperty("value").GetGuid());
        using (var others = await Json(await SendAsync(client, "GET", "/api/me/teachers", stranger.Access)))
            Assert.Empty(others.RootElement.GetProperty("followed").EnumerateArray());

        // «Поруч» and the schedules are the public ones: the teacher finds everybody but themself.
        using (var nearby = await Json(await SendAsync(client, "GET", "/api/me/teachers/nearby?everywhere=true", teacher.Access)))
            Assert.DoesNotContain(nearby.RootElement.GetProperty("rows").EnumerateArray(), r => r.GetProperty("id").GetGuid() == teacher.UserId);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "GET", path + "/schedule", stranger.Access)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "DELETE", path, student.Access)).StatusCode);
        using var closed = await Json(await SendAsync(client, "GET", "/api/me/teachers", student.Access));
        Assert.DoesNotContain(closed.RootElement.GetProperty("mine").GetProperty("teachers").EnumerateArray(), Is);

        JsonElement Row(JsonDocument page) => page.RootElement.GetProperty("mine").GetProperty("teachers").EnumerateArray().Single(Is);
        bool Is(JsonElement row) => row.GetProperty("actorId").GetProperty("value").GetGuid() == teacher.UserId && row.GetProperty("viaSpace").ValueKind == JsonValueKind.Null;
        static async Task RefusedAsync(HttpResponseMessage response, string code) =>
            Assert.Equal((HttpStatusCode.Conflict, code), (response.StatusCode, (await Json(response)).RootElement.GetProperty("error").GetString()));
    }

    // #13973 — «Знайти» is the site's catalogue: the same teachers and spaces, read by the reader the public page uses, and only the order of the cities is the person's own.
    [Fact]
    public async Task TheCatalogue_IsThePublicOne_AndTheCityIsTheTokensPersonsOwn()
    {
        const string path = "/api/me/catalogue";
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var stranger = await SignInAsync(factory, client);
        await using (var scope = factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Relationships.Application.Commands.ProvisionStudentProfileHandler>()
                .HandleAsync(new(new PlatformActorId(student.UserId), "Учень"), CancellationToken.None);

        using (var options = await Json(await SendAsync(client, "GET", path, student.Access)))
        {
            Assert.NotEmpty(options.RootElement.GetProperty("amenities").EnumerateArray());
            Assert.NotEmpty(options.RootElement.GetProperty("directions").EnumerateArray());
            Assert.False(options.RootElement.GetProperty("seekOn").GetBoolean());
        }

        const string everybody = "{\"disciplines\":[],\"take\":24}";
        const string everywhere = "{\"amenities\":[],\"disciplines\":[],\"take\":24}";
        using var teachers = await Json(await PostJsonAsync(client, path + "/teachers", student.Access, everybody));
        using var spaces = await Json(await PostJsonAsync(client, path + "/spaces", student.Access, everywhere));
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var site = scope.ServiceProvider.GetRequiredService<FlowOS.Web.Public.IDirectoryReader>();
            Assert.Equal((await site.ReadTeachersAsync(new([], null, null, 24), CancellationToken.None)).Rows.Select(r => r.ProfileSlug), Slugs(teachers, "profileSlug"));
            Assert.Equal((await site.ReadSpacesAsync(new([], [], null, 24), CancellationToken.None)).Rows.Select(r => r.Slug), Slugs(spaces, "slug"));
        }

        Assert.NotEmpty(Slugs(spaces, "slug"));
        using (var others = await Json(await PostJsonAsync(client, path + "/spaces", stranger.Access, everywhere)))
            Assert.Equal(Slugs(spaces, "slug"), Slugs(others, "slug"));

        using (var totals = await Json(await SendAsync(client, "GET", path + "/totals", student.Access)))
            Assert.Equal(Slugs(spaces, "slug").Count, totals.RootElement.GetProperty("spaces").GetInt32());

        var space = spaces.RootElement.GetProperty("rows")[0].GetProperty("tenantId").GetGuid();
        var unlisted = Guid.NewGuid();
        using (var schedule = await Json(await PostJsonAsync(client, path + "/schedule", student.Access, $"{{\"teachers\":[],\"spaces\":[\"{space}\",\"{unlisted}\"]}}")))
        {
            Assert.True(schedule.RootElement.GetProperty("byTenant").TryGetProperty(space.ToString(), out _));
            Assert.False(schedule.RootElement.GetProperty("byTenant").TryGetProperty(unlisted.ToString(), out _));
        }

        // What is not a request is refused, and a window is never wider than the limit.
        foreach (var list in new[] { "/teachers", "/spaces", "/schedule" })
            Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(client, path + list, student.Access, "{}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(client, path + "/teachers", student.Access, "{\"disciplines\":[],\"take\":0}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PostJsonAsync(client, path + "/teachers", student.Access, "{\"disciplines\":[],\"take\":1000000}")).StatusCode);

        static List<string?> Slugs(JsonDocument page, string name) => [.. page.RootElement.GetProperty("rows").EnumerateArray().Select(r => r.GetProperty(name).GetString())];
    }

    // #13999 — the page of a space is the public one: the same home the site draws, without the accounts behind the names, and the favourite is the caller's own.
    [Fact]
    public async Task ThePageOfASpace_IsThePublicOne_AndTheFavouriteIsTheCallersOwn()
    {
        const string path = "/api/me/catalogue/spaces/" + DemoBookableStandScenario.TenantSlug;
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var stranger = await SignInAsync(factory, client);
        var host = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);

        var renter = await SignInAsync(factory, client);
        await RentsAHallAsync(factory, renter.UserId, "Орендарка");

        await using var scope = factory.Services.CreateAsyncScope();
        var home = (await scope.ServiceProvider.GetRequiredService<FlowOS.Web.Scheduling.IStudioPublicHomeClient>().GetAsync(DemoBookableStandScenario.TenantSlug, CancellationToken.None))!;
        Assert.Contains(home.Teachers, t => t.LinkedActorId is not null);
        Assert.Equal(renter.UserId, Assert.Single(home.RentingTeachersOrEmpty).LinkedActorId);

        using (var page = await Json(await SendAsync(client, "GET", path, student.Access)))
        {
            var shown = page.RootElement.GetProperty("home");
            Assert.Equal(home.Name, shown.GetProperty("name").GetString());
            Assert.Equal(home.UpcomingSlots.Select(s => s.Id), shown.GetProperty("upcomingSlots").EnumerateArray().Select(s => s.GetProperty("id").GetGuid()));
            Assert.Equal(home.Teachers.Select(t => t.DisplayName), shown.GetProperty("teachers").EnumerateArray().Select(t => t.GetProperty("displayName").GetString()));
            Assert.All(home.Teachers.Where(t => t.LinkedActorId is not null), t => Assert.DoesNotContain(t.LinkedActorId!.Value.ToString(), page.RootElement.GetRawText(), StringComparison.OrdinalIgnoreCase));
            Assert.Equal("Орендарка", Assert.Single(shown.GetProperty("rentingTeachers").EnumerateArray()).GetProperty("displayName").GetString());
            Assert.DoesNotContain(renter.UserId.ToString(), page.RootElement.GetRawText(), StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Орендарка", page.RootElement.GetProperty("proposeTo").EnumerateArray().Select(t => t.GetProperty("name").GetString()));
        }

        Assert.Equal(JsonValueKind.False, await FavoriteAsync(student.Access));
        Assert.Equal(HttpStatusCode.NoContent, (await PutJsonAsync(client, path + "/favorite", student.Access, "{\"favorite\":true}")).StatusCode);
        Assert.Equal(JsonValueKind.True, await FavoriteAsync(student.Access));
        Assert.Equal(JsonValueKind.False, await FavoriteAsync(stranger.Access));
        Assert.Equal(JsonValueKind.Null, await FavoriteAsync(host.Access));
        Assert.Equal(HttpStatusCode.NoContent, (await PutJsonAsync(client, path + "/favorite", student.Access, "{\"favorite\":false}")).StatusCode);
        Assert.Equal(JsonValueKind.False, await FavoriteAsync(student.Access));

        Assert.Equal(HttpStatusCode.BadRequest, (await PutJsonAsync(client, path + "/favorite", student.Access, "{}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", "/api/me/catalogue/spaces/no-such-space", student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PutJsonAsync(client, "/api/me/catalogue/spaces/no-such-space/favorite", student.Access, "{\"favorite\":true}")).StatusCode);

        async Task<JsonValueKind> FavoriteAsync(string access)
        {
            using var page = await Json(await SendAsync(client, "GET", path, access));
            return page.RootElement.GetProperty("favorite").ValueKind;
        }
    }

    // A switched-off space is told as its public page tells it, and has nothing to put among the favourites; a deactivated one is not there.
    [Fact]
    public async Task ASpaceThatIsNotPublic_ShowsNothingOfItsPage()
    {
        const string path = "/api/me/catalogue/spaces/" + DemoBookableStandScenario.TenantSlug;
        var at = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);

        await ChangeAsync(t => t.Suspend("test", "the space is paused for this test", at));
        using (var off = await Json(await SendAsync(client, "GET", path, student.Access)))
        {
            Assert.Equal(JsonValueKind.Null, off.RootElement.GetProperty("home").ValueKind);
            Assert.NotEmpty(off.RootElement.GetProperty("off").GetProperty("name").GetString()!);
            Assert.Equal(JsonValueKind.Null, off.RootElement.GetProperty("favorite").ValueKind);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await PutJsonAsync(client, path + "/favorite", student.Access, "{\"favorite\":true}")).StatusCode);

        await ChangeAsync(t => t.Deactivate("test", "the space is closed for this test", at));
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", path, student.Access)).StatusCode);

        async Task ChangeAsync(Action<FlowOS.Modules.Platform.Domain.Tenants.Tenant> change)
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var tenants = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Platform.Application.Tenants.ITenantRepository>();
            change((await tenants.FindBySlugAsync(DemoBookableStandScenario.TenantSlug, CancellationToken.None))!);
            await tenants.SaveChangesAsync(CancellationToken.None);
        }
    }

    // #14047 — the schedule of a space is the public one: the classes the site lists in the same window, and what the rows do not draw is not said.
    [Fact]
    public async Task TheScheduleOfASpace_IsThePublicOne_AndSaysWhatTheSpaceIsOnlyWhenAsked()
    {
        const string path = "/api/me/catalogue/spaces/" + DemoBookableStandScenario.TenantSlug + "/classes";
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);

        await using var scope = factory.Services.CreateAsyncScope();
        var from = TimeProvider.System.GetUtcNow().AddDays(-7);
        var to = from.AddDays(50);
        var site = (await scope.ServiceProvider.GetRequiredService<FlowOS.Web.Scheduling.IPublicScheduleClient>().GetPublicCalendarAsync(DemoBookableStandScenario.TenantSlug, from, to, CancellationToken.None)).Slots;
        var ahead = site.Where(s => s.StartUtc > TimeProvider.System.GetUtcNow().AddMinutes(5)).Select(s => s.Id).ToHashSet();
        Assert.NotEmpty(ahead);

        using (var read = await Json(await SendAsync(client, "GET", path + Window(from, to) + "&head=true", student.Access)))
        {
            var slots = read.RootElement.GetProperty("slots").EnumerateArray().ToList();
            Assert.Subset(slots.Select(s => s.GetProperty("id").GetGuid()).ToHashSet(), ahead);
            Assert.Subset(site.Select(s => s.Id).ToHashSet(), slots.Select(s => s.GetProperty("id").GetGuid()).ToHashSet());
            Assert.All(slots, s =>
            {
                Assert.True(s.GetProperty("startUtc").GetDateTimeOffset() > TimeProvider.System.GetUtcNow().AddMinutes(-5));
                Assert.Equal(JsonValueKind.Null, s.GetProperty("description").ValueKind);
                Assert.Equal(JsonValueKind.Null, s.GetProperty("teacherAvatarRef").ValueKind);
                Assert.True(s.GetProperty("instructorNameableInMarkup").GetBoolean());
            });
            Assert.Equal(JsonValueKind.Object, read.RootElement.GetProperty("head").ValueKind);
            Assert.DoesNotContain("telephone", read.RootElement.GetRawText(), StringComparison.OrdinalIgnoreCase);
        }

        using (var later = await Json(await SendAsync(client, "GET", path + Window(from, to), student.Access)))
            Assert.Equal(JsonValueKind.Null, later.RootElement.GetProperty("head").ValueKind);

        foreach (var wrong in new[] { "", Window(to, from), Window(from, from.AddDays(101)), "?from=soon&to=later" })
            Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, "GET", path + wrong, student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", "/api/me/catalogue/spaces/no-such-space/classes" + Window(from, to), student.Access)).StatusCode);
    }

    // #14074 — a request from the page of a space goes to the teacher picked there and to nobody outside it, is the token's person's own, and joins the live one when sent again.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARequestForAClass_GoesToATeacherOfThatSpaceOnly_AsTheTokensPerson(bool seekOn)
    {
        const string path = "/api/me/catalogue/spaces/" + DemoBookableStandScenario.TenantSlug;
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync(("Release:Relationships:Seek", seekOn ? "true" : "false"));
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("uk");
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var stranger = await SignInAsync(factory, client);
        var renter = await SignInAsync(factory, client);
        await RentsAHallAsync(factory, renter.UserId, "Орендарка");

        Guid whom;
        using (var page = await Json(await SendAsync(client, "GET", path, student.Access)))
        {
            Assert.Equal(seekOn, page.RootElement.GetProperty("seekOn").GetBoolean());
            whom = page.RootElement.GetProperty("proposeTo").EnumerateArray().Single(t => t.GetProperty("name").GetString() == "Орендарка").GetProperty("key").GetGuid();
        }

        Assert.NotEqual(renter.UserId, whom);

        // Neither an account nor a key of nowhere reaches anybody; what is not a request is refused, and so is a space that is not there.
        foreach (var nobody in new[] { Guid.NewGuid(), stranger.UserId, renter.UserId })
            await RefusedAsync(path, Draft(nobody), HttpStatusCode.Conflict, "relationships.interest_request_unavailable");
        foreach (var wrong in new[] { "{}", "[]", Draft(whom).Replace("Hall", "Roof", StringComparison.Ordinal), Draft(whom).Replace("\"Hall\"", "99", StringComparison.Ordinal), Draft(whom).Replace("Yoga", " ", StringComparison.Ordinal) })
            await RefusedAsync(path, wrong, HttpStatusCode.BadRequest, "invalid_request");
        await RefusedAsync("/api/me/catalogue/spaces/no-such-space", Draft(whom), HttpStatusCode.NotFound, "not_found");
        Assert.Empty(await StoredAsync());

        for (var i = 0; i < 2; i++)
        {
            var sent = await PostJsonAsync(client, path + "/propose", student.Access, Draft(whom));
            if (i == 0 || seekOn)
                Assert.Equal(HttpStatusCode.NoContent, sent.StatusCode);
            else
                Assert.Equal(HttpStatusCode.Conflict, sent.StatusCode);
        }

        var stored = Assert.Single(await StoredAsync());
        Assert.Equal((student.UserId, renter.UserId), (stored.StudentId.Value, stored.PractitionerId!.Value.Value));
        Assert.Equal(seekOn ? "Yoga · У залі" : "Yoga · evenings · У залі", stored.Note);

        if (seekOn)
        {
            using var mine = await Json(await SendAsync(client, "GET", "/api/me/requests", student.Access));
            Assert.Equal(stored.Id.Value, Assert.Single(mine.RootElement.EnumerateArray()).GetProperty("id").GetGuid());
            using var others = await Json(await SendAsync(client, "GET", "/api/me/requests", stranger.Access));
            Assert.Empty(others.RootElement.EnumerateArray());
        }

        // The studio of a review account is there for nobody else (DEC-401).
        var host = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
            (await db.Users.FindAsync(host.UserId))!.MarkAsReviewAccount(TimeProvider.System.GetUtcNow(), TimeProvider.System.GetUtcNow().AddDays(5));
            await db.SaveChangesAsync();
        }

        await RefusedAsync(path, Draft(whom), HttpStatusCode.NotFound, "not_found");

        static string Draft(Guid teacher) => $$"""{"whom":"{{teacher}}","what":"Yoga","format":"Hall","days":"Monday","parts":"Evening","when":"evenings"}""";

        async Task RefusedAsync(string space, string body, HttpStatusCode status, string code)
        {
            var answer = await PostJsonAsync(client, space + "/propose", student.Access, body);
            Assert.Equal((status, code), (answer.StatusCode, (await Json(answer)).RootElement.GetProperty("error").GetString()));
        }

        async Task<List<SessionInterestRequest>> StoredAsync()
        {
            await using var scope = factory.Services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Relationships.Infrastructure.Persistence.RelationshipsDbContext>()
                .Set<SessionInterestRequest>().AsNoTracking().ToListAsync();
        }
    }

    // A space that works for nobody, and the studio of a review account for everybody else (DEC-401), have no schedule.
    [Fact]
    public async Task ASpaceThatIsWithheldOrOff_HasNoSchedule()
    {
        const string slug = DemoBookableStandScenario.TenantSlug;
        var path = $"/api/me/catalogue/spaces/{slug}/classes" + Window(TimeProvider.System.GetUtcNow(), TimeProvider.System.GetUtcNow().AddDays(7));
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var host = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);
        var stranger = await SignInAsync(factory, client);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "GET", path, stranger.Access)).StatusCode);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Platform.Infrastructure.Persistence.PlatformDbContext>();
            (await db.Users.FindAsync(host.UserId))!.MarkAsReviewAccount(TimeProvider.System.GetUtcNow(), TimeProvider.System.GetUtcNow().AddDays(5));
            await db.SaveChangesAsync();
        }

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", path, stranger.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "GET", path, host.Access)).StatusCode);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var tenants = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Platform.Application.Tenants.ITenantRepository>();
            (await tenants.FindBySlugAsync(slug, CancellationToken.None))!.Suspend("test", "the space is paused for this test", TimeProvider.System.GetUtcNow());
            await tenants.SaveChangesAsync(CancellationToken.None);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", path, host.Access)).StatusCode);
    }

    private static string Window(DateTimeOffset from, DateTimeOffset to) =>
        $"?from={Uri.EscapeDataString(from.UtcDateTime.ToString("O", System.Globalization.CultureInfo.InvariantCulture))}&to={Uri.EscapeDataString(to.UtcDateTime.ToString("O", System.Globalization.CultureInfo.InvariantCulture))}";

    // #14059 — a page a teacher or a space wrote is the one anybody reads on the site: a draft, a taken-down page and a page of a switched-off space are not there.
    [Fact]
    public async Task AWrittenPage_IsThePublishedOne_AndADraftOrASwitchedOffSpaceHasNone()
    {
        var at = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var teacher = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);
        var about = Slug.Create("about");
        var draft = Slug.Create("draft");
        ContentBlock[] blocks =
        [
            ContentBlock.CreateRichText(1, new RichTextPayload("## Що взяти")),
            ContentBlock.CreateCta(2, CtaPayload.AddressingFact("Розклад", TenantFact.ScheduleUrl)),
        ];
        string slug;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var actor = new PlatformActorId(teacher.UserId);
            var db = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Practitioner.Infrastructure.Persistence.PractitionerDbContext>();
            var profile = await db.Set<FlowOS.Modules.Practitioner.Domain.Aggregates.PractitionerProfile>().SingleAsync(p => p.ActorId == actor);
            if (!profile.IsLinkable)
                profile.Activate();
            slug = profile.Slug.Value;
            await db.SaveChangesAsync();

            var space = (await scope.ServiceProvider.GetRequiredService<ITenantRepository>().FindBySlugAsync(DemoBookableStandScenario.TenantSlug, CancellationToken.None))!.Id;
            var ofSpace = scope.ServiceProvider.GetRequiredService<IContentPageRepository>();
            var ofTeacher = scope.ServiceProvider.GetRequiredService<IPlatformContentPageRepository>();
            var published = ContentPage.Create(space, about, "Перше заняття", blocks, at);
            published.Publish(at);
            await ofSpace.AddAsync(published, CancellationToken.None);
            await ofSpace.AddAsync(ContentPage.Create(space, draft, "Чернетка", [ContentBlock.CreateRichText(1, new RichTextPayload("Ще ні"))], at), CancellationToken.None);
            await ofSpace.SaveChangesAsync(CancellationToken.None);

            var own = PlatformContentPage.Create(actor, about, "Про мене", at);
            own.UpdateContent("Про мене", [ContentBlock.CreateCta(1, CtaPayload.Literal("Мої заняття", $"/p/{slug}"))], null, at);
            own.Publish(at);
            await ofTeacher.AddAsync(own, CancellationToken.None);
            await ofTeacher.AddAsync(PlatformContentPage.Create(actor, draft, "Чернетка", at), CancellationToken.None);
            await ofTeacher.SaveChangesAsync(CancellationToken.None);
        }

        var spacePath = $"/api/me/catalogue/spaces/{DemoBookableStandScenario.TenantSlug}/pages";
        var teacherPath = $"/api/me/catalogue/teachers/{slug}/pages";
        using (var page = await Json(await SendAsync(client, "GET", spacePath + "/about", student.Access)))
        {
            var shown = page.RootElement.GetProperty("page");
            Assert.Equal("Перше заняття", shown.GetProperty("title").GetString());
            Assert.Equal(shown.GetProperty("tenantName").GetString(), page.RootElement.GetProperty("author").GetString());
            // The answer promises no order of its own: the view puts the blocks in theirs.
            var shownBlocks = shown.GetProperty("blocks").EnumerateArray().OrderBy(b => b.GetProperty("order").GetInt32()).ToArray();
            Assert.Equal(["RichText", "Cta"], shownBlocks.Select(b => b.GetProperty("blockType").GetString()));
            Assert.Equal($"/s/{DemoBookableStandScenario.TenantSlug}/classes", shownBlocks[1].GetProperty("ctaUrl").GetString());
        }

        using (var page = await Json(await SendAsync(client, "GET", teacherPath + "/about", student.Access)))
        {
            Assert.Equal("Про мене", page.RootElement.GetProperty("page").GetProperty("title").GetString());
            Assert.NotEmpty(page.RootElement.GetProperty("author").GetString()!);
            Assert.DoesNotContain(teacher.UserId.ToString(), page.RootElement.GetRawText(), StringComparison.OrdinalIgnoreCase);
        }

        foreach (var absent in new[] { spacePath + "/draft", spacePath + "/no-such-page", teacherPath + "/draft", teacherPath + "/no-such-page", spacePath + "/Not_A-Slug", teacherPath + "/Not_A-Slug", "/api/me/catalogue/spaces/no-such-space/pages/about", "/api/me/catalogue/teachers/nobody-has-this/pages/about" })
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", absent, student.Access)).StatusCode);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var tenants = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
            (await tenants.FindBySlugAsync(DemoBookableStandScenario.TenantSlug, CancellationToken.None))!.Suspend("test", "the space is paused for this test", at);
            await tenants.SaveChangesAsync(CancellationToken.None);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", spacePath + "/about", student.Access)).StatusCode);
    }

    // #13990 — «Заняття» is the site's catalogue: a page is what the public page is drawn from, and an address the site has no page at is a 404.
    [Fact]
    public async Task TheClasses_AreThePublicPages_AndAPageThatIsNotThere_IsNotFound()
    {
        const string path = "/api/me/classes";
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync(("Release:Classes:Catalogue", "true"));
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);

        // The catalogue lists a space by the city of its address, which the stand has not, and shows nobody until it is known who is hidden (DEC-139), which a worker of the site finds out.
        await using var scope = factory.Services.CreateAsyncScope();
        await DemoPeople.EnsureStudioAddressAsync(scope.ServiceProvider, DemoBookableStandScenario.TenantSlug, DemoPeople.KyivPodil, CancellationToken.None);
        await scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Scheduling.Application.Hiding.IHiddenActorProjection>().MarkSeededAsync(CancellationToken.None);
        var site = scope.ServiceProvider.GetRequiredService<FlowOS.Web.ClassCatalogue.IClassCatalogueReader>();
        var root = await site.ReadPageAsync(new(null, null), CancellationToken.None);
        Assert.NotNull(root);
        var target = root.Pages.First(p => p.Target.City is not null && p.Classes > 0).Target;
        var asked = $"?city={target.City}" + (target.Group is null ? "" : $"&group={target.Group}") + (target.District is null ? "" : $"&district={target.District}");

        Assert.Equal(Shape(await site.ReadPageAsync(target, CancellationToken.None)), await BodyAsync(path + asked));
        Assert.Equal(Shape(root), await BodyAsync(path));
        Assert.Equal(Shape(await site.ReadCalendarAsync(target, CancellationToken.None)), await BodyAsync(path + "/calendar" + asked));

        var space = (await site.ReadPageAsync(target, CancellationToken.None))!.Content.Rows.First(r => r.SpaceSlug is not null).SpaceSlug;
        using (var peek = await Json(await SendAsync(client, "GET", $"{path}/peek?space={space}", student.Access)))
            Assert.NotEmpty(peek.RootElement.GetProperty("rows").EnumerateArray());

        foreach (var missing in new[] { "?city=atlantis", "?group=yoga", "/calendar?city=atlantis", "/peek?space=no-such-space", "/peek?teacher=no-such-teacher" })
            Assert.Equal((missing, HttpStatusCode.NotFound), (missing, (await SendAsync(client, "GET", path + missing, student.Access)).StatusCode));
        foreach (var unclear in new[] { "/peek", $"/peek?space={space}&teacher=olena" })
            Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, "GET", path + unclear, student.Access)).StatusCode);

        async Task<string> BodyAsync(string address) => await (await SendAsync(client, "GET", address, student.Access)).Content.ReadAsStringAsync();
        static string Shape<T>(T value) => JsonSerializer.Serialize(value, FlowOS.Web.FirstParty.FirstPartyJson.Options);
    }

    // While the catalogue is not released the site has no page of it, and neither has the app.
    [Fact]
    public async Task TheClasses_AreNotThere_UntilTheyAreReleased()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);

        foreach (var path in new[] { "", "/calendar", "/peek?space=" + DemoBookableStandScenario.TenantSlug })
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", "/api/me/classes" + path, student.Access)).StatusCode);
    }

    // #13988 — the page of a teacher is the one anybody opens at /p/{slug}: a profile that is not public has none, not even for its owner, and only «В обраному» is the token person's own.
    [Fact]
    public async Task ThePageOfATeacher_IsThePublicOne_AndAProfileThatIsNotPublicHasNone()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var teacher = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);
        var stranger = await SignInAsync(factory, client);
        string slug;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Practitioner.Infrastructure.Persistence.PractitionerDbContext>();
            var actor = new PlatformActorId(teacher.UserId);
            var profile = await db.Set<FlowOS.Modules.Practitioner.Domain.Aggregates.PractitionerProfile>().SingleAsync(p => p.ActorId == actor);
            if (!profile.IsLinkable)
                profile.Activate();
            slug = profile.Slug.Value;
            var draft = FlowOS.Modules.Practitioner.Domain.Aggregates.PractitionerProfile.Create(new PlatformActorId(stranger.UserId), "Чернетка");
            draft.SetSlug(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerSlug.From("not-public-yet"));
            db.Add(draft);
            await db.SaveChangesAsync();
        }

        var path = $"/api/me/catalogue/teachers/{slug}";
        using (var page = await Json(await SendAsync(client, "GET", path, student.Access)))
        {
            await using var scope = factory.Services.CreateAsyncScope();
            var site = await scope.ServiceProvider.GetRequiredService<FlowOS.Web.Public.ITeacherPageReader>().ReadAsync(slug, null, CancellationToken.None);
            Assert.Equal(teacher.UserId, page.RootElement.GetProperty("profile").GetProperty("actorId").GetGuid());
            Assert.NotEmpty(site!.Sessions);
            Assert.Equal(site.Sessions.Select(s => s.SlotId), page.RootElement.GetProperty("sessions").EnumerateArray().Select(s => s.GetProperty("slotId").GetGuid()));
            Assert.Equal(["audiences", "avatarRef", "conducted", "favorite", "gifts", "hasGifts", "hasPlans", "instagram", "moreClasses", "pages", "peers", "profile", "seekOn", "sessions", "studios"],
                page.RootElement.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
            Assert.All(page.RootElement.GetProperty("studios").EnumerateArray(), s => Assert.Equal(["logoRef", "name", "slug"], s.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal)));
            Assert.False(page.RootElement.GetProperty("favorite").GetBoolean());
        }

        Assert.Equal(HttpStatusCode.OK, (await PutJsonAsync(client, $"/api/me/teachers/{teacher.UserId}/favorite", student.Access, "{\"favorite\":true}")).StatusCode);
        Assert.Equal(JsonValueKind.True, await FavoriteAsync(student.Access));
        Assert.Equal(JsonValueKind.False, await FavoriteAsync(stranger.Access));
        Assert.Equal(JsonValueKind.Null, await FavoriteAsync(teacher.Access));

        foreach (var absent in new[] { "nobody-has-this", "not-public-yet" })
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", $"/api/me/catalogue/teachers/{absent}", student.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", "/api/me/catalogue/teachers/not-public-yet", stranger.Access)).StatusCode);

        async Task<JsonValueKind> FavoriteAsync(string access)
        {
            using var page = await Json(await SendAsync(client, "GET", path, access));
            return page.RootElement.GetProperty("favorite").ValueKind;
        }
    }

    // Until the page is released the app shows the older list, as the web does.
    [Fact]
    public async Task TheTeachersPage_SaysWhenItIsNotReleased()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);

        using var page = await Json(await SendAsync(client, "GET", "/api/me/teachers", ann.Access));

        Assert.True(page.RootElement.GetProperty("settingsOnly").GetBoolean());
    }

    // #13952 — «Безпека» is the token person's; the number comes masked, and who sees a contact is changed for them alone.
    [Fact]
    public async Task TheHelp_IsWhatTheSitePublishes_AndAnAnswerIsCountedForAKnownArticleOnly()
    {
        const string path = "/api/me/help";
        var counted = new List<(object? Article, object? Helpful)>();
        using var listener = new System.Diagnostics.Metrics.MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Name == "flowos_help_article_votes")
                l.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<long>((_, _, tags, _) =>
        {
            var named = tags.ToArray().ToDictionary(x => x.Key, x => x.Value);
            lock (counted)
                counted.Add((named["slug"], named["helpful"]));
        });
        listener.Start();
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);

        var published = factory.Services.GetRequiredService<FlowOS.Web.Help.IHelpCatalogue>();
        var files = new FlowOS.Web.Help.EmbeddedHelpCatalogue(typeof(Program).Assembly);
        var held = files.All.Where(a => published.Find(a.Slug) is null).Select(a => a.Slug).ToList();
        Assert.NotEmpty(held);
        using (var read = await Json(await SendAsync(client, "GET", path, ann.Access)))
            Assert.Equal(published.All.Select(a => a.Slug), read.RootElement.GetProperty("articles").EnumerateArray().Select(a => a.GetProperty("slug").GetString()));

        Assert.Equal(HttpStatusCode.NoContent, (await PostJsonAsync(client, path + "/create-series/vote", ann.Access, """{"helpful":false}""")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(client, path + "/create-series/vote", ann.Access, "{}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync(client, path + "/no-such-article/vote", ann.Access, """{"helpful":true}""")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync(client, $"{path}/{held[0]}/vote", ann.Access, """{"helpful":true}""")).StatusCode);
        Assert.Equal(("create-series", (object?)false), Assert.Single(counted));
    }

    [Fact]
    public async Task WhatIsNew_IsReadByTheTokensPerson_AndTheirVisitIsNobodyElses()
    {
        const string path = "/api/me/whats-new";
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);
        var bob = await SignInAsync(factory, client);

        using (var fresh = await Json(await SendAsync(client, "GET", path, ann.Access)))
        {
            Assert.NotEmpty(fresh.RootElement.GetProperty("releases").EnumerateArray());
            Assert.Equal(["Client"], fresh.RootElement.GetProperty("audiences").EnumerateArray().Select(a => a.GetString()));
        }

        Assert.False(await VisitedAsync(ann), "reading must mark nothing");
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "POST", path + "/viewed", ann.Access)).StatusCode);
        Assert.True(await VisitedAsync(ann));
        Assert.False(await VisitedAsync(bob));

        async Task<bool> VisitedAsync(Shell person)
        {
            using var page = await Json(await SendAsync(client, "GET", path, person.Access));
            return page.RootElement.GetProperty("viewedOn").ValueKind != JsonValueKind.Null;
        }
    }

    [Fact]
    public async Task TheSecurity_IsReadAndSharedForTheTokensPersonOnly()
    {
        const string path = "/api/me/security";
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);
        var bob = await SignInAsync(factory, client);

        using (var fresh = await Json(await SendAsync(client, "GET", path, ann.Access)))
        {
            Assert.Contains("•••", fresh.RootElement.GetProperty("phone").GetString());
            Assert.EndsWith("@flowos.local", fresh.RootElement.GetProperty("email").GetString());
            Assert.False(fresh.RootElement.GetProperty("sharing").GetProperty("hasProfile").GetBoolean());
        }

        // With no student profile there is nobody to show a contact to.
        Assert.Equal(HttpStatusCode.Conflict, (await ShareAsync(ann, "Phone", "false")).StatusCode);

        foreach (var person in new[] { ann, bob })
        {
            using var page = await Json(await SendAsync(client, "GET", "/api/me/disciplines", person.Access));
            var key = page.RootElement.GetProperty("disciplines")[0].GetProperty("key").GetString();
            Assert.Equal(HttpStatusCode.NoContent, (await PutJsonAsync(client, "/api/me/disciplines", person.Access, JsonSerializer.Serialize(new { chosen = new[] { key } }))).StatusCode);
        }

        var before = await PhoneSharedAsync(ann);
        Assert.Equal(before, await PhoneSharedAsync(bob));
        using (var answer = await Json(await ShareAsync(ann, "Phone", before ? "false" : "true")))
            Assert.Equal(!before, answer.RootElement.GetProperty("phone").GetBoolean());
        Assert.Equal(!before, await PhoneSharedAsync(ann));
        Assert.Equal(before, await PhoneSharedAsync(bob));

        Assert.Equal(HttpStatusCode.BadRequest, (await ShareAsync(ann, "Both", "true")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PutJsonAsync(client, path + "/sharing", ann.Access, "{\"channel\":\"Phone\",\"audience\":\"Teachers\"}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PutJsonAsync(client, path + "/sharing", ann.Access, "{\"channel\":\"Phone\",\"audience\":7,\"shared\":true}")).StatusCode);

        Task<HttpResponseMessage> ShareAsync(Shell person, string channel, string shared) =>
            PutJsonAsync(client, path + "/sharing", person.Access, $"{{\"channel\":\"{channel}\",\"audience\":\"Teachers\",\"shared\":{shared}}}");
        async Task<bool> PhoneSharedAsync(Shell person)
        {
            using var section = await Json(await SendAsync(client, "GET", path, person.Access));
            return section.RootElement.GetProperty("sharing").GetProperty("phone").GetBoolean();
        }
    }

    // #13964 — «Приватність»: each request is filed for the token's person alone, once while it is open; the correction opens their conversation with support.
    [Theory]
    [InlineData("uk", "Запит на виправлення даних · Мене записано відсутнім")]
    [InlineData("en", "Data correction request · Мене записано відсутнім")]
    public async Task ThePrivacy_IsReadAndAskedForTheTokensPersonOnly(string language, string firstMessage)
    {
        const string path = "/api/me/privacy";
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);
        var bob = await SignInAsync(factory, client);

        using (var copied = await Json(await SendAsync(client, "POST", path + "/copy", ann.Access)))
            Assert.Equal("Open", copied.RootElement.GetProperty("copy").GetProperty("state").GetString());
        await RefusedAsync(await SendAsync(client, "POST", path + "/copy", ann.Access), HttpStatusCode.Conflict, "privacy.request_already_pending");

        foreach (var text in new[] { "   ", new string('a', 1001) })
            await RefusedAsync(await PostJsonAsync(client, path + "/correction", ann.Access, JsonSerializer.Serialize(new { text })), HttpStatusCode.BadRequest, "invalid_request");
        await RefusedAsync(await PostJsonAsync(client, path + "/correction", ann.Access, "{}"), HttpStatusCode.BadRequest, "invalid_request");

        using var sent = await Json(await CorrectAsync());
        var conversation = sent.RootElement.GetProperty("conversation").GetGuid();
        using (var thread = await Json(await SendAsync(client, "GET", $"/api/me/conversations/{conversation}", ann.Access)))
            Assert.Equal(firstMessage, thread.RootElement.GetProperty("messages").EnumerateArray().Single().GetProperty("text").GetString());
        await RefusedAsync(await CorrectAsync(), HttpStatusCode.Conflict, "privacy.request_already_pending");

        using (var mine = await Json(await SendAsync(client, "GET", path, ann.Access)))
        {
            Assert.Equal("Open", mine.RootElement.GetProperty("copy").GetProperty("state").GetString());
            Assert.True(mine.RootElement.GetProperty("correctionOpen").GetBoolean());
            Assert.Equal(JsonValueKind.Null, mine.RootElement.GetProperty("deletion").ValueKind);
        }

        using var theirs = await Json(await SendAsync(client, "GET", path, bob.Access));
        Assert.Equal(JsonValueKind.Null, theirs.RootElement.GetProperty("copy").ValueKind);
        Assert.False(theirs.RootElement.GetProperty("correctionOpen").GetBoolean());

        Task<HttpResponseMessage> CorrectAsync()
        {
            var request = new HttpRequestMessage(HttpMethod.Post, path + "/correction") { Content = new StringContent("{\"text\":\" Мене записано відсутнім \"}", System.Text.Encoding.UTF8, "application/json") };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", ann.Access);
            request.Headers.AcceptLanguage.ParseAdd(language);
            return client.SendAsync(request);
        }

        static async Task RefusedAsync(HttpResponseMessage answer, HttpStatusCode status, string error)
        {
            using var body = await Json(answer);
            Assert.Equal((status, error), (answer.StatusCode, body.RootElement.GetProperty("error").GetString()));
        }
    }

    // #13964 — the token of the app lives for weeks, so its API neither deletes the account nor hands over the person's data.
    [Theory]
    [InlineData("POST", "/api/me/privacy/deletion")]
    [InlineData("DELETE", "/api/me/privacy")]
    [InlineData("GET", "/api/me/privacy/copy")]
    public async Task ThePrivacy_HasNoRouteForTheDeletionOrTheFile(string method, string path)
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var person = await SignInAsync(factory, client);

        Assert.Contains((await SendAsync(client, method, path, person.Access)).StatusCode, new[] { HttpStatusCode.NotFound, HttpStatusCode.MethodNotAllowed });
    }

    // #13938 — the choice is the token person's, kept whole, and only words of the catalogue get into it. A person with no student profile yet gets one with the first choice.
    [Fact]
    public async Task TheDisciplines_AreReadAndChangedForTheTokensPersonOnly()
    {
        const string path = "/api/me/disciplines";
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);
        var bob = await SignInAsync(factory, client);

        using var before = await Json(await SendAsync(client, "GET", path, ann.Access));
        Assert.Empty(Chosen(before));
        Assert.NotEmpty(before.RootElement.GetProperty("directions").EnumerateArray());
        var keys = before.RootElement.GetProperty("disciplines").EnumerateArray().Select(d => d.GetProperty("key").GetString()!).ToArray();

        Assert.Equal(HttpStatusCode.NoContent, (await SaveAsync(keys[0], keys[1])).StatusCode);
        using (var mine = await Json(await SendAsync(client, "GET", path, ann.Access)))
            Assert.Equal([keys[0], keys[1]], Chosen(mine));
        using (var theirs = await Json(await SendAsync(client, "GET", path, bob.Access)))
            Assert.Empty(Chosen(theirs));

        Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(keys[0], "a word of my own")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PutJsonAsync(client, path, ann.Access, "{}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PutJsonAsync(client, path, ann.Access, "{\"chosen\":[null]}")).StatusCode);
        await RefusedAsync(await SaveAsync(), "student.at_least_one_discipline_required");
        await RefusedAsync(await SaveAsync(keys[..11]), "student.too_many_disciplines");
        using var after = await Json(await SendAsync(client, "GET", path, ann.Access));
        Assert.Equal([keys[0], keys[1]], Chosen(after));

        Task<HttpResponseMessage> SaveAsync(params string[] chosen) => PutJsonAsync(client, path, ann.Access, JsonSerializer.Serialize(new { chosen }));
        static string?[] Chosen(JsonDocument page) => [.. page.RootElement.GetProperty("chosen").EnumerateArray().Select(c => c.GetString())];
        static async Task RefusedAsync(HttpResponseMessage response, string code) =>
            Assert.Equal((HttpStatusCode.Conflict, code), (response.StatusCode, (await Json(response)).RootElement.GetProperty("error").GetString()));
    }

    // #13921 — a plan is its student's alone: for another person, its teacher included, it does not exist here.
    [Fact]
    public async Task APlan_IsReadAndChangedByItsStudent_AndByNobodyElse()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var teacher = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var (plan, path, first, last) = await EnrolIntoAPlanAsync(factory, teacher.UserId, student.UserId);
        var at = $"/api/me/plans/{plan}";

        foreach (var other in new[] { teacher.Access, (await SignInAsync(factory, client)).Access })
        {
            using var theirs = await Json(await SendAsync(client, "GET", "/api/me/plans", other));
            Assert.DoesNotContain(theirs.RootElement.EnumerateArray(), r => r.GetProperty("enrollmentId").GetGuid() == plan);
            foreach (var (method, address) in new[] { ("GET", at), ("GET", $"/api/me/plan-paths/{path}/steps"), ("POST", $"{at}/steps/{first}/complete"), ("POST", at + "/withdraw") })
                Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, method, address, other)).StatusCode);
        }

        using var own = await Json(await SendAsync(client, "GET", "/api/me/plans", student.Access));
        var row = own.RootElement.EnumerateArray().Single(r => r.GetProperty("enrollmentId").GetGuid() == plan);
        Assert.Equal((2, 0, "Active"), (row.GetProperty("requiredTotal").GetInt32(), row.GetProperty("requiredComplete").GetInt32(), row.GetProperty("status").GetString()));
        using var steps = await Json(await SendAsync(client, "GET", $"/api/me/plan-paths/{path}/steps", student.Access));
        Assert.Equal(["Стійка", "Удари"], steps.RootElement.EnumerateArray().Select(s => s.GetProperty("title").GetString()));

        using var marked = await Json(await SendAsync(client, "POST", $"{at}/steps/{first}/complete", student.Access));
        Assert.Equal("Active", marked.RootElement.GetProperty("status").GetString());
        using var read = await Json(await SendAsync(client, "GET", at, student.Access));
        Assert.Equal([first], read.RootElement.GetProperty("progress").EnumerateArray().Where(s => s.GetProperty("isComplete").GetBoolean()).Select(s => s.GetProperty("stepId").GetGuid()));

        var unknown = await SendAsync(client, "POST", $"{at}/steps/{Guid.NewGuid()}/complete", student.Access);
        Assert.Equal((HttpStatusCode.Conflict, "enrollment.step_not_in_path"), (unknown.StatusCode, (await Json(unknown)).RootElement.GetProperty("error").GetString()));

        using var finished = await Json(await SendAsync(client, "POST", $"{at}/steps/{last}/complete", student.Access));
        Assert.Equal("Completed", finished.RootElement.GetProperty("status").GetString());
        var late = await SendAsync(client, "POST", at + "/withdraw", student.Access);
        Assert.Equal((HttpStatusCode.Conflict, "enrollment.not_active"), (late.StatusCode, (await Json(late)).RootElement.GetProperty("error").GetString()));

        var (second, _, _, _) = await EnrolIntoAPlanAsync(factory, teacher.UserId, student.UserId);
        using var left = await Json(await SendAsync(client, "POST", $"/api/me/plans/{second}/withdraw", student.Access));
        Assert.Equal("Withdrawn", left.RootElement.GetProperty("status").GetString());
    }

    private static async Task<(Guid Plan, Guid Path, Guid First, Guid Last)> EnrolIntoAPlanAsync(FirstPartyHost factory, Guid teacher, Guid student)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var now = sp.GetRequiredService<TimeProvider>().GetUtcNow();
        var path = FlowOS.Modules.LearningPaths.Domain.Aggregates.LearningPath.Create(
            FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner.Practitioner(new PlatformActorId(teacher)), $"plan-{Guid.NewGuid():N}", "Основи", now);
        var first = path.AddStep("Стійка", null, isRequired: true, now);
        var last = path.AddStep("Удари", null, isRequired: true, now);
        path.Publish(now);
        var paths = sp.GetRequiredService<FlowOS.Modules.LearningPaths.Application.Queries.ILearningPathRepository>();
        await paths.AddAsync(path, CancellationToken.None);
        await paths.SaveChangesAsync(CancellationToken.None);
        var plan = FlowOS.Modules.LearningPaths.Domain.Aggregates.Enrollment.Enrol(path, FlowOS.Modules.LearningPaths.Domain.ValueObjects.EnrollmentSubject.OfActor(new PlatformActorId(student)), now);
        var enrollments = sp.GetRequiredService<FlowOS.Modules.LearningPaths.Application.Queries.IEnrollmentRepository>();
        await enrollments.AddAsync(plan, CancellationToken.None);
        await enrollments.SaveChangesAsync(CancellationToken.None);
        return (plan.Id.Value, path.Id.Value, first.Id.Value, last.Id.Value);
    }

    // #14065 — the learning plans of a page are the published ones anybody reads there. «Почати» is the token person's, once; a draft, a personal plan and one's own are refused.
    [Fact]
    public async Task TheLearningPlansOfAPage_AreThePublishedOnes_AndAreStartedByTheCaller_Once()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var teacher = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var stranger = await SignInAsync(factory, client);
        string slug;
        Guid space;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Practitioner.Infrastructure.Persistence.PractitionerDbContext>();
            var actor = new PlatformActorId(teacher.UserId);
            var profile = await db.Set<FlowOS.Modules.Practitioner.Domain.Aggregates.PractitionerProfile>().SingleAsync(p => p.ActorId == actor);
            if (!profile.IsLinkable)
                profile.Activate();
            slug = profile.Slug.Value;
            await db.SaveChangesAsync();
            space = (await scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Platform.Application.Tenants.ITenantRepository>().FindBySlugAsync(DemoBookableStandScenario.TenantSlug, CancellationToken.None))!.Id.Value;
        }

        var (_, theirs, _, _) = await EnrolIntoAPlanAsync(factory, teacher.UserId, stranger.UserId);
        var owner = FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner.Studio(new FlowOS.BuildingBlocks.Domain.Tenancy.TenantId(space));
        var ofSpace = await PublishAPlanAsync(factory, owner, published: true);
        var draft = await PublishAPlanAsync(factory, owner, published: false);
        var ofTeacher = $"/api/me/catalogue/teachers/{slug}/learning-plans";
        var ofTheSpace = $"/api/me/catalogue/spaces/{DemoBookableStandScenario.TenantSlug}/learning-plans";

        foreach (var (path, plan) in new[] { (ofTeacher, theirs), (ofTheSpace, ofSpace) })
        {
            using (var read = await Json(await SendAsync(client, "GET", path, student.Access)))
            {
                Assert.Contains(read.RootElement.EnumerateArray(), p => p.GetProperty("id").GetGuid() == plan);
                Assert.DoesNotContain(read.RootElement.EnumerateArray(), p => p.GetProperty("id").GetGuid() == draft);
                Assert.DoesNotContain(stranger.UserId.ToString(), read.RootElement.GetRawText(), StringComparison.OrdinalIgnoreCase);
            }

            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(path)).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync($"{path}/{plan}/start", null)).StatusCode);

            var first = await StartedAsync(path, plan);
            Assert.Equal(first, await StartedAsync(path, plan));
            using var mine = await Json(await SendAsync(client, "GET", "/api/me/plans", student.Access));
            Assert.Single(mine.RootElement.EnumerateArray(), p => p.GetProperty("enrollmentId").GetGuid() == first);
        }

        // A plan is started on the page it stands on, and nobody starts their own.
        await RefusedAsync($"{ofTheSpace}/{draft}/start", student.Access, "enrollment.path_not_published");
        await RefusedAsync($"{ofTheSpace}/{theirs}/start", student.Access, "enrollment.path_not_published");
        await RefusedAsync($"{ofTeacher}/{theirs}/start", teacher.Access, "enrollment.cannot_enrol_in_own_plan");

        foreach (var absent in new[] { "/api/me/catalogue/teachers/nobody-has-this/learning-plans", "/api/me/catalogue/spaces/no-such-space/learning-plans" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", absent, student.Access)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "POST", $"{absent}/{ofSpace}/start", student.Access)).StatusCode);
        }

        // The studio of a review account is there for that account alone (DEC-401).
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Platform.Infrastructure.Persistence.PlatformDbContext>();
            (await db.Users.FindAsync(teacher.UserId))!.MarkAsReviewAccount(TimeProvider.System.GetUtcNow(), TimeProvider.System.GetUtcNow().AddDays(5));
            await db.SaveChangesAsync();
        }

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", ofTheSpace, stranger.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "POST", $"{ofTheSpace}/{ofSpace}/start", stranger.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "GET", ofTheSpace, teacher.Access)).StatusCode);

        async Task<Guid> StartedAsync(string path, Guid plan)
        {
            using var started = await Json(await SendAsync(client, "POST", $"{path}/{plan}/start", student.Access));
            return started.RootElement.GetProperty("enrollmentId").GetGuid();
        }

        async Task RefusedAsync(string path, string access, string code)
        {
            var refused = await SendAsync(client, "POST", path, access);
            Assert.Equal((HttpStatusCode.Conflict, code), (refused.StatusCode, (await Json(refused)).RootElement.GetProperty("error").GetString()));
        }
    }

    private static async Task<Guid> PublishAPlanAsync(FirstPartyHost factory, FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, bool published)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
        var path = FlowOS.Modules.LearningPaths.Domain.Aggregates.LearningPath.Create(owner, $"plan-{Guid.NewGuid():N}", "Основи", now);
        path.AddStep("Стійка", null, isRequired: true, now);
        if (published)
            path.Publish(now);
        var paths = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.LearningPaths.Application.Queries.ILearningPathRepository>();
        await paths.AddAsync(path, CancellationToken.None);
        await paths.SaveChangesAsync(CancellationToken.None);
        return path.Id.Value;
    }

    // #13932 — a request for a class is its author's alone; the domain's refusals keep their codes.
    [Fact]
    public async Task ARequestForAClass_IsSentReadAndEndedByItsAuthor_AndByNobodyElse()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync(("Release:Relationships:Seek", "true"));
        var client = factory.CreateClient();
        var author = (await SignInAsync(factory, client)).Access;
        var other = (await SignInAsync(factory, client)).Access;
        const string Root = "/api/me/requests";
        const string Hatha = """{"discipline":"Hatha","format":"Group","days":"Tuesday, Thursday","parts":"Evening","level":"Beginner","city":"kyiv","district":"podil"}""";

        using var sent = await Json(await PostJsonAsync(client, Root, author, Hatha));
        var id = sent.RootElement.GetProperty("id").GetGuid();

        using var own = await Json(await SendAsync(client, "GET", Root, author));
        var row = own.RootElement.EnumerateArray().Single();
        Assert.Equal(id, row.GetProperty("id").GetGuid());
        Assert.Equal(("Group", "Tuesday, Thursday", "Evening", "Поділ", "Live"),
            (row.GetProperty("format").GetString(), row.GetProperty("days").GetString(), row.GetProperty("parts").GetString(), row.GetProperty("place").GetString(), row.GetProperty("state").GetString()));

        Assert.Equal(("Хатха", "Hatha"), (await DisciplineAsync("uk"), await DisciplineAsync("en")));
        async Task<string?> DisciplineAsync(string language)
        {
            using var list = await JsonInAsync(client, language, Root, author);
            return list.RootElement.EnumerateArray().Single().GetProperty("discipline").GetString();
        }

        using var theirs = await Json(await SendAsync(client, "GET", Root, other));
        Assert.Empty(theirs.RootElement.EnumerateArray());
        foreach (var act in new[] { "renew", "withdraw" })
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "POST", $"{Root}/{id}/{act}", other)).StatusCode);

        foreach (var (body, status, error) in new[]
        {
            ("{}", HttpStatusCode.BadRequest, "invalid_request"),
            ("""{"format":99,"days":"Monday","parts":"Day","city":"kyiv"}""", HttpStatusCode.BadRequest, "invalid_request"),
            ("""{"format":"Group","days":"Monday","parts":"Day","city":"atlantis"}""", HttpStatusCode.Conflict, "relationships.seek_city_unknown"),
            ("""{"format":"Online","days":"Monday","parts":"Day","discipline":"no-such"}""", HttpStatusCode.Conflict, "relationships.interest_discipline_unknown"),
        })
        {
            var refused = await PostJsonAsync(client, Root, author, body);
            Assert.Equal((status, error), (refused.StatusCode, (await Json(refused)).RootElement.GetProperty("error").GetString()));
        }

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "POST", $"{Root}/{id}/renew", author)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "POST", $"{Root}/{id}/withdraw", author)).StatusCode);
        using var after = await Json(await SendAsync(client, "GET", Root, author));
        Assert.Empty(after.RootElement.EnumerateArray());
        var again = await SendAsync(client, "POST", $"{Root}/{id}/withdraw", author);
        Assert.Equal((HttpStatusCode.Conflict, "relationships.interest_request_not_open"), (again.StatusCode, (await Json(again)).RootElement.GetProperty("error").GetString()));
    }

    // #14038 — the form of a link: whose it is, one request through it however often it is sent, and what was sent for its author alone.
    [Fact]
    public async Task ARequestThroughALink_GoesToWhoseItIs_Once_AndIsReadBackByItsAuthorOnly()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync(("Release:Relationships:Seek", "true"));
        var client = factory.CreateClient();
        var author = (await SignInAsync(factory, client)).Access;
        var other = (await SignInAsync(factory, client)).Access;
        var space = $"/api/me/catalogue/spaces/{DemoBookableStandScenario.TenantSlug}/request";

        using var form = await Json(await SendAsync(client, "GET", space, author));
        Assert.Equal(("Space", DemoBookableStandScenario.TenantSlug), (form.RootElement.GetProperty("kind").GetString(), form.RootElement.GetProperty("slug").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(form.RootElement.GetProperty("name").GetString()));
        Assert.Equal(["areaLine", "disciplines", "kind", "logoRef", "name", "slug"], form.RootElement.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));

        const string Choice = """{"format":"Group","days":"Tuesday, Thursday","parts":"Evening"}""";
        using var sent = await Json(await PostJsonAsync(client, space, author, Choice));
        using var repeated = await Json(await PostJsonAsync(client, space, author, Choice));
        var id = sent.RootElement.GetProperty("id").GetGuid();
        Assert.Equal(id, repeated.RootElement.GetProperty("id").GetGuid());
        using var mine = await Json(await SendAsync(client, "GET", "/api/me/requests", author));
        Assert.Equal(id, mine.RootElement.EnumerateArray().Single().GetProperty("id").GetGuid());

        using var told = await Json(await SendAsync(client, "GET", $"{space}/{id}", author));
        var request = told.RootElement.GetProperty("request");
        Assert.Equal(("Group", "Tuesday, Thursday", "Evening"), (request.GetProperty("format").GetString(), request.GetProperty("days").GetString(), request.GetProperty("parts").GetString()));
        Assert.True(told.RootElement.GetProperty("expiresAtUtc").GetDateTimeOffset() > default(DateTimeOffset));

        foreach (var (path, person) in new[] { ($"{space}/{id}", other), ($"/api/me/requests/{id}", author), ($"{space}/{Guid.NewGuid()}", author) })
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", path, person)).StatusCode);

        foreach (var of in new[] { "spaces", "teachers" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", $"/api/me/catalogue/{of}/nobody-here/request", author)).StatusCode);
            var refused = await PostJsonAsync(client, $"/api/me/catalogue/{of}/nobody-here/request", author, Choice);
            Assert.Equal((HttpStatusCode.NotFound, "not_found"), (refused.StatusCode, (await Json(refused)).RootElement.GetProperty("error").GetString()));
        }

        var bad = await PostJsonAsync(client, space, author, """{"format":99,"days":"Monday","parts":"Day"}""");
        Assert.Equal((HttpStatusCode.BadRequest, "invalid_request"), (bad.StatusCode, (await Json(bad)).RootElement.GetProperty("error").GetString()));
    }

    // #13942 — a report from the app is the token's person's: their name and confirmed address come from the account, and its text opens their conversation with support in the language of the app.
    [Theory]
    [InlineData("uk", "Ідея · Додайте темну тему")]
    [InlineData("en", "Idea · Додайте темну тему")]
    public async Task AReportAboutFlowOS_IsStoredAsItsSenders_AndOpensTheirConversation(string language, string firstMessage)
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var sender = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);
        var space = Guid.NewGuid();

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/me/feedback")
        {
            Content = new StringContent($$"""{"kind":"Idea","message":"  Додайте темну тему ","space":"{{space}}","handOver":true}""", System.Text.Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", sender.Access);
        request.Headers.AcceptLanguage.ParseAdd(language);
        using var receipt = await Json(await client.SendAsync(request));

        Guid? thread;
        using (var scope = factory.Services.CreateScope())
        {
            var stored = await scope.ServiceProvider.GetRequiredService<PlatformDbContext>().FeedbackSubmissions.AsNoTracking().SingleAsync();
            Assert.Equal(receipt.RootElement.GetProperty("number").GetInt32(), stored.Number);
            Assert.Equal((FeedbackKind.Idea, "Додайте темну тему", FeedbackReplyChannel.Conversation, (Guid?)space, true),
                (stored.Kind, stored.Message, stored.ReplyChannel, stored.ContextSpaceId, stored.HandOverAllowed));
            Assert.Equal(DemoBookableStandScenario.HostEmail, stored.Email?.Value, ignoreCase: true);
            Assert.False(string.IsNullOrWhiteSpace(stored.Name));
            thread = stored.SupportThreadId;
        }

        using var conversation = await Json(await SendAsync(client, "GET", $"/api/me/conversations/{thread}", sender.Access));
        Assert.Equal(firstMessage, conversation.RootElement.GetProperty("messages").EnumerateArray().Single().GetProperty("text").GetString());
    }

    // The app's door has the throttle of the web's form (#4153), narrower than the limit of a person.
    [Fact]
    public async Task ReportsAboutFlowOS_OverTheLimitOfTheForm_AreRefused_AndNotStored()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var sender = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);
        const int PermitLimit = 5; // the default of the "feedback" policy

        for (var i = 0; i < PermitLimit; i++)
            Assert.Equal(HttpStatusCode.OK, (await PostJsonAsync(client, "/api/me/feedback", sender.Access, """{"kind":"Bug","message":"Words"}""")).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await PostJsonAsync(client, "/api/me/feedback", sender.Access, """{"kind":"Bug","message":"Words"}""")).StatusCode);

        using var scope = factory.Services.CreateScope();
        Assert.Equal(PermitLimit, await scope.ServiceProvider.GetRequiredService<PlatformDbContext>().FeedbackSubmissions.CountAsync());
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"kind":"Bug","message":"   "}""")]
    [InlineData("""{"message":"Words"}""")]
    [InlineData("""{"kind":"Duplicate","message":"Words"}""")]
    [InlineData("""{"kind":"Praise","message":"Words"}""")]
    [InlineData("""{"kind":"Bug","message":"Words","handOver":true}""")]
    [InlineData("""{"kind":"Bug","message":"Words","space":"00000000-0000-0000-0000-000000000000"}""")]
    public async Task AReportAboutFlowOS_ThatIsNotWhole_IsRefused(string body)
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var person = (await SignInAsync(factory, client)).Access;

        var refused = await PostJsonAsync(client, "/api/me/feedback", person, body);

        Assert.Equal((HttpStatusCode.BadRequest, "invalid_request"), (refused.StatusCode, (await Json(refused)).RootElement.GetProperty("error").GetString()));
    }

    // #13932 — the release flag is the server's: while it is off the app is told so and leaves the page.
    [Fact]
    public async Task RequestsForAClass_WithTheFlagOff_AreNotServed()
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var person = (await SignInAsync(factory, client)).Access;

        foreach (var (method, path) in new[] { ("GET", ""), ("POST", ""), ("POST", $"/{Guid.NewGuid()}/renew"), ("POST", $"/{Guid.NewGuid()}/withdraw"), ("GET", $"/{Guid.NewGuid()}") }
            .Select(r => (r.Item1, Path: "/api/me/requests" + r.Item2))
            .Concat(new[] { "spaces", "teachers" }.SelectMany(of => new[] { ("GET", $"/api/me/catalogue/{of}/any/request"), ("POST", $"/api/me/catalogue/{of}/any/request"), ("GET", $"/api/me/catalogue/{of}/any/request/{Guid.NewGuid()}") })))
        {
            var refused = await SendAsync(client, method, path, person);
            Assert.Equal((HttpStatusCode.NotFound, "seek_off"), (refused.StatusCode, (await Json(refused)).RootElement.GetProperty("error").GetString()));
        }
    }

    // #13905 — a membership is read and changed by the people on it, each within their part; for anybody else it does not exist.
    [Fact]
    public async Task ASharedMembership_IsTheOwnersToChange_AMembersToLeave_AndNobodyElses()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync(("Release:Memberships:Shared", "true"));
        var client = factory.CreateClient();
        var owner = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);
        var member = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var stranger = await SignInAsync(factory, client);
        var (id, memberCard) = await ShareAMembershipAsync(factory, owner.UserId, member.UserId);
        var path = $"/api/me/memberships/{id}";

        using var ownersRow = await Json(await SendAsync(client, "GET", "/api/me/memberships", owner.Access));
        using var membersRow = await Json(await SendAsync(client, "GET", "/api/me/memberships", member.Access));
        using var strangersRow = await Json(await SendAsync(client, "GET", "/api/me/memberships", stranger.Access));
        Assert.True(Row(ownersRow).GetProperty("isOwner").GetBoolean());
        Assert.False(Row(membersRow).GetProperty("isOwner").GetBoolean());
        Assert.Empty(strangersRow.RootElement.EnumerateArray());

        using var people = await Json(await SendAsync(client, "GET", path, owner.Access));
        Assert.Equal(2, people.RootElement.GetProperty("shared").GetProperty("members").GetArrayLength());
        Assert.True(people.RootElement.GetProperty("shared").GetProperty("takesInvites").GetBoolean());
        using var own = await Json(await SendAsync(client, "GET", path, member.Access));
        Assert.Empty(own.RootElement.GetProperty("shared").GetProperty("members").EnumerateArray());
        using var nothing = await Json(await SendAsync(client, "GET", path, stranger.Access));
        Assert.Equal(JsonValueKind.Null, nothing.RootElement.GetProperty("shared").ValueKind);

        // Neither a member nor a stranger gives the membership to others, and a stranger does not touch who is on it.
        foreach (var other in new[] { member.Access, stranger.Access })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "POST", path + "/invites", other)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync(client, path + "/children", other, "{\"name\":\"Марко\"}")).StatusCode);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "DELETE", $"{path}/members/{memberCard}", stranger.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "POST", path + "/leave", stranger.Access)).StatusCode);

        using (var invite = await Json(await SendAsync(client, "POST", path + "/invites", owner.Access)))
            Assert.NotEmpty(invite.RootElement.GetProperty("code").GetString()!);
        foreach (var refused in new[] { "{}", "{\"name\":\" \"}", JsonSerializer.Serialize(new { name = new string('a', 201) }) })
            Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(client, path + "/children", owner.Access, refused)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PostJsonAsync(client, path + "/children", owner.Access, "{\"name\":\"Марко\"}")).StatusCode);

        // Three seats, three people: the next one is refused with the code of the domain.
        var full = await SendAsync(client, "POST", path + "/invites", owner.Access);
        Assert.Equal((HttpStatusCode.Conflict, "membership.members_full"), (full.StatusCode, (await Json(full)).RootElement.GetProperty("error").GetString()));

        using var withChild = await Json(await SendAsync(client, "GET", path, owner.Access));
        var child = withChild.RootElement.GetProperty("shared").GetProperty("members").EnumerateArray().Single(m => m.GetProperty("isChild").GetBoolean()).GetProperty("clientId").GetGuid();
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "DELETE", $"{path}/members/{child}", member.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "DELETE", $"{path}/members/{child}", owner.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "POST", path + "/leave", member.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "POST", path + "/leave", member.Access)).StatusCode);
        using var alone = await Json(await SendAsync(client, "GET", path, owner.Access));
        Assert.Single(alone.RootElement.GetProperty("shared").GetProperty("members").EnumerateArray());

        JsonElement Row(JsonDocument rows) => rows.RootElement.EnumerateArray().Single(r => r.GetProperty("membershipId").GetGuid() == id);
    }

    // #14072 — the link lets in the person of the token, once; to the next one it is a used link, and a code nobody was given is not found.
    [Fact]
    public async Task AnInvitationToAMembership_IsAcceptedByThePersonOfTheToken_Once()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync(("Release:Memberships:Shared", "true"));
        var client = factory.CreateClient();
        var owner = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);
        var member = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var guest = await SignInAsync(factory, client);
        var late = await SignInAsync(factory, client);
        var (id, _) = await ShareAMembershipAsync(factory, owner.UserId, member.UserId);
        var at = "/api/me/m/" + await InviteAsync(factory, id);

        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, "GET", at, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(client, "POST", at + "/joining", null)).StatusCode);
        foreach (var nothing in new[] { "/api/me/m/not-a-code", "/api/me/m/" + FlowOS.Modules.Memberships.Domain.ValueObjects.GiftCode.New().Value })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", nothing, guest.Access)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "POST", nothing + "/joining", guest.Access)).StatusCode);
        }

        Assert.Equal("AlreadyOn", await StateAsync("GET", at, member));
        Assert.Equal("Offer", await StateAsync("GET", at, guest));
        Assert.Equal("Joined", await StateAsync("POST", at + "/joining", guest));
        Assert.Equal("AlreadyOn", await StateAsync("POST", at + "/joining", guest));
        Assert.Equal("Gone", await StateAsync("GET", at, late));
        Assert.Equal("Gone", await StateAsync("POST", at + "/joining", late));

        Assert.True(await HasItAsync(guest));
        Assert.False(await HasItAsync(late));

        async Task<string?> StateAsync(string method, string path, Shell person)
        {
            using var sheet = await Json(await SendAsync(client, method, path, person.Access));
            Assert.Equal("Сімейний", sheet.RootElement.GetProperty("planName").GetString());
            return sheet.RootElement.GetProperty("state").GetString();
        }

        async Task<bool> HasItAsync(Shell person)
        {
            using var rows = await Json(await SendAsync(client, "GET", "/api/me/memberships", person.Access));
            return rows.RootElement.EnumerateArray().Any(r => r.GetProperty("membershipId").GetGuid() == id);
        }
    }

    // #14072 — with shared memberships off a live link answers as one that never was, and a press adds nobody.
    [Fact]
    public async Task WithSharedMembershipsOff_AnInvitation_IsNotFound()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync(("Release:Memberships:Shared", "false"));
        var client = factory.CreateClient();
        var owner = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);
        var member = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var guest = await SignInAsync(factory, client);
        var (id, _) = await ShareAMembershipAsync(factory, owner.UserId, member.UserId);
        var at = "/api/me/m/" + await InviteAsync(factory, id);

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", at, guest.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "POST", at + "/joining", guest.Access)).StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Memberships.Infrastructure.Persistence.MembershipsDbContext>();
        Assert.Null((await db.Set<FlowOS.Modules.Memberships.Domain.Aggregates.MembershipInvite>().SingleAsync()).AcceptedAt);
    }

    // #14072 — links of gifts and of invitations spend one count, and past it nothing is said about the code.
    [Fact]
    public async Task AnInvitation_SpendsTheCountOfTheGiftLinks()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync(("Release:Memberships:Shared", "true"), ("RateLimiting:GiftLink:LookupPerIpPermitLimit", "1"));
        var client = factory.CreateClient();
        var guest = await SignInAsync(factory, client);

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", "/api/me/gift/not-a-code", guest.Access)).StatusCode);

        foreach (var (method, path) in new[] { ("GET", "/api/me/m/not-a-code"), ("POST", "/api/me/m/not-a-code/joining") })
        {
            var refused = await SendAsync(client, method, path, guest.Access);
            Assert.Equal((HttpStatusCode.TooManyRequests, "gift_lookups_spent"), (refused.StatusCode, (await Json(refused)).RootElement.GetProperty("error").GetString()));
        }
    }

    private static async Task<string> InviteAsync(FirstPartyHost factory, Guid membership)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Memberships.Infrastructure.Persistence.MembershipsDbContext>();
        var id = new FlowOS.Modules.Memberships.Domain.ValueObjects.MembershipId(membership);
        var family = await db.Set<FlowOS.Modules.Memberships.Domain.Aggregates.Membership>().SingleAsync(m => m.Id == id);
        var code = FlowOS.Modules.Memberships.Domain.ValueObjects.GiftCode.New();
        db.Add(FlowOS.Modules.Memberships.Domain.Aggregates.MembershipInvite.Create(family.TenantId, id, PlatformActorId.New(), code, scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow()));
        await db.SaveChangesAsync();
        return code.Value;
    }

    private static async Task<(Guid Membership, Guid MemberCard)> ShareAMembershipAsync(FirstPartyHost factory, Guid owner, Guid member)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var principal = await sp.GetRequiredService<FlowOS.Web.Shell.IPersonPrincipalReader>().ReadAsync(new PlatformActorId(owner));
        var space = new TenantId(Guid.Parse(principal!.FindFirst("tenant_id")!.Value));
        var now = sp.GetRequiredService<TimeProvider>().GetUtcNow();
        var family = FlowOS.Modules.Memberships.Domain.Aggregates.Membership.Create(space, await CardAsync(owner), "Сімейний", 8, now.AddDays(-1), now.AddDays(30), purchasedAt: now, seats: 3, allowsChildren: true);
        var memberCard = await CardAsync(member);
        family.AddMember(memberCard, isChild: false, now);
        var memberships = sp.GetRequiredService<FlowOS.Modules.Memberships.Application.Queries.IMembershipRepository>();
        await memberships.AddAsync(family, CancellationToken.None);
        await memberships.SaveChangesAsync(CancellationToken.None);
        return (family.Id.Value, memberCard.Value);

        async Task<FlowOS.Modules.Memberships.Domain.ValueObjects.MembershipClientId> CardAsync(Guid actor)
        {
            var clients = sp.GetRequiredService<FlowOS.Modules.CRM.Application.Queries.IClientRepository>();
            var card = (await clients.GetByLinkedActorAcrossTenantsAsync(new PlatformActorId(actor), CancellationToken.None)).FirstOrDefault(c => c.TenantId == space);
            if (card is null)
            {
                card = FlowOS.Modules.CRM.Domain.Aggregates.Client.CreateLinked(space, new PlatformActorId(actor), $"{actor:N}@example.com");
                await clients.AddAsync(card, CancellationToken.None);
                await clients.SaveChangesAsync(CancellationToken.None);
            }

            return new(card.Id.Value);
        }
    }

    // #13900 — the places are those of the token's person: a student has no space, and a stranger sees nothing of the studio's.
    [Fact]
    public async Task TheMenu_IsTheTokensOwn_InTheAskedLanguage()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var host = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);

        using var hers = await Json(await SendAsync(client, "GET", "/api/me/menu", student.Access));
        using var hosts = await Json(await SendAsync(client, "GET", "/api/me/menu", host.Access));

        Assert.Equal(JsonValueKind.Null, hers.RootElement.GetProperty("space").ValueKind);
        Assert.False(hers.RootElement.GetProperty("teaches").GetBoolean());
        Assert.Equal(DemoBookableStandScenario.StudentEmail, hers.RootElement.GetProperty("person").GetProperty("confirmedEmail").GetString());
        var space = hosts.RootElement.GetProperty("space");
        Assert.NotEmpty(space.GetProperty("name").GetString()!);
        Assert.Contains(space.GetProperty("all").GetProperty("tiles").EnumerateArray(), t => t.GetProperty("key").GetString() == "money");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/me/menu")).StatusCode);

        Assert.NotEqual(await MoneyAsync("uk"), await MoneyAsync("en"));

        async Task<string?> MoneyAsync(string language)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/me/menu");
            request.Headers.Authorization = new("Bearer", host.Access);
            request.Headers.AcceptLanguage.ParseAdd(language);
            using var menu = await Json(await client.SendAsync(request));
            return menu.RootElement.GetProperty("space").GetProperty("all").GetProperty("tiles").EnumerateArray().Single(t => t.GetProperty("key").GetString() == "money").GetProperty("title").GetString();
        }
    }

    [Fact]
    public async Task TheMenusSearch_FindsThePersonsOwnRows()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var other = await SignInAsync(factory, client);
        using var schedule = await Json(await SendAsync(client, "GET", "/api/me/studios/demo-stand/classes", student.Access));
        var slot = schedule.RootElement.GetProperty("slots").EnumerateArray().First();
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", student.Access, $"{{\"slot_id\":\"{slot.GetProperty("id").GetGuid()}\"}}")).StatusCode);
        var words = JsonSerializer.Serialize(new { query = slot.GetProperty("title").GetString() });

        using var cells = await Json(await SendAsync(client, "GET", "/api/me/menu/cells", student.Access));
        using var found = await Json(await PostJsonAsync(client, "/api/me/menu/search", student.Access, words));
        using var theirs = await Json(await PostJsonAsync(client, "/api/me/menu/search", other.Access, words));

        Assert.NotEmpty(cells.RootElement.EnumerateArray());
        Assert.Contains(found.RootElement.EnumerateArray(), h => h.GetProperty("count").GetInt32() > 0 && h.GetProperty("top").GetArrayLength() > 0);
        // #14125: the app opens a found class by itself.
        Assert.Contains(found.RootElement.EnumerateArray().Single(h => h.GetProperty("groupId").GetString() == "actual").GetProperty("top").EnumerateArray(),
            r => r.GetProperty("href").GetString() == $"/me/event/{slot.GetProperty("id").GetGuid()}");
        Assert.Empty(theirs.RootElement.EnumerateArray());
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/me/menu/cells")).StatusCode);
        foreach (var refused in new[] { "{}", "{\"query\":\" \"}", JsonSerializer.Serialize(new { query = new string('a', 101) }) })
            Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(client, "/api/me/menu/search", student.Access, refused)).StatusCode);
    }

    [Fact]
    public async Task TheCalendar_IsTheTokensOwn_AndSaysWhoCreates()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var host = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);
        var other = await SignInAsync(factory, client);
        using var schedule = await Json(await SendAsync(client, "GET", "/api/me/studios/demo-stand/classes", student.Access));
        var slot = schedule.RootElement.GetProperty("slots").EnumerateArray().First();
        var slotId = slot.GetProperty("id").GetGuid();
        var start = slot.GetProperty("startUtc").GetDateTimeOffset();
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", student.Access, $"{{\"slot_id\":\"{slotId}\"}}")).StatusCode);
        var window = $"/api/me/calendar?from={At(start.AddDays(-1))}&to={At(start.AddDays(1))}";

        using var hers = await Json(await SendAsync(client, "GET", window, student.Access));
        using var hosts = await Json(await SendAsync(client, "GET", window, host.Access));
        using var theirs = await Json(await SendAsync(client, "GET", window, other.Access));

        var booked = Assert.Single(Classes(hers), c => c.GetProperty("id").GetGuid() == slotId);
        Assert.Equal("Attending", booked.GetProperty("calendarRole").GetString());
        Assert.Equal(JsonValueKind.String, booked.GetProperty("bookingId").ValueKind);
        Assert.False(hers.RootElement.GetProperty("creates").GetBoolean());
        Assert.True(hosts.RootElement.GetProperty("creates").GetBoolean());
        Assert.Contains(Classes(hosts), c => c.GetProperty("id").GetGuid() == slotId && c.GetProperty("calendarRole").GetString() is "Teaching" or "OwnSpace");
        Assert.Empty(Classes(theirs));
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "GET", window.Replace("/calendar?", "/calendar/followed?", StringComparison.Ordinal), student.Access)).StatusCode);

        static IEnumerable<JsonElement> Classes(JsonDocument answer) => answer.RootElement.GetProperty("classes").EnumerateArray();
    }

    [Theory]
    [InlineData("/api/me/calendar")]
    [InlineData("/api/me/calendar/followed")]
    public async Task ACalendarWithNoWindow_OrWithAYear_IsRefused(string path)
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var person = await SignInAsync(factory, client);
        var from = new DateTimeOffset(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);

        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, "GET", path, person.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, "GET", $"{path}?from={At(from)}&to={At(from.AddYears(1))}", person.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(client, "GET", $"{path}?from={At(from)}&to={At(from)}", person.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(client, "GET", $"{path}?from={At(from)}&to={At(from.AddDays(42))}", person.Access)).StatusCode);
    }

    private static string At(DateTimeOffset instant) => Uri.EscapeDataString(instant.ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture));

    // #13892 — a conversation is its two sides' own. The student writes to the space and to «Підтримка FlowOS»; the host has the space's conversation in their list and can mark it, but it opens on the web; to anyone else it does not exist.
    [Fact]
    public async Task AConversation_IsItsSidesOnly_AndTheSpacesSideOpensOnTheWeb()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var host = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);
        var other = await SignInAsync(factory, client);
        using var schedule = await Json(await SendAsync(client, "GET", "/api/me/studios/demo-stand/classes", student.Access));
        var slot = schedule.RootElement.GetProperty("slots").EnumerateArray().First().GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", student.Access, $"{{\"slot_id\":\"{slot}\"}}")).StatusCode);
        var id = await WriteAsTheSpaceAsync(factory, host.UserId, student.UserId, "Чекаємо на вас");
        var path = $"/api/me/conversations/{id}";

        var row = await RowAsync(student.Access, id);
        Assert.Equal(("Space", 1), (row.GetProperty("counterpartKind").GetString(), row.GetProperty("unreadCount").GetInt32()));
        Assert.Equal(1, await UnreadAsync(student.Access));

        Assert.Equal(HttpStatusCode.OK, (await PostJsonAsync(client, path + "/messages", student.Access, "{\"text\":\"Дякую, буду\"}")).StatusCode);
        using (var thread = await Json(await SendAsync(client, "GET", path, student.Access)))
            Assert.Equal(["Чекаємо на вас", "Дякую, буду"], thread.RootElement.GetProperty("messages").EnumerateArray().Select(m => m.GetProperty("text").GetString()));
        using (var hits = await Json(await PostJsonAsync(client, path + "/search", student.Access, "{\"text\":\"чекаємо\"}")))
            Assert.Single(hits.RootElement.EnumerateArray());
        var now = At(TimeProvider.System.GetUtcNow());
        Assert.Equal(HttpStatusCode.NoContent, (await PostJsonAsync(client, path + "/read", student.Access, $"{{\"upTo\":\"{Uri.UnescapeDataString(now)}\"}}")).StatusCode);
        Assert.Equal(0, await UnreadAsync(student.Access));

        // #14135 — a block: the host's message is refused as not delivered, the row says it is blocked and counts nothing, and a stranger blocks nothing.
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "PUT", path + "/block", other.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "PUT", path + "/block", student.Access)).StatusCode);
        Assert.True((await RowAsync(student.Access, id)).GetProperty("isBlockedByMe").GetBoolean());
        Assert.False((await RowAsync(host.Access, id)).GetProperty("isBlockedByMe").GetBoolean());
        var space = (await RowAsync(host.Access, id)).GetProperty("actingForSpaceId").GetGuid();
        using (var scope = factory.Services.CreateScope())
        {
            var undelivered = await scope.ServiceProvider.GetRequiredService<FlowOS.Web.Conversations.IConversationsClient>().SendAsync(host.UserId, space, id, "Ще раз", null, default);
            Assert.Equal((FlowOS.Web.Conversations.ConversationsResultKind.Refused, "conversations.not_delivered"), (undelivered.Kind, undelivered.Message));
        }

        Assert.Equal(HttpStatusCode.Conflict, (await PostJsonAsync(client, path + "/messages", student.Access, "{\"text\":\"А я пишу\"}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "DELETE", path + "/block", student.Access)).StatusCode);
        Assert.False((await RowAsync(student.Access, id)).GetProperty("isBlockedByMe").GetBoolean());

        // #14135 — a complaint about the space's message goes to the person's conversation with support, in their words; a stranger's is «not found», one's own message is refused.
        Guid written, own;
        using (var thread = await Json(await SendAsync(client, "GET", path, student.Access)))
        {
            var messages = thread.RootElement.GetProperty("messages").EnumerateArray().Select(m => m.GetProperty("id").GetGuid()).ToList();
            (written, own) = (messages[0], messages[1]);
        }

        string Complaint(Guid message, string reason) => $"{{\"messageId\":\"{message}\",\"reason\":\"{reason}\",\"details\":\"Вже не вперше\"}}";
        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync(client, path + "/reports", other.Access, Complaint(written, "Threat"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(client, path + "/reports", student.Access, Complaint(written, "Nonsense"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await PostJsonAsync(client, path + "/reports", student.Access, Complaint(own, "Threat"))).StatusCode);
        Guid support;
        using (var sent = await Json(await PostJsonAsync(client, path + "/reports", student.Access, Complaint(written, "Threat"))))
            support = sent.RootElement.GetProperty("id").GetGuid();
        using (var thread = await Json(await SendAsync(client, "GET", $"/api/me/conversations/{support}", student.Access)))
            Assert.EndsWith("\nВже не вперше", thread.RootElement.GetProperty("messages").EnumerateArray().Last().GetProperty("text").GetString(), StringComparison.Ordinal);
        using (var scope = factory.Services.CreateScope())
        {
            var complaint = (await scope.ServiceProvider.GetRequiredService<FlowOS.Web.Platform.ISupportInboxAdminClient>().GetThreadAsync(support, default))!.Complaint!;
            Assert.Equal((space, "Чекаємо на вас"), (complaint.About.Id, complaint.Text));
        }

        // The host: the row is there with the space's name, the conversation itself is the web's.
        Assert.Equal(JsonValueKind.String, (await RowAsync(host.Access, id)).GetProperty("actingForSpaceId").ValueKind);
        Assert.Equal(1, await UnreadAsync(host.Access));
        var open = await SendAsync(client, "GET", path, host.Access);
        Assert.Equal(HttpStatusCode.Conflict, open.StatusCode);
        Assert.Contains("opens_on_web", await open.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync(client, path + "/messages", host.Access, "{\"text\":\"Від себе\"}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PostJsonAsync(client, path + "/read", host.Access, $"{{\"upTo\":\"{Uri.UnescapeDataString(now)}\"}}")).StatusCode);
        Assert.Equal(0, await UnreadAsync(host.Access));

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", path, other.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync(client, path + "/messages", other.Access, "{\"text\":\"Чужа\"}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync(client, path + "/search", other.Access, "{\"text\":\"чекаємо\"}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync(client, path + "/read", other.Access, $"{{\"upTo\":\"{Uri.UnescapeDataString(now)}\"}}")).StatusCode);

        async Task<JsonElement> RowAsync(string token, Guid conversation)
        {
            using var list = await Json(await SendAsync(client, "GET", "/api/me/conversations", token));
            return Assert.Single(list.RootElement.EnumerateArray(), r => r.GetProperty("conversationId").GetGuid() == conversation).Clone();
        }

        async Task<int> UnreadAsync(string token)
        {
            using var answer = await Json(await SendAsync(client, "GET", "/api/me/conversations/unread", token));
            return answer.RootElement.GetProperty("count").GetInt32();
        }
    }

    // The list has the conversations of every space the person runs, read from the account; the sign-in names one of them at most. The mark goes to the side the row is of.
    [Fact]
    public async Task TheConversationOfASpaceTheSignInDoesNotName_IsMarkedAsRead()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var host = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);
        var second = await SignInAsync(factory, client);
        using var schedule = await Json(await SendAsync(client, "GET", "/api/me/studios/demo-stand/classes", student.Access));
        var slot = schedule.RootElement.GetProperty("slots").EnumerateArray().First().GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", student.Access, $"{{\"slot_id\":\"{slot}\"}}")).StatusCode);
        var id = await WriteAsTheSpaceAsync(factory, host.UserId, student.UserId, "Чекаємо на вас");
        Assert.Equal(HttpStatusCode.OK, (await PostJsonAsync(client, $"/api/me/conversations/{id}/messages", student.Access, "{\"text\":\"Дякую, буду\"}")).StatusCode);
        using (var scope = factory.Services.CreateScope())
        {
            var principals = scope.ServiceProvider.GetRequiredService<FlowOS.Web.Shell.IPersonPrincipalReader>();
            var space = Guid.Parse((await principals.ReadAsync(new(host.UserId)))!.FindFirst("tenant_id")!.Value);
            var db = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Platform.Infrastructure.Persistence.PlatformDbContext>();
            db.SpaceMembers.Add(FlowOS.Modules.Platform.Domain.Access.SpaceMember.CreateOwner(new(space), new(second.UserId), TimeProvider.System.GetUtcNow()));
            await db.SaveChangesAsync();
            Assert.Null((await principals.ReadAsync(new(second.UserId)))?.FindFirst("tenant_id"));
        }

        Assert.Equal(1, await UnreadAsync());
        var now = Uri.UnescapeDataString(At(TimeProvider.System.GetUtcNow()));
        Assert.Equal(HttpStatusCode.NoContent, (await PostJsonAsync(client, $"/api/me/conversations/{id}/read", second.Access, $"{{\"upTo\":\"{now}\"}}")).StatusCode);
        Assert.Equal(0, await UnreadAsync());

        async Task<int> UnreadAsync()
        {
            using var list = await Json(await SendAsync(client, "GET", "/api/me/conversations", second.Access));
            return Assert.Single(list.RootElement.EnumerateArray(), r => r.GetProperty("conversationId").GetGuid() == id).GetProperty("unreadCount").GetInt32();
        }
    }

    // #13941 — «Написати»: the pair's one conversation, started by the token's person as themselves; whom they may not write to does not exist for them.
    [Fact]
    public async Task ANewConversation_IsStartedByThePersonAsThemselves_AndOnlyWithWhomTheyMayWriteTo()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var host = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);
        var stranger = await SignInAsync(factory, client);
        using var schedule = await Json(await SendAsync(client, "GET", "/api/me/studios/demo-stand/classes", student.Access));
        var slot = schedule.RootElement.GetProperty("slots").EnumerateArray().First().GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Created, (await PostJsonAsync(client, "/api/me/bookings", student.Access, $"{{\"slot_id\":\"{slot}\"}}")).StatusCode);
        Guid space;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var principal = await scope.ServiceProvider.GetRequiredService<FlowOS.Web.Shell.IPersonPrincipalReader>().ReadAsync(new PlatformActorId(host.UserId));
            space = Guid.Parse(principal!.FindFirst("tenant_id")!.Value);
            await scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Relationships.Application.Commands.EstablishTeacherEdgeHandler>()
                .HandleAsync(new(new PlatformActorId(host.UserId), new PlatformActorId(student.UserId)), CancellationToken.None);
        }

        foreach (var (counterpart, kind) in new[] { ($"/api/me/people/{host.UserId}", "Person"), ($"/api/me/spaces/{space}", "Space") })
        {
            using (var empty = await Json(await SendAsync(client, "GET", counterpart + "/conversation", student.Access)))
            {
                Assert.Equal(JsonValueKind.Null, empty.RootElement.GetProperty("existingConversationId").ValueKind);
                Assert.False(string.IsNullOrWhiteSpace(empty.RootElement.GetProperty("counterpartName").GetString()));
            }

            var blank = await PostJsonAsync(client, counterpart + "/messages", student.Access, "{\"text\":\" \"}");
            Assert.Equal(HttpStatusCode.Conflict, blank.StatusCode);
            Assert.StartsWith("conversations.", (await Json(blank)).RootElement.GetProperty("error").GetString(), StringComparison.Ordinal);
            Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(client, counterpart + "/messages", student.Access, "[]")).StatusCode);

            using var first = await Json(await PostJsonAsync(client, counterpart + "/messages", student.Access, "{\"text\":\"Добрий день\"}"));
            var id = first.RootElement.GetProperty("id").GetGuid();
            using (var again = await Json(await PostJsonAsync(client, counterpart + "/messages", student.Access, "{\"text\":\"І ще одне\"}")))
                Assert.Equal(id, again.RootElement.GetProperty("id").GetGuid());
            using (var known = await Json(await SendAsync(client, "GET", counterpart + "/conversation", student.Access)))
                Assert.Equal(id, known.RootElement.GetProperty("existingConversationId").GetGuid());
            using var thread = await Json(await SendAsync(client, "GET", $"/api/me/conversations/{id}", student.Access));
            Assert.Equal(kind, thread.RootElement.GetProperty("header").GetProperty("counterpartKind").GetString());
            Assert.Equal(["Добрий день", "І ще одне"], thread.RootElement.GetProperty("messages").EnumerateArray().Select(m => m.GetProperty("text").GetString()));

            // For a stranger the same address answers as one nobody has.
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", counterpart + "/conversation", stranger.Access)).StatusCode);
            var nobody = counterpart[..counterpart.LastIndexOf('/')] + $"/{Guid.NewGuid()}/messages";
            var refused = await PostJsonAsync(client, counterpart + "/messages", stranger.Access, "{\"text\":\"Хто ви?\"}");
            var unknown = await PostJsonAsync(client, nobody, stranger.Access, "{\"text\":\"Хто ви?\"}");
            Assert.False(refused.IsSuccessStatusCode);
            Assert.Equal((unknown.StatusCode, await unknown.Content.ReadAsStringAsync()), (refused.StatusCode, await refused.Content.ReadAsStringAsync()));
        }

        // Not to oneself, and not to the space one leads.
        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync(client, $"/api/me/people/{host.UserId}/messages", host.Access, "{\"text\":\"Собі\"}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostJsonAsync(client, $"/api/me/spaces/{space}/messages", host.Access, "{\"text\":\"Собі\"}")).StatusCode);
    }

    [Fact]
    public async Task TheFirstMessageToSupport_StartsTheCallersConversation_AndAnEmptyOneIsRefusedInTheDomainsWords()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var person = await SignInAsync(factory, client);
        var other = await SignInAsync(factory, client);

        var empty = await PostJsonAsync(client, "/api/me/support/messages", person.Access, "{\"text\":\" \"}");
        Assert.Equal(HttpStatusCode.Conflict, empty.StatusCode);
        using (var refusal = await Json(empty))
            Assert.StartsWith("conversations.", refusal.RootElement.GetProperty("error").GetString(), StringComparison.Ordinal);

        Assert.Equal(JsonValueKind.Null, await ExistingAsync(person.Access));
        Assert.Equal(HttpStatusCode.OK, (await PostJsonAsync(client, "/api/me/support/messages", person.Access, "{\"text\":\"Не бачу запису\"}")).StatusCode);

        Assert.Equal(JsonValueKind.String, await ExistingAsync(person.Access));
        Assert.Equal(JsonValueKind.Null, await ExistingAsync(other.Access));

        async Task<JsonValueKind> ExistingAsync(string token)
        {
            using var answer = await Json(await SendAsync(client, "GET", "/api/me/support", token));
            return answer.RootElement.TryGetProperty("existingConversationId", out var id) ? id.ValueKind : JsonValueKind.Null;
        }
    }

    [Fact]
    public async Task TheNameAndTheCity_AreTheCallersOwn_AndARefusalIsWordsForThem()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var person = await SignInAsync(factory, client);
        var other = await SignInAsync(factory, client);
        foreach (var user in new[] { person.UserId, other.UserId })
        {
            using var scope = factory.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<FlowOS.Web.Student.IStudentClient>().SetDisciplinePreferencesAsync(new PlatformActorId(user), "Олена", ["yoga"], CancellationToken.None);
        }

        Assert.Equal(("Олена Бондар", null), await SaveAsync(person.Access, "name", " Олена Бондар "));
        Assert.Equal(("Львів", null), await SaveAsync(person.Access, "city", "Львів"));
        var (kept, refusal) = await SaveAsync(person.Access, "name", " ");
        Assert.Equal("Олена Бондар", kept);
        Assert.Equal("Введіть ім’я.", refusal);

        Assert.Equal(("Олена Бондар", "Львів"), await ReadAsync(person.Access));
        Assert.Equal(("Олена", ""), await ReadAsync(other.Access));

        async Task<(string? Value, string? Refusal)> SaveAsync(string token, string field, string value)
        {
            var request = new HttpRequestMessage(HttpMethod.Put, "/api/me/settings/" + field) { Content = JsonContent.Create(new { value }) };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.AcceptLanguage.ParseAdd("uk");
            using var answer = await Json(await client.SendAsync(request));
            return (answer.RootElement.GetProperty("value").GetString(), answer.RootElement.TryGetProperty("refusal", out var words) ? words.GetString() : null);
        }

        async Task<(string? Name, string? City)> ReadAsync(string token)
        {
            using var answer = await Json(await SendAsync(client, "GET", "/api/me/settings/profile", token));
            return (answer.RootElement.GetProperty("name").GetString(), answer.RootElement.GetProperty("city").GetString());
        }
    }

    // #14123 — the photo of the token's person: kept, refused in words with the old one left standing, and taken away.
    [Fact]
    public async Task ThePhoto_IsTheCallersOwn_AndWhatIsRefusedLeavesTheOldOne()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var person = await SignInAsync(factory, client);
        var other = await SignInAsync(factory, client);
        byte[] face = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];

        var (kept, none) = await ChangeAsync(person.Access, HttpMethod.Put, face, "image/jpeg");
        Assert.StartsWith("/media/", kept, StringComparison.Ordinal);
        Assert.Null(none);
        Assert.Equal(kept, await ReadPhotoAsync(person.Access));
        Assert.Null(await ReadPhotoAsync(other.Access));

        foreach (var (bytes, kind) in new[] { (face, "application/pdf"), (face, null), ([], "image/jpeg"), (new byte[(10 * 1024 * 1024) + 1], "image/jpeg") })
        {
            var (stands, refusal) = await ChangeAsync(person.Access, HttpMethod.Put, bytes, kind);
            Assert.Equal(kept, stands);
            Assert.False(string.IsNullOrWhiteSpace(refusal));
        }

        Assert.Equal((null, null), await ChangeAsync(person.Access, HttpMethod.Delete, null, null));
        Assert.Null(await ReadPhotoAsync(person.Access));

        async Task<(string? Photo, string? Refusal)> ChangeAsync(string token, HttpMethod method, byte[]? bytes, string? kind)
        {
            var request = new HttpRequestMessage(method, "/api/me/settings/photo") { Content = bytes is null ? null : new ByteArrayContent(bytes) };
            if (kind is not null)
                request.Content!.Headers.ContentType = new MediaTypeHeaderValue(kind);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.AcceptLanguage.ParseAdd("uk");
            var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            using var answer = await Json(response);
            return (Text(answer, "photoSrc"), Text(answer, "refusal"));
        }

        async Task<string?> ReadPhotoAsync(string token)
        {
            using var answer = await Json(await SendAsync(client, "GET", "/api/me/settings/profile", token));
            return Text(answer, "photoSrc");
        }

        static string? Text(JsonDocument answer, string name) => answer.RootElement.TryGetProperty(name, out var value) ? value.GetString() : null;
    }

    [Fact]
    public async Task TheQuietHours_AreTheCallersOwn_AndComeBackByTheClockAskedFor()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var person = await SignInAsync(factory, client);
        var other = await SignInAsync(factory, client);

        Assert.Equal(HttpStatusCode.OK, (await PutJsonAsync(client, "/api/me/settings/quiet-hours", person.Access,
            "{\"isEnabled\":true,\"start\":\"23:00:00\",\"end\":\"08:00:00\",\"zone\":\"Asia/Tokyo\"}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PutJsonAsync(client, "/api/me/settings/quiet-hours/pass-through", person.Access,
            "{\"kinds\":\"ClassChange, Message\",\"zone\":\"Asia/Tokyo\"}")).StatusCode);

        // Neither zone moves its clock in summer: Tokyo is one hour ahead of Singapore.
        Assert.Equal((true, "22:00:00", "07:00:00", "ClassChange, Message"), await ReadAsync(person.Access));
        Assert.False((await ReadAsync(other.Access)).On);

        async Task<(bool On, string? Start, string? End, string? Passes)> ReadAsync(string token)
        {
            using var answer = await Json(await SendAsync(client, "GET", "/api/me/settings/notices?zone=Asia/Singapore", token));
            var hours = answer.RootElement.GetProperty("quietHours");
            return (hours.GetProperty("isEnabled").GetBoolean(), hours.GetProperty("start").GetString(), hours.GetProperty("end").GetString(), hours.GetProperty("passThrough").GetString());
        }
    }

    [Fact]
    public async Task ATelegramLinkForASpaceTheCallerIsNoClientOf_IsNotMade()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var person = await SignInAsync(factory, client);

        using var answer = await Json(await PostJsonAsync(client, "/api/me/settings/notices/link", person.Access, $"{{\"channel\":\"Telegram\",\"spaceId\":\"{Guid.NewGuid()}\"}}"));

        Assert.False(answer.RootElement.TryGetProperty("address", out var address) && address.ValueKind == JsonValueKind.String);
        Assert.Equal(JsonValueKind.String, answer.RootElement.GetProperty("refusal").ValueKind);
    }

    [Theory]
    [InlineData("PUT", "name", "{}")]
    [InlineData("PUT", "city", "not json")]
    [InlineData("GET", "notices", "")]
    [InlineData("GET", "notices?zone=Nowhere/Land", "")]
    [InlineData("POST", "notices/link", "{\"channel\":\"Pigeon\"}")]
    [InlineData("PUT", "quiet-hours", "{\"isEnabled\":true,\"zone\":\"Europe/Kyiv\"}")]
    [InlineData("PUT", "quiet-hours/pass-through", "{\"kinds\":\"Message\",\"zone\":\"Nowhere/Land\"}")]
    public async Task ASettingThatCannotBeRead_IsRefused(string method, string path, string body)
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var person = await SignInAsync(factory, client);
        var request = new HttpRequestMessage(new HttpMethod(method), "/api/me/settings/" + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", person.Access);
        if (body.Length > 0)
            request.Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");

        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(request)).StatusCode);
    }

    [Theory]
    [InlineData("conversations/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/messages", "[]")]
    [InlineData("conversations/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/read", "{}")]
    [InlineData("conversations/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/read", "{\"upTo\":\"yesterday\"}")]
    [InlineData("team-chats/6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b/read", "{}")]
    [InlineData("support/messages", "not json")]
    [InlineData("message-templates", "null")]
    public async Task ABodyOfTheMessagesThatCannotBeRead_IsRefused(string path, string body)
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var person = await SignInAsync(factory, client);

        Assert.Equal(HttpStatusCode.BadRequest, (await PostJsonAsync(client, "/api/me/" + path, person.Access, body)).StatusCode);
    }

    [Fact]
    public async Task ATemplate_IsItsPersonsOwn()
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync();
        var client = factory.CreateClient();
        var person = await SignInAsync(factory, client);
        var other = await SignInAsync(factory, client);
        const string body = "{\"title\":\"Вітання\",\"body\":\"Вітаю, {{name}}\"}";

        using var made = await Json(await PostJsonAsync(client, "/api/me/message-templates", person.Access, body));
        var path = "/api/me/message-templates/" + made.RootElement.GetProperty("id").GetGuid();

        Assert.Equal(1, await CountAsync(person.Access));
        Assert.Equal(0, await CountAsync(other.Access));
        Assert.Equal(HttpStatusCode.NotFound, (await PutJsonAsync(client, path, other.Access, body)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "DELETE", path, other.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PutJsonAsync(client, path, person.Access, body)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(client, "DELETE", path, person.Access)).StatusCode);
        Assert.Equal(0, await CountAsync(person.Access));

        async Task<int> CountAsync(string token)
        {
            using var list = await Json(await SendAsync(client, "GET", "/api/me/message-templates", token));
            return list.RootElement.GetArrayLength();
        }
    }

    // What the host does on the web: writes to a student as their space.
    private static async Task<Guid> WriteAsTheSpaceAsync(FirstPartyHost factory, Guid host, Guid student, string text)
    {
        using var scope = factory.Services.CreateScope();
        var principal = await scope.ServiceProvider.GetRequiredService<FlowOS.Web.Shell.IPersonPrincipalReader>().ReadAsync(new FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId(host));
        var space = Guid.Parse(principal!.FindFirst("tenant_id")!.Value);
        var started = await scope.ServiceProvider.GetRequiredService<FlowOS.Web.Conversations.IConversationsClient>().StartAsync(host, space, student, text, CancellationToken.None);
        Assert.Equal((FlowOS.Web.Conversations.ConversationsResultKind.Success, (string?)null), (started.Kind, started.Message));
        return started.Value;
    }

    // #13842 — the card says the person of the token and nobody else: the stand's student has given no name and does not teach, the stand's teacher has and does.
    // #13957 — a request is offered to the one who creates no classes, and only while the server takes requests.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ThePerson_IsTheTokensOwn_WithTheirOwnRoleWord(bool requests)
    {
        await using var factory = await FirstPartyHost.StartWithBookableStandAsync(("Release:Relationships:Seek", requests ? "true" : "false"));
        var client = factory.CreateClient();
        var student = await SignInAsync(factory, client, DemoBookableStandScenario.StudentEmail);
        var teacher = await SignInAsync(factory, client, DemoBookableStandScenario.HostEmail);

        using var hers = await Json(await SendAsync(client, "GET", "/api/me/person", student.Access));
        Assert.Equal(string.Empty, hers.RootElement.GetProperty("name").GetString());
        Assert.Equal(DemoBookableStandScenario.StudentEmail, hers.RootElement.GetProperty("email").GetString());
        Assert.False(hers.RootElement.GetProperty("teaches").GetBoolean());
        Assert.Equal(JsonValueKind.Null, hers.RootElement.GetProperty("ownProfileHref").ValueKind);
        Assert.Equal((false, requests), (hers.RootElement.GetProperty("createsClasses").GetBoolean(), hers.RootElement.GetProperty("leavesRequests").GetBoolean()));

        using var theirs = await Json(await SendAsync(client, "GET", "/api/me/person", teacher.Access));
        Assert.NotEqual(string.Empty, theirs.RootElement.GetProperty("name").GetString());
        Assert.Equal(DemoBookableStandScenario.HostEmail, theirs.RootElement.GetProperty("email").GetString());
        Assert.True(theirs.RootElement.GetProperty("teaches").GetBoolean());
        Assert.Equal((true, false), (theirs.RootElement.GetProperty("createsClasses").GetBoolean(), theirs.RootElement.GetProperty("leavesRequests").GetBoolean()));
    }

    [Fact]
    public async Task CancellingABookingThatIsNotTheCallers_IsNotFound()
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "DELETE", "/api/me/bookings/" + Guid.NewGuid(), ann.Access)).StatusCode);
    }

    [Fact]
    public async Task TheStudioSchedule_RefusesABadWindow_AndAnUnknownStudio()
    {
        await using var factory = await FirstPartyHost.StartAsync();
        var client = factory.CreateClient();
        var ann = await SignInAsync(factory, client);

        Assert.Equal(HttpStatusCode.BadRequest,
            (await SendAsync(client, "GET", "/api/me/studios/some-studio/classes?from=2026-12-01T00:00:00Z&to=2027-03-01T00:00:00Z", ann.Access)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(client, "GET", "/api/me/studios/no-such-studio/classes", ann.Access)).StatusCode);
    }

    private static async Task RentsAHallAsync(FirstPartyHost factory, Guid person, string name)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var space = (await scope.ServiceProvider.GetRequiredService<ITenantRepository>().FindBySlugAsync(DemoBookableStandScenario.TenantSlug, CancellationToken.None))!.Id;
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();

        var profiles = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Practitioner.Infrastructure.Persistence.PractitionerDbContext>();
        var profile = FlowOS.Modules.Practitioner.Domain.Aggregates.PractitionerProfile.Create(new PlatformActorId(person), name);
        profile.SetSlug(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerSlug.From("rents-a-hall"));
        profile.AddDiscipline(new FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerDiscipline("Vinyasa", "Yoga", FlowOS.Modules.Practitioner.Domain.ValueObjects.DisciplineElement.Wood));
        profile.Activate();
        profiles.Add(profile);
        await profiles.SaveChangesAsync();

        var leases = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Leasing.Application.Queries.IHostLeaseRepository>();
        await leases.AddAsync(FlowOS.Modules.Leasing.Domain.HostLeases.HostLease.GrantForRental(space, new PlatformActorId(person), Guid.NewGuid(), now, now.AddHours(2), now), CancellationToken.None);
        await leases.SaveChangesAsync(CancellationToken.None);
    }

    internal sealed record Shell(Guid UserId, string Access, string Refresh);

    internal static async Task<Shell> SignInAsync(FirstPartyHost factory, HttpClient client, string? existingEmail = null)
    {
        Guid userId;
        using (var scope = factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
            if (existingEmail is not null)
            {
                userId = (await users.FindByEmailAsync(existingEmail))!.Id;
            }
            else
            {
                var email = $"shell-{Guid.NewGuid():N}@flowos.local";
                var user = FlowOSUser.CreatePlatformUser(SeedPhones.For(email), email);
                Assert.True((await users.CreateAsync(user)).Succeeded);
                userId = user.Id;
            }
        }

        var authorize = new HttpRequestMessage(HttpMethod.Get,
            $"/connect/authorize?response_type=code&client_id={Client}&redirect_uri={Uri.EscapeDataString(Redirect)}&code_challenge={Challenge}&code_challenge_method=S256");
        authorize.Headers.Add(FirstPartyTestAuth.Header, userId.ToString());
        var redirected = await new HttpClient(new NoRedirect(factory.Server.CreateHandler())) { BaseAddress = factory.Server.BaseAddress }.SendAsync(authorize);
        Assert.Equal(HttpStatusCode.Redirect, redirected.StatusCode);
        var code = System.Web.HttpUtility.ParseQueryString(redirected.Headers.Location!.Query)["code"]!;

        var token = await client.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = Client,
            ["code"] = code,
            ["redirect_uri"] = Redirect,
            ["code_verifier"] = Verifier,
            ["device_id"] = Guid.NewGuid().ToString("N"),
            ["device_label"] = "Pixel",
        }));
        Assert.Equal(HttpStatusCode.OK, token.StatusCode);
        using var body = await Json(token);
        return new Shell(userId, body.RootElement.GetProperty("access_token").GetString()!, body.RootElement.GetProperty("refresh_token").GetString()!);
    }

    private static async Task<string> DeviceIdAsync(HttpClient client, string access)
    {
        using var list = await Json(await SendAsync(client, "GET", "/api/me/devices", access));
        return list.RootElement.EnumerateArray().Single().GetProperty("id").GetGuid().ToString();
    }

    private static Task<HttpResponseMessage> SendAsync(HttpClient client, string method, string path, string? token)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (token is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client.SendAsync(request);
    }

    private static Task<HttpResponseMessage> PutPushTokenAsync(HttpClient client, string token, string provider, string value) =>
        PutJsonAsync(client, "/api/me/push-token", token, JsonSerializer.Serialize(new { provider, token = value }));

    private static Task<HttpResponseMessage> PutJsonAsync(HttpClient client, string path, string token, string body)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client.SendAsync(request);
    }

    private static async Task<List<FlowOS.Modules.Notifications.Domain.Aggregates.DevicePushToken>> TokensAsync(FirstPartyHost factory)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<NotificationsDbContext>().DevicePushTokens.AsNoTracking().OrderBy(t => t.CreatedAtUtc).ToListAsync();
    }

    private static Task<HttpResponseMessage> PostJsonAsync(HttpClient client, string path, string token, string body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client.SendAsync(request);
    }

    private static async Task<JsonDocument> Json(HttpResponseMessage response) => JsonDocument.Parse(await response.Content.ReadAsStringAsync());

    private sealed class NoRedirect(HttpMessageHandler inner) : DelegatingHandler(inner);
}
