// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Notifications;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// net11 3.7 (#11872) — a device session ended, so the push token of that device goes: the payload is the one the outbox writes for DeviceSessionRevoked.
public sealed class NotificationsDeviceSessionRevokedHandlerTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);

    private static OutboxMessage Revoked(PlatformActorId actor, Guid session) =>
        OutboxMessage.For(
            null,
            typeof(DeviceSessionRevoked).FullName!,
            JsonSerializer.Serialize(new DeviceSessionRevoked(actor, session, default, At)),
            At);

    private static (NotificationsDeviceSessionRevokedHandler Handler, IDevicePushTokenRepository Tokens) Build()
    {
        var tokens = Substitute.For<IDevicePushTokenRepository>();
        var services = new ServiceCollection();
        services.AddSingleton(tokens);
        services.AddScoped<RemoveDevicePushTokenHandler>();
        return (new NotificationsDeviceSessionRevokedHandler(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>()), tokens);
    }

    [Fact]
    public async Task ARevokedSession_RemovesThePushTokenOfThatDevice()
    {
        var (handler, tokens) = Build();
        var person = PlatformActorId.New();
        var session = Guid.NewGuid();
        var row = DevicePushToken.Register(person, session, DevicePushTokenProvider.Fcm, "t", At);
        tokens.FindBySessionAsync(session, Arg.Any<CancellationToken>()).Returns(row);

        await handler.HandleAsync(Revoked(person, session), CancellationToken.None);

        await tokens.Received(1).RemoveAsync(row, Arg.Any<CancellationToken>());
        Assert.Equal(typeof(DeviceSessionRevoked).FullName, handler.EventType);
    }

    [Fact]
    public async Task ARedelivery_FindsNothingAndDoesNothing()
    {
        var (handler, tokens) = Build();

        await handler.HandleAsync(Revoked(PlatformActorId.New(), Guid.NewGuid()), CancellationToken.None);

        await tokens.DidNotReceiveWithAnyArgs().RemoveAsync(default!, default);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"ActorId\":{\"Value\":\"6f1f6b7a-3c1e-4d0e-9a5b-0c2f1d3e4a5b\"}}")]
    public async Task AnUnreadablePayload_IsLoud(string payload)
    {
        var (handler, _) = Build();

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            handler.HandleAsync(OutboxMessage.For(null, typeof(DeviceSessionRevoked).FullName!, payload, At), CancellationToken.None));
    }
}
