using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Web.Telegram;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #12080 (owner, 04.12) — the account deletion reaches the Telegram erasure: the payload is the one the outbox writes for PrivacyRequestCompleted.
public sealed class TelegramAccountErasureHandlerTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    private static OutboxMessage Completed(PlatformActorId actor, PrivacyRequestType type) =>
        OutboxMessage.For(
            null,
            typeof(PrivacyRequestCompleted).FullName!,
            JsonSerializer.Serialize(new PrivacyRequestCompleted(actor, PrivacyRequestId.New(), type, "operator", At)),
            At);

    private static (TelegramAccountErasureHandler Handler, ITelegramPersonErasureStore Store) Build()
    {
        var store = Substitute.For<ITelegramPersonErasureStore>();
        store.DeleteBindingsOfAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns((1, 2));
        var services = new ServiceCollection();
        services.AddSingleton(store);
        services.AddScoped<ErasePersonTelegramBindingsHandler>();
        var handler = new TelegramAccountErasureHandler(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), NullLogger<TelegramAccountErasureHandler>.Instance);
        return (handler, store);
    }

    [Fact]
    public async Task AnAccountDeletion_ErasesThatPersonsBindings()
    {
        var (handler, store) = Build();
        var person = PlatformActorId.New();

        await handler.HandleAsync(Completed(person, PrivacyRequestType.AccountDeletion), CancellationToken.None);

        await store.Received(1).DeleteBindingsOfAsync(person, Arg.Any<CancellationToken>());
        Assert.Equal(typeof(PrivacyRequestCompleted).FullName, handler.EventType);
    }

    [Fact]
    public async Task ADataExport_ErasesNothing()
    {
        var (handler, store) = Build();

        await handler.HandleAsync(Completed(PlatformActorId.New(), PrivacyRequestType.DataExport), CancellationToken.None);

        await store.DidNotReceiveWithAnyArgs().DeleteBindingsOfAsync(default, default);
    }

    [Fact]
    public async Task AnUnreadablePayload_IsLoud()
    {
        var (handler, _) = Build();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(OutboxMessage.For(null, typeof(PrivacyRequestCompleted).FullName!, "{}", At), CancellationToken.None));

        Assert.Equal("outbox.privacy_request_completed_unreadable", ex.Message);
    }
}
