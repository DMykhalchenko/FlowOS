using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.Feed;
using FlowOS.Web.Notifications;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #5953 — HostLeaseProposed had ZERO consumers, so a practitioner offered a hall was told nowhere. These
// tests pin the three things that make this a notification rather than a log line: whom it addresses, where
// it sends them, and that it says what the offer actually is.
public sealed class HostLeaseProposedNotificationHandlerTests
{
    [Fact]
    public async Task HandleAsync_AddressesTheGrantee_UnderTheStudiosTenant()
    {
        var tenantId = TenantId.New();
        var granteeActorId = Guid.NewGuid();
        var (handler, attempted) = Build(tenantId, "Sakura Yoga Studio");

        await handler.HandleAsync(AMessage(tenantId, granteeActorId), CancellationToken.None);

        // The lease is ITenantOwned on the STUDIO while the recipient is an actor outside it — the same
        // shape «collaboration.invited» has, and why the reader's own tenant never enters into it.
        Assert.All(attempted, a => Assert.Equal($"actor:{granteeActorId}", a.RecipientRef));
        Assert.All(attempted, a => Assert.Equal(tenantId, a.TenantId));
    }

    // InApp puts it in the notification centre (delivery is display — no binding, never stuck Requested);
    // Email reaches a practitioner who is not in the product at all, which is the actual defect.
    [Fact]
    public async Task HandleAsync_RequestsBothInAppAndEmail()
    {
        var tenantId = TenantId.New();
        var (handler, attempted) = Build(tenantId, "Sakura Yoga Studio");

        await handler.HandleAsync(AMessage(tenantId, Guid.NewGuid()), CancellationToken.None);

        Assert.Equal(
            [NotificationChannel.InApp, NotificationChannel.Email],
            attempted.Select(a => a.Channel).ToArray());
    }

    [Fact]
    public async Task HandleAsync_NamesTheStudioTheWindowAndTheRate_AndLinksToTheCell()
    {
        var tenantId = TenantId.New();
        var (handler, attempted) = Build(tenantId, "Sakura Yoga Studio");

        // EffectiveToUtc is EXCLUSIVE (HostLease.AuthorisesAt reads `now < EffectiveToUtc`), so the window
        // must read to the last day it covers — 30.09, never 01.10.
        //
        // Built as the STUDIO's midnight expressed in UTC (Kyiv is +3 in September, so 21:00Z the previous
        // day), NOT from DateTimeKind.Local. That distinction is the test: a handler using `.LocalDateTime`
        // renders this correctly on a developer machine in Kyiv and one day EARLY on every deployed
        // container, which runs UTC — and a fixture built from local midnight cannot tell the two apart,
        // which is exactly how the first version of this test passed over the defect (caught in review).
        var from = new DateTimeOffset(2026, 8, 31, 21, 0, 0, TimeSpan.Zero);
        var toExclusive = new DateTimeOffset(2026, 9, 30, 21, 0, 0, TimeSpan.Zero);

        await handler.HandleAsync(
            AMessage(tenantId, Guid.NewGuid(), from: from, to: toExclusive, rateKopecks: 60000),
            CancellationToken.None);

        var p = attempted[0].Parameters;
        Assert.Equal("Sakura Yoga Studio", p["Name"]);
        Assert.Equal("01.09.2026 – 30.09.2026", p["Window"]);
        Assert.Contains("600", p["Price"]);
        Assert.Equal(
            $"/me/feed?group={FeedGroupPolicy.StudioRelationsId}&view={FeedGroupPolicy.ViewLeases}",
            p[NotificationParameterKeys.TargetRoute]);
    }

    // DEC-098 — a zero rate is a real term (the venue hosts for free), not a field nobody filled in, so it
    // must not render as money. The control is the paid case above.
    [Fact]
    public async Task HandleAsync_AFreeLease_DoesNotReadAsZeroMoney()
    {
        var tenantId = TenantId.New();
        var (handler, attempted) = Build(tenantId, "Sakura Yoga Studio");

        await handler.HandleAsync(AMessage(tenantId, Guid.NewGuid(), rateKopecks: 0), CancellationToken.None);

        Assert.DoesNotContain("0,00", attempted[0].Parameters["Price"]);
        Assert.DoesNotContain("0.00", attempted[0].Parameters["Price"]);
    }

    // A tenant that no longer resolves leaves Name ABSENT rather than blank: a missing required parameter
    // degrades the whole body to its parameter-free text (EmailTemplateResolver), while an empty string
    // would print a sentence with a hole in it.
    [Fact]
    public async Task HandleAsync_AnUnresolvableStudio_OmitsTheNameRatherThanSendingAnEmptyOne()
    {
        var tenantId = TenantId.New();
        var (handler, attempted) = Build(tenantId, studioName: null);

        await handler.HandleAsync(AMessage(tenantId, Guid.NewGuid()), CancellationToken.None);

        Assert.DoesNotContain("Name", attempted[0].Parameters.Keys);
        // Still sent, and still linked: the offer exists whether or not the studio's name resolves.
        Assert.NotEmpty(attempted);
    }

    [Fact]
    public async Task HandleAsync_SubscribesToHostLeaseProposed()
    {
        var (handler, _) = Build(TenantId.New(), "Sakura");

        Assert.Equal(
            typeof(FlowOS.Modules.Leasing.Domain.Events.HostLeaseProposed).FullName,
            handler.EventType);
    }

    private static (HostLeaseProposedNotificationHandler Handler,
        List<(TenantId TenantId, NotificationChannel Channel, string RecipientRef, IReadOnlyDictionary<string, string> Parameters)> Attempted)
        Build(TenantId tenantId, string? studioName)
    {
        var attempted = new List<(TenantId, NotificationChannel, string, IReadOnlyDictionary<string, string>)>();

        var notifications = Substitute.For<INotificationRepository>();
        notifications.ExistsForCorrelationAsync(
            Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(false);
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var request = ci.ArgAt<NotificationRequest>(0);
                attempted.Add((request.TenantId, request.Channel, request.RecipientRef, request.Parameters));
                return Task.FromResult(true);
            });

        var tenants = Substitute.For<ITenantRepository>();
        tenants.FindAsync(tenantId, Arg.Any<CancellationToken>())
            .Returns(studioName is null ? null : Tenant.Create(tenantId, studioName, "sakura"));

        var request = new RequestNotificationHandler(
            notifications,
            Substitute.For<INotificationPreferenceRepository>(),
            Substitute.For<IPlatformNotificationPreferenceRepository>(),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

        return (new HostLeaseProposedNotificationHandler(
            tenants, request, new StudioTime(new ConfigurationBuilder().Build()),
            NullLogger<HostLeaseProposedNotificationHandler>.Instance), attempted);
    }

    private static OutboxMessage AMessage(
        TenantId tenantId,
        Guid granteeActorId,
        DateTimeOffset? from = null,
        DateTimeOffset? to = null,
        long rateKopecks = 60000) =>
        OutboxMessage.For(
            tenantId,
            "FlowOS.Modules.Leasing.Domain.Events.HostLeaseProposed",
            JsonSerializer.Serialize(new
            {
                HostLeaseId = new { Value = Guid.NewGuid() },
                TenantId = new { Value = tenantId.Value },
                GranteeActorId = new { Value = granteeActorId },
                HallId = (Guid?)Guid.NewGuid(),
                EffectiveFromUtc = from ?? DateTimeOffset.UtcNow.AddDays(1),
                EffectiveToUtc = to ?? DateTimeOffset.UtcNow.AddDays(30),
                RateKopecks = rateKopecks,
                OccurredAt = DateTimeOffset.UtcNow,
            }),
            DateTimeOffset.UtcNow);
}
