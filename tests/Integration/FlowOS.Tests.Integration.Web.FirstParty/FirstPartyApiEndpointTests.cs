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
// The person signing in, the requests and the seeds that the classes of these routes share. The tests are split by what they ask about: one class runs its tests one after another, and this set took 24 minutes as one (#14095).
public abstract class FirstPartyApiEndpointTests
{
    private protected const string Client = "flowos-shell-android";

    private protected const string Redirect = "https://flowos.in.ua/app-link/callback";

    private protected const string Verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";

    private protected const string Challenge = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";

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

    private protected static async Task<Guid> SeedSharedMembershipAsync(FirstPartyHost factory, Guid person)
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

    private protected static async Task<(Guid Space, Guid Payment, Guid Order)> SeedMoneyAsync(FirstPartyHost factory, Guid person)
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

    private protected static async Task<string> InviteAStudentAsync(FirstPartyHost factory, Guid teacher)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var invitations = scope.ServiceProvider.GetRequiredService<ITeacherStudentInvitationRepository>();
        var invitation = TeacherStudentInvitation.Issue(new PlatformActorId(teacher), "Марія", "maria@example.com", scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow());
        await invitations.AddAsync(invitation, CancellationToken.None);
        await invitations.SaveChangesAsync(CancellationToken.None);
        return invitation.Token.Value;
    }

    private protected static async Task<string> SellAGiftAsync(FirstPartyHost factory)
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

    private protected static async Task<JsonDocument> JsonInAsync(HttpClient client, string language, string path, string access)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new("Bearer", access);
        request.Headers.AcceptLanguage.ParseAdd(language);
        return await Json(await client.SendAsync(request));
    }

    // The stand's own key is a declared placeholder, so its classes are paid at the place and ask nobody to pay; a made-up pair is never sent anywhere here.
    private protected static async Task TakeCardsAsync(FirstPartyHost factory)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var studio = await scope.ServiceProvider.GetRequiredService<ITenantRepository>().FindBySlugAsync("demo-stand", CancellationToken.None);
        await scope.ServiceProvider.GetRequiredService<RotatePaymentProviderCredentialHandler>().HandleAsync(
            new RotatePaymentProviderCredentialCommand(ConnectionOwner.Studio(studio!.Id), PaymentProvider.LiqPay, LiqPayCredential.Create("made-up-private", "made-up-public").Encode()),
            CancellationToken.None);
    }

    private protected static async Task<IReadOnlyList<JsonElement>> ActionsAsync(HttpClient client, string token)
    {
        using var answer = await Json(await SendAsync(client, "GET", "/api/me/actions", token));
        return [.. answer.RootElement.EnumerateArray().Select(a => a.Clone())];
    }

    private protected static async Task<Guid> ASpacesClassForOneAsync(FirstPartyHost factory)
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

    private protected static async Task<Guid> ATeachersClassAsync(FirstPartyHost factory, bool published)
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

    private protected static async Task<Guid> FinishAClassAsync(FirstPartyHost factory, Guid student, Guid teacher)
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

    private protected static string Window(DateTimeOffset from, DateTimeOffset to) =>
        $"?from={Uri.EscapeDataString(from.UtcDateTime.ToString("O", System.Globalization.CultureInfo.InvariantCulture))}&to={Uri.EscapeDataString(to.UtcDateTime.ToString("O", System.Globalization.CultureInfo.InvariantCulture))}";

    private protected static async Task<(Guid Plan, Guid Path, Guid First, Guid Last)> EnrolIntoAPlanAsync(FirstPartyHost factory, Guid teacher, Guid student)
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

    private protected static async Task<Guid> PublishAPlanAsync(FirstPartyHost factory, FlowOS.Modules.LearningPaths.Domain.ValueObjects.PlanOwner owner, bool published)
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

    private protected static async Task<string> InviteAsync(FirstPartyHost factory, Guid membership)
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

    private protected static async Task<(Guid Membership, Guid MemberCard)> ShareAMembershipAsync(FirstPartyHost factory, Guid owner, Guid member)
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

    private protected static string At(DateTimeOffset instant) => Uri.EscapeDataString(instant.ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture));

    // What the host does on the web: writes to a student as their space.
    private protected static async Task<Guid> WriteAsTheSpaceAsync(FirstPartyHost factory, Guid host, Guid student, string text)
    {
        using var scope = factory.Services.CreateScope();
        var principal = await scope.ServiceProvider.GetRequiredService<FlowOS.Web.Shell.IPersonPrincipalReader>().ReadAsync(new FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId(host));
        var space = Guid.Parse(principal!.FindFirst("tenant_id")!.Value);
        var started = await scope.ServiceProvider.GetRequiredService<FlowOS.Web.Conversations.IConversationsClient>().StartAsync(host, space, student, text, CancellationToken.None);
        Assert.Equal((FlowOS.Web.Conversations.ConversationsResultKind.Success, (string?)null), (started.Kind, started.Message));
        return started.Value;
    }

    private protected static async Task RentsAHallAsync(FirstPartyHost factory, Guid person, string name)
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

    private protected static async Task<string> DeviceIdAsync(HttpClient client, string access)
    {
        using var list = await Json(await SendAsync(client, "GET", "/api/me/devices", access));
        return list.RootElement.EnumerateArray().Single().GetProperty("id").GetGuid().ToString();
    }

    private protected static Task<HttpResponseMessage> SendAsync(HttpClient client, string method, string path, string? token)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (token is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client.SendAsync(request);
    }

    private protected static Task<HttpResponseMessage> PutPushTokenAsync(HttpClient client, string token, string provider, string value) =>
        PutJsonAsync(client, "/api/me/push-token", token, JsonSerializer.Serialize(new { provider, token = value }));

    private protected static Task<HttpResponseMessage> PutJsonAsync(HttpClient client, string path, string token, string body)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client.SendAsync(request);
    }

    private protected static async Task<List<FlowOS.Modules.Notifications.Domain.Aggregates.DevicePushToken>> TokensAsync(FirstPartyHost factory)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<NotificationsDbContext>().DevicePushTokens.AsNoTracking().OrderBy(t => t.CreatedAtUtc).ToListAsync();
    }

    private protected static Task<HttpResponseMessage> PostJsonAsync(HttpClient client, string path, string token, string body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client.SendAsync(request);
    }

    private protected static async Task<JsonDocument> Json(HttpResponseMessage response) => JsonDocument.Parse(await response.Content.ReadAsStringAsync());

    private protected sealed class NoRedirect(HttpMessageHandler inner) : DelegatingHandler(inner);
}
