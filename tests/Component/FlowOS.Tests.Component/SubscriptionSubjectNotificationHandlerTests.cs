// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Web.Attendance;
using FlowOS.Web.Billing;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #4631 — the subscription subject's own lifecycle notices: until this, the only place a subject learned
// their charge failed, they entered PastDue, or they were suspended was by opening Settings — a pull, never
// a push. Same defect shape as #3871/#3872, found a month later in Platform.
public sealed class SubscriptionSubjectNotificationHandlerTests
{
    private sealed record Attempt(
        NotificationChannel Channel, string RecipientRef, string TemplateKey, string CorrelationKey,
        IReadOnlyDictionary<string, string> Parameters, TenantId TenantId);

    private static (List<Attempt> Attempted, RequestNotificationHandler Request) BuildRequestHandler()
    {
        var attempted = new List<Attempt>();

        var notifications = Substitute.For<INotificationRepository>();
        notifications.ExistsForCorrelationAsync(
            Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(),
            Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(false);
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var request = ci.ArgAt<NotificationRequest>(0);
                attempted.Add(new Attempt(
                    request.Channel, request.RecipientRef, request.TemplateKey, request.CorrelationKey,
                    request.Parameters, request.TenantId));
                return Task.FromResult(true);
            });

        var request = new RequestNotificationHandler(
            notifications,
            ExplicitEmailOptIn.Preferences(),
            ExplicitEmailOptIn.PlatformPreferences(),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

        return (attempted, request);
    }

    private static ITenantHostResolver HostResolver(PlatformActorId? host)
    {
        var resolver = Substitute.For<ITenantHostResolver>();
        resolver.ResolveHostActorAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(host));
        return resolver;
    }

    private static OutboxMessage AMessage(string eventType, TenantId? tenantId, object payload) =>
        OutboxMessage.For(tenantId, eventType, JsonSerializer.Serialize(payload), DateTimeOffset.UtcNow);

    private static readonly DateTimeOffset At = new(2026, 8, 28, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task ChargeFailed_StudioSubject_NotifiesTheHostOnEveryChannel_WithPriceAndAttempt()
    {
        var tenantId = TenantId.New();
        var actorId = new PlatformActorId(Guid.NewGuid());
        var subscriptionId = SubscriptionId.New();
        var subject = SubscriptionSubject.Studio(tenantId);

        var subscription = Subscription.StartTrial(subject, SubscriptionPlan.Pro, BillingPeriod.Month, At, TimeSpan.FromDays(14));
        var subscriptions = Substitute.For<ISubscriptionRepository>();
        subscriptions.FindBySubjectAsync(Arg.Any<SubscriptionSubject>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<Subscription?>(subscription));

        var (attempted, request) = BuildRequestHandler();
        var handler = new SubscriptionChargeFailedNotificationHandler(
            subscriptions, HostResolver(actorId), request,
            NullLogger<SubscriptionChargeFailedNotificationHandler>.Instance);

        var message = AMessage(
            typeof(SubscriptionChargeFailed).FullName!,
            tenantId,
            new
            {
                SubscriptionId = new { Value = subscriptionId.Value },
                Subject = new { Kind = SubscriptionSubjectKind.Studio, Id = tenantId.Value },
                At,
                DunningAttempt = 2,
            });

        await handler.HandleAsync(message, CancellationToken.None);

        Assert.Equal(3, attempted.Count);
        Assert.All(attempted, a => Assert.Equal($"actor:{actorId.Value}", a.RecipientRef));
        Assert.All(attempted, a => Assert.Equal(SubscriptionNotificationTemplateKeys.ChargeFailed, a.TemplateKey));
        Assert.All(attempted, a => Assert.Equal($"{subscriptionId.Value}:{At:O}", a.CorrelationKey));
        Assert.All(attempted, a => Assert.Equal(tenantId, a.TenantId));
        Assert.Contains(attempted, a => a.Channel == NotificationChannel.Email);
        Assert.Contains(attempted, a => a.Channel == NotificationChannel.Telegram);
        Assert.Contains(attempted, a => a.Channel == NotificationChannel.InApp);
        Assert.All(attempted, a => Assert.Equal("2", a.Parameters["DunningAttempt"]));
        Assert.All(attempted, a => Assert.Equal("1\u00A0500\u00A0₴", a.Parameters["Price"]));
        Assert.All(attempted, a => Assert.Equal("/admin/settings?active=subscription", a.Parameters[NotificationParameterKeys.TargetRoute]));
    }

    [Fact]
    public async Task ChargeFailed_PractitionerSubject_UsesTheActorDirectly_NoHostLookup()
    {
        var actorId = PlatformActorId.New();
        var subscriptionId = SubscriptionId.New();
        var subject = SubscriptionSubject.Practitioner(actorId);

        var subscription = Subscription.StartTrial(subject, SubscriptionPlan.Pro, BillingPeriod.Month, At, TimeSpan.FromDays(14));
        var subscriptions = Substitute.For<ISubscriptionRepository>();
        subscriptions.FindBySubjectAsync(Arg.Any<SubscriptionSubject>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<Subscription?>(subscription));

        var hostResolver = Substitute.For<ITenantHostResolver>();
        var (attempted, request) = BuildRequestHandler();
        var handler = new SubscriptionChargeFailedNotificationHandler(
            subscriptions, hostResolver, request, NullLogger<SubscriptionChargeFailedNotificationHandler>.Instance);

        var message = AMessage(
            typeof(SubscriptionChargeFailed).FullName!,
            null,
            new
            {
                SubscriptionId = new { Value = subscriptionId.Value },
                Subject = new { Kind = SubscriptionSubjectKind.Practitioner, Id = actorId.Value },
                At,
                DunningAttempt = 1,
            });

        await handler.HandleAsync(message, CancellationToken.None);

        Assert.NotEmpty(attempted);
        Assert.All(attempted, a => Assert.Equal($"actor:{actorId.Value}", a.RecipientRef));
        Assert.All(attempted, a => Assert.Equal(TenantId.Platform, a.TenantId));
        Assert.All(attempted, a => Assert.Equal("/practitioner/settings?active=subscription", a.Parameters[NotificationParameterKeys.TargetRoute]));
        await hostResolver.DidNotReceive().ResolveHostActorAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ChargeFailed_StudioWithNoHostAccount_NotifiesNobodyAndDoesNotThrow()
    {
        var tenantId = TenantId.New();
        var subscriptionId = SubscriptionId.New();
        var subject = SubscriptionSubject.Studio(tenantId);
        var subscription = Subscription.StartTrial(subject, SubscriptionPlan.Pro, BillingPeriod.Month, At, TimeSpan.FromDays(14));

        var subscriptions = Substitute.For<ISubscriptionRepository>();
        subscriptions.FindBySubjectAsync(Arg.Any<SubscriptionSubject>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<Subscription?>(subscription));

        var (attempted, request) = BuildRequestHandler();
        var handler = new SubscriptionChargeFailedNotificationHandler(
            subscriptions, HostResolver(null), request, NullLogger<SubscriptionChargeFailedNotificationHandler>.Instance);

        var message = AMessage(
            typeof(SubscriptionChargeFailed).FullName!,
            tenantId,
            new
            {
                SubscriptionId = new { Value = subscriptionId.Value },
                Subject = new { Kind = SubscriptionSubjectKind.Studio, Id = tenantId.Value },
                At,
                DunningAttempt = 1,
            });

        await handler.HandleAsync(message, CancellationToken.None);

        Assert.Empty(attempted);
    }

    [Fact]
    public async Task ChargeFailed_UnknownSubscription_NotifiesNobodyAndDoesNotThrow()
    {
        var tenantId = TenantId.New();
        var subscriptions = Substitute.For<ISubscriptionRepository>();
        subscriptions.FindBySubjectAsync(Arg.Any<SubscriptionSubject>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<Subscription?>(null));

        var (attempted, request) = BuildRequestHandler();
        var handler = new SubscriptionChargeFailedNotificationHandler(
            subscriptions, HostResolver(new PlatformActorId(Guid.NewGuid())), request,
            NullLogger<SubscriptionChargeFailedNotificationHandler>.Instance);

        var message = AMessage(
            typeof(SubscriptionChargeFailed).FullName!,
            tenantId,
            new
            {
                SubscriptionId = new { Value = Guid.NewGuid() },
                Subject = new { Kind = SubscriptionSubjectKind.Studio, Id = tenantId.Value },
                At,
                DunningAttempt = 1,
            });

        await handler.HandleAsync(message, CancellationToken.None);

        Assert.Empty(attempted);
    }

    // Two DIFFERENT dunning attempts on the SAME subscription must both notify — the correlation key is
    // (subscriptionId, At), not the bare subscription id, or the second and third attempts would collide
    // with the first as "duplicates" and go silent (the exact bug this issue exists to fix).
    [Fact]
    public async Task ChargeFailed_TwoDistinctAttempts_BothCorrelateSeparately()
    {
        var tenantId = TenantId.New();
        var subscriptionId = SubscriptionId.New();
        var subject = SubscriptionSubject.Studio(tenantId);
        var subscription = Subscription.StartTrial(subject, SubscriptionPlan.Pro, BillingPeriod.Month, At, TimeSpan.FromDays(14));

        var subscriptions = Substitute.For<ISubscriptionRepository>();
        subscriptions.FindBySubjectAsync(Arg.Any<SubscriptionSubject>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<Subscription?>(subscription));

        var (attempted, request) = BuildRequestHandler();
        var handler = new SubscriptionChargeFailedNotificationHandler(
            subscriptions, HostResolver(new PlatformActorId(Guid.NewGuid())), request,
            NullLogger<SubscriptionChargeFailedNotificationHandler>.Instance);

        var secondAt = At + TimeSpan.FromDays(1);

        await handler.HandleAsync(AMessage(
            typeof(SubscriptionChargeFailed).FullName!, tenantId,
            new { SubscriptionId = new { Value = subscriptionId.Value }, Subject = new { Kind = SubscriptionSubjectKind.Studio, Id = tenantId.Value }, At, DunningAttempt = 1 }),
            CancellationToken.None);
        await handler.HandleAsync(AMessage(
            typeof(SubscriptionChargeFailed).FullName!, tenantId,
            new { SubscriptionId = new { Value = subscriptionId.Value }, Subject = new { Kind = SubscriptionSubjectKind.Studio, Id = tenantId.Value }, At = secondAt, DunningAttempt = 2 }),
            CancellationToken.None);

        var correlationKeys = attempted.Select(a => a.CorrelationKey).Distinct().ToArray();
        Assert.Equal(2, correlationKeys.Length);
    }

    [Fact]
    public async Task Suspended_NotifiesTheSubjectWithTheTerminalTemplateKey()
    {
        var tenantId = TenantId.New();
        var actorId = new PlatformActorId(Guid.NewGuid());
        var subscriptionId = SubscriptionId.New();

        var (attempted, request) = BuildRequestHandler();
        var handler = new SubscriptionSuspendedNotificationHandler(
            HostResolver(actorId), request, NullLogger<SubscriptionSuspendedNotificationHandler>.Instance);

        var message = AMessage(
            typeof(SubscriptionSuspended).FullName!,
            tenantId,
            new
            {
                SubscriptionId = new { Value = subscriptionId.Value },
                Subject = new { Kind = SubscriptionSubjectKind.Studio, Id = tenantId.Value },
                At,
            });

        await handler.HandleAsync(message, CancellationToken.None);

        Assert.NotEmpty(attempted);
        Assert.All(attempted, a => Assert.Equal(SubscriptionNotificationTemplateKeys.Suspended, a.TemplateKey));
        Assert.All(attempted, a => Assert.Equal($"actor:{actorId.Value}", a.RecipientRef));
    }

    [Fact]
    public async Task SuspensionLifted_NotifiesTheSubjectWithItsOwnTemplateKey()
    {
        var tenantId = TenantId.New();
        var actorId = new PlatformActorId(Guid.NewGuid());
        var (attempted, request) = BuildRequestHandler();
        var handler = new SubscriptionSuspensionLiftedNotificationHandler(
            HostResolver(actorId), request, NullLogger<SubscriptionSuspensionLiftedNotificationHandler>.Instance);

        var message = AMessage(
            typeof(SubscriptionSuspensionLifted).FullName!,
            tenantId,
            new
            {
                SubscriptionId = new { Value = SubscriptionId.New().Value },
                Subject = new { Kind = SubscriptionSubjectKind.Studio, Id = tenantId.Value },
                ReturnedTo = SubscriptionStatus.Active,
                At,
            });

        await handler.HandleAsync(message, CancellationToken.None);

        Assert.NotEmpty(attempted);
        Assert.All(attempted, a => Assert.Equal(SubscriptionNotificationTemplateKeys.SuspensionLifted, a.TemplateKey));
        Assert.All(attempted, a => Assert.Equal($"actor:{actorId.Value}", a.RecipientRef));
    }

    [Fact]
    public async Task TrialExpired_NotifiesTheSubject()
    {
        var actorId = PlatformActorId.New();
        var subscriptionId = SubscriptionId.New();

        var (attempted, request) = BuildRequestHandler();
        var handler = new SubscriptionTrialExpiredNotificationHandler(
            Substitute.For<ITenantHostResolver>(), request, NullLogger<SubscriptionTrialExpiredNotificationHandler>.Instance);

        var message = AMessage(
            typeof(SubscriptionTrialExpired).FullName!,
            null,
            new
            {
                SubscriptionId = new { Value = subscriptionId.Value },
                Subject = new { Kind = SubscriptionSubjectKind.Practitioner, Id = actorId.Value },
                At,
            });

        await handler.HandleAsync(message, CancellationToken.None);

        Assert.NotEmpty(attempted);
        Assert.All(attempted, a => Assert.Equal(SubscriptionNotificationTemplateKeys.TrialExpired, a.TemplateKey));
    }

    [Fact]
    public async Task DiscountExpired_NotifiesTheSubject()
    {
        var actorId = PlatformActorId.New();
        var subscriptionId = SubscriptionId.New();

        var (attempted, request) = BuildRequestHandler();
        var handler = new SubscriptionDiscountExpiredNotificationHandler(
            Substitute.For<ITenantHostResolver>(), request, NullLogger<SubscriptionDiscountExpiredNotificationHandler>.Instance);

        var message = AMessage(
            typeof(SubscriptionDiscountExpired).FullName!,
            null,
            new
            {
                SubscriptionId = new { Value = subscriptionId.Value },
                Subject = new { Kind = SubscriptionSubjectKind.Practitioner, Id = actorId.Value },
                At,
            });

        await handler.HandleAsync(message, CancellationToken.None);

        Assert.NotEmpty(attempted);
        Assert.All(attempted, a => Assert.Equal(SubscriptionNotificationTemplateKeys.DiscountExpired, a.TemplateKey));
    }

    // DEC-320 (#7583) — the «відстрочка» reaches the subject with the days and the day it runs to, so the letter never says «є відстрочка» without a date.
    [Fact]
    public async Task GraceGranted_StudioSubject_NotifiesTheHostWithTheDaysAndTheDate()
    {
        var tenantId = TenantId.New();
        var actorId = new PlatformActorId(Guid.NewGuid());
        var subscriptionId = SubscriptionId.New();

        var (attempted, request) = BuildRequestHandler();
        var handler = new SubscriptionGraceGrantedNotificationHandler(
            HostResolver(actorId), request, NullLogger<SubscriptionGraceGrantedNotificationHandler>.Instance);

        var message = AMessage(
            typeof(SubscriptionGraceGranted).FullName!,
            tenantId,
            new
            {
                SubscriptionId = new { Value = subscriptionId.Value },
                Subject = new { Kind = SubscriptionSubjectKind.Studio, Id = tenantId.Value },
                Days = 5,
                GraceUntil = At.AddDays(5),
                At,
            });

        await handler.HandleAsync(message, CancellationToken.None);

        Assert.NotEmpty(attempted);
        Assert.All(attempted, a => Assert.Equal(SubscriptionNotificationTemplateKeys.GraceGranted, a.TemplateKey));
        Assert.All(attempted, a => Assert.Equal($"actor:{actorId.Value}", a.RecipientRef));
        Assert.All(attempted, a => Assert.Equal("5", a.Parameters["Days"]));
        Assert.All(attempted, a => Assert.False(string.IsNullOrWhiteSpace(a.Parameters["GraceUntil"])));
    }

    [Fact]
    public async Task GraceGranted_PractitionerSubject_UsesTheActorDirectly_NoHostLookup()
    {
        var actorId = PlatformActorId.New();
        var subscriptionId = SubscriptionId.New();

        var (attempted, request) = BuildRequestHandler();
        var handler = new SubscriptionGraceGrantedNotificationHandler(
            Substitute.For<ITenantHostResolver>(), request, NullLogger<SubscriptionGraceGrantedNotificationHandler>.Instance);

        var message = AMessage(
            typeof(SubscriptionGraceGranted).FullName!,
            null,
            new
            {
                SubscriptionId = new { Value = subscriptionId.Value },
                Subject = new { Kind = SubscriptionSubjectKind.Practitioner, Id = actorId.Value },
                Days = 7,
                GraceUntil = At.AddDays(7),
                At,
            });

        await handler.HandleAsync(message, CancellationToken.None);

        Assert.NotEmpty(attempted);
        Assert.All(attempted, a => Assert.Equal(SubscriptionNotificationTemplateKeys.GraceGranted, a.TemplateKey));
        Assert.All(attempted, a => Assert.Equal($"actor:{actorId.Value}", a.RecipientRef));
    }

    // #12093 / DEC-429 — a paid period that ended for lack of a card has its own notice (owner 07.12): the lapsed trial's one speaks of a trial.
    [Fact]
    public async Task EndedWithoutCard_SendsItsOwnNotice()
    {
        var tenantId = TenantId.New();
        var actorId = PlatformActorId.New();
        var (attempted, request) = BuildRequestHandler();
        var handler = new SubscriptionEndedWithoutCardNotificationHandler(
            HostResolver(actorId), request, NullLogger<SubscriptionEndedWithoutCardNotificationHandler>.Instance);

        await handler.HandleAsync(
            AMessage(
                typeof(SubscriptionEndedWithoutCard).FullName!,
                tenantId,
                new
                {
                    SubscriptionId = new { Value = Guid.NewGuid() },
                    Subject = new { Kind = SubscriptionSubjectKind.Studio, Id = tenantId.Value },
                    At,
                }),
            CancellationToken.None);

        Assert.Equal(typeof(SubscriptionEndedWithoutCard).FullName, handler.EventType);
        Assert.Equal(3, attempted.Count);
        Assert.All(attempted, a => Assert.Equal(SubscriptionNotificationTemplateKeys.EndedWithoutCard, a.TemplateKey));
    }
}
