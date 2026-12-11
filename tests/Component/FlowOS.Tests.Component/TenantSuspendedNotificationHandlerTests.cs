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
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.Attendance;
using FlowOS.Web.Platform;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-339 item 3 (#7628) — the operator suspended a space and its owner is told, in the three channels a subscription lapse uses.
public sealed class TenantSuspendedNotificationHandlerTests
{
    private const string OperatorReason = "chargeback dispute with the acquirer";

    private static readonly DateTimeOffset At = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);

    private sealed record Attempt(NotificationChannel Channel, string RecipientRef, string TemplateKey, string CorrelationKey, IReadOnlyDictionary<string, string> Parameters);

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
                attempted.Add(new Attempt(request.Channel, request.RecipientRef, request.TemplateKey, request.CorrelationKey, request.Parameters));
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

    private static OutboxMessage ASuspension(TenantId tenantId, DateTimeOffset at) =>
        OutboxMessage.For(null, typeof(TenantSuspended).FullName!, JsonSerializer.Serialize(new TenantSuspended(tenantId, "operator", OperatorReason, at)), at);

    [Fact]
    public async Task ASuspendedSpace_TellsItsHostOnEveryChannel_WithTheSuspendedKey()
    {
        var host = PlatformActorId.New();
        var (attempted, request) = BuildRequestHandler();
        var handler = new TenantSuspendedNotificationHandler(HostResolver(host), request, NullLogger<TenantSuspendedNotificationHandler>.Instance);

        await handler.HandleAsync(ASuspension(TenantId.New(), At), CancellationToken.None);

        Assert.Equal(
            new[] { NotificationChannel.Email, NotificationChannel.Telegram, NotificationChannel.InApp }.Order(),
            attempted.Select(a => a.Channel).Order());
        Assert.All(attempted, a => Assert.Equal(TenantNotificationTemplateKeys.Suspended, a.TemplateKey));
        Assert.All(attempted, a => Assert.Equal($"actor:{host.Value}", a.RecipientRef));
    }

    [Fact]
    public async Task TheOperatorsFreeTextReason_NeverReachesTheOwner()
    {
        var (attempted, request) = BuildRequestHandler();
        var handler = new TenantSuspendedNotificationHandler(HostResolver(PlatformActorId.New()), request, NullLogger<TenantSuspendedNotificationHandler>.Instance);

        await handler.HandleAsync(ASuspension(TenantId.New(), At), CancellationToken.None);

        Assert.NotEmpty(attempted);
        Assert.All(attempted, a => Assert.DoesNotContain(a.Parameters, p => p.Value.Contains(OperatorReason, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task ASpaceWithNoHostAccount_SendsNothingAndDoesNotThrow()
    {
        var (attempted, request) = BuildRequestHandler();
        var handler = new TenantSuspendedNotificationHandler(HostResolver(null), request, NullLogger<TenantSuspendedNotificationHandler>.Instance);

        await handler.HandleAsync(ASuspension(TenantId.New(), At), CancellationToken.None);

        Assert.Empty(attempted);
    }

    [Fact]
    public async Task ASecondSuspensionAfterItWasLifted_IsANewNotice()
    {
        var tenantId = TenantId.New();
        var (attempted, request) = BuildRequestHandler();
        var handler = new TenantSuspendedNotificationHandler(HostResolver(PlatformActorId.New()), request, NullLogger<TenantSuspendedNotificationHandler>.Instance);

        await handler.HandleAsync(ASuspension(tenantId, At), CancellationToken.None);
        await handler.HandleAsync(ASuspension(tenantId, At.AddDays(30)), CancellationToken.None);

        Assert.Equal(2, attempted.Select(a => a.CorrelationKey).Distinct().Count());
    }
}
