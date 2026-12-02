// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.PlatformAdmin;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.Platform;
using FlowOS.Web.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-305 (#7559) — the real client over the real handlers, the store a double: reads at Support, actions at Admin,
// both refused before a handler is resolved; a domain refusal reaches the page as its code.
public sealed class PlatformNotificationDeliveryClientTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly ClaimsPrincipal Caller = new(new ClaimsIdentity("test"));
    private static readonly OperatorContext Operator = new(PlatformActorId.New());

    private readonly IPlatformAdminNotificationRepository _repository = Substitute.For<IPlatformAdminNotificationRepository>();
    private readonly IPlatformRoleGate _roles = Substitute.For<IPlatformRoleGate>();
    private readonly ITenantRepository _tenants = Substitute.For<ITenantRepository>();
    private readonly IClientRepository _clients = Substitute.For<IClientRepository>();

    private PlatformNotificationDeliveryClient Client()
    {
        var services = new ServiceCollection();
        services.AddSingleton(_repository);
        services.AddSingleton(_tenants);
        services.AddSingleton(_clients);
        services.AddSingleton<TimeProvider>(new FixedClock(Now));
        services.AddScoped<ListUndeliveredNotificationsForOperatorHandler>();
        services.AddScoped<OperatorNotificationActionHandler>();
        return new PlatformNotificationDeliveryClient(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), _roles, new FixedClock(Now),
            NullLogger<PlatformNotificationDeliveryClient>.Instance);
    }

    private NotificationRequest Failed()
    {
        var n = NotificationRequest.Create(
            TenantId.New(), NotificationChannel.Telegram, "booking.reminder", "client:" + Guid.NewGuid(), "slot:1:telegram",
            channelConfigured: true, duplicateRequest: false);
        n.MarkFailed("attempt-1", "telegram.bot_blocked", Now.AddHours(-1), willRetry: false);
        _repository.FindForOperatorAsync(n.Id, Arg.Any<CancellationToken>()).Returns(n);
        return n;
    }

    [Fact]
    public async Task ListUndelivered_AsksForTheLast24Hours_AndDecoratesTheRowWithoutItsReference()
    {
        _roles.IsAtLeastSupportAsync(Caller).Returns(true);
        var studio = TenantId.New();
        var row = new UndeliveredNotification(
            Guid.NewGuid(), studio.Value, NotificationChannel.Email, "booking.reminder", "client:" + Guid.NewGuid(), "email.mailbox_rejected", Now.AddHours(-2), 3, false);
        _repository.ListUndeliveredAsync(Now.AddHours(-24), Now, ListUndeliveredNotificationsForOperatorQuery.DefaultLimit, Arg.Any<CancellationToken>())
            .Returns([row]);
        _tenants.FindAsync(studio, Arg.Any<CancellationToken>()).Returns(Tenant.Create(studio, "Йога на Оболоні", "yoga-obolon"));

        var section = await Client().ListUndeliveredAsync(Caller, default);

        Assert.True(section.Known);
        var view = Assert.Single(section.Value!);
        Assert.Equal(row.Id, view.Id);
        Assert.Equal("Йога на Оболоні", view.StudioName);
        Assert.True(view.IsSpaceStudent);
        // The client row was not found: the mask says nothing rather than failing the list.
        Assert.Equal(RecipientMask.Hidden, view.RecipientMasked);
        await _clients.Received(1).FindAsync(Arg.Any<ClientId>(), studio, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ListUndelivered_AFailedDecoration_DegradesToTheMask_NeverFailsTheList()
    {
        _roles.IsAtLeastSupportAsync(Caller).Returns(true);
        var studio = TenantId.New();
        _repository.ListUndeliveredAsync(default, default, default, default).ReturnsForAnyArgs(
            [new UndeliveredNotification(Guid.NewGuid(), studio.Value, NotificationChannel.Telegram, "x", "client:" + Guid.NewGuid(), "c", Now, 1, false)]);
        _clients.FindAsync(default, default, default).ReturnsForAnyArgs<Task<FlowOS.Modules.CRM.Domain.Aggregates.Client?>>(_ => throw new InvalidOperationException("boom"));
        _tenants.FindAsync(default, default).ReturnsForAnyArgs<Task<Tenant?>>(_ => throw new InvalidOperationException("boom"));

        var section = await Client().ListUndeliveredAsync(Caller, default);

        Assert.True(section.Known);
        var view = Assert.Single(section.Value!);
        Assert.Equal(RecipientMask.Hidden, view.RecipientMasked);
        Assert.Null(view.StudioName);
    }

    [Fact]
    public async Task ListUndelivered_BelowSupport_ReadsNothing()
    {
        _roles.IsAtLeastSupportAsync(Caller).Returns(false);

        var section = await Client().ListUndeliveredAsync(Caller, default);

        Assert.False(section.Known);
        await _repository.DidNotReceiveWithAnyArgs().ListUndeliveredAsync(default, default, default, default);
    }

    [Fact]
    public async Task ListUndelivered_AFailedRead_IsUnknown_NotEmpty()
    {
        _roles.IsAtLeastSupportAsync(Caller).Returns(true);
        _repository.ListUndeliveredAsync(default, default, default, default)
            .ReturnsForAnyArgs<IReadOnlyList<UndeliveredNotification>>(_ => throw new InvalidOperationException("boom"));

        var section = await Client().ListUndeliveredAsync(Caller, default);

        Assert.False(section.Known);
        Assert.Null(section.Value);
    }

    [Fact]
    public async Task Discard_ByAnAdmin_Lands()
    {
        _roles.IsAtLeastAdminAsync(Caller).Returns(true);
        var n = Failed();

        var result = await Client().DiscardAsync(n.Id.Value, "Скринька не існує", Operator, Caller, default);

        Assert.True(result.Success);
        Assert.Equal(Now, n.DiscardedAtUtc);
        await _repository.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Retry_BelowAdmin_IsForbidden_AndTouchesNothing()
    {
        _roles.IsAtLeastAdminAsync(Caller).Returns(false);
        var n = Failed();

        var result = await Client().RetryAsync(n.Id.Value, "reason", Operator, Caller, default);

        Assert.Equal(PlatformNotificationDeliveryClient.ErrorForbidden, result.ErrorCode);
        Assert.Equal(NotificationDeliveryStatus.Failed, n.Status);
        await _repository.DidNotReceiveWithAnyArgs().FindForOperatorAsync(default, default);
    }

    [Fact]
    public async Task Retry_WithoutAReason_ReachesThePageAsItsCode()
    {
        _roles.IsAtLeastAdminAsync(Caller).Returns(true);
        var n = Failed();

        var result = await Client().RetryAsync(n.Id.Value, "  ", Operator, Caller, default);

        Assert.False(result.Success);
        Assert.Equal("notification.operator_reason_required", result.ErrorCode);
        await _repository.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Retry_ACollisionWithANewerPendingRequest_ReachesThePageAsItsCode()
    {
        _roles.IsAtLeastAdminAsync(Caller).Returns(true);
        var n = Failed();
        _repository.SaveChangesAsync(Arg.Any<CancellationToken>())
            .Returns<Task>(_ => throw new InvalidOperationException("notification.duplicate_request"));

        var result = await Client().RetryAsync(n.Id.Value, "reason", Operator, Caller, default);

        Assert.Equal("notification.duplicate_request", result.ErrorCode);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
