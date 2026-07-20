using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Application;

/// <summary>
/// Connecting a bot must publish what the bot IS, not only where to reach it (#3053).
///
/// Before this, connecting registered a webhook and stopped: `getMyCommands` returned `[]`,
/// the description was empty, and the menu button was the (empty) command list — so a person
/// opening the bot saw a blank profile and no way to launch the Mini App, while five handlers sat
/// registered and working. The blast radius was invisible precisely because nothing was wrong with
/// any single piece.
/// </summary>
public sealed class TelegramBotPresentationTests
{
    private static readonly TenantId Tenant = new(Guid.Parse("75fa3de2-9432-4069-bf50-080a0f5de3e9"));
    private const string BaseUrl = "https://staging.example.org";

    private sealed class CommandHandler(string name, string description) : ITelegramUpdateHandler
    {
        public TelegramCommandDescriptor? Command => new(name, description);
        public bool CanHandle(TelegramUpdate update) =>
            string.Equals(update.MessageText?.Trim(), "/" + name, StringComparison.OrdinalIgnoreCase);
        public Task HandleAsync(TenantId t, TelegramUpdate u, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class CallbackOnlyHandler : ITelegramUpdateHandler
    {
        public bool CanHandle(TelegramUpdate update) => update.CallbackData is not null;
        public Task HandleAsync(TenantId t, TelegramUpdate u, CancellationToken ct) => Task.CompletedTask;
    }

    private static (ConnectTelegramBotHandler Handler, ITelegramBotApiPort Api) Build(
        params ITelegramUpdateHandler[] handlers)
    {
        var api = Substitute.For<ITelegramBotApiPort>();
        api.ValidateBotTokenAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new TelegramBotInfo(1, "syntez_bot", "Syntez"));

        var configs = Substitute.For<ITelegramBotConfigRepository>();
        configs.FindByTenantAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns((TelegramBotConfig?)null);

        return (new ConnectTelegramBotHandler(
            api, configs, handlers, NullLogger<ConnectTelegramBotHandler>.Instance), api);
    }

    private static ConnectTelegramBotCommand Command() => new(Tenant, "123:token", BaseUrl);

    [Fact]
    public async Task Connecting_PublishesTheCommandsTheHandlersActuallyImplement()
    {
        var (handler, api) = Build(
            new CommandHandler("start", "Підключити"),
            new CommandHandler("bookings", "Мої записи"),
            new CallbackOnlyHandler());

        await handler.HandleAsync(Command(), CancellationToken.None);

        await api.Received(1).PublishBotPresentationAsync(
            Arg.Any<string>(),
            Arg.Is<IReadOnlyList<TelegramCommandListing>>(c =>
                c.Count == 2 &&
                c.Any(x => x.Command == "start") &&
                c.Any(x => x.Command == "bookings")),
            Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ACallbackOnlyHandler_IsNotAdvertisedAsACommand()
    {
        // The inverse of the original defect: advertising something nobody can type is the same
        // lie as advertising nothing, and a booking button is not a command.
        var (handler, api) = Build(new CallbackOnlyHandler());

        await handler.HandleAsync(Command(), CancellationToken.None);

        await api.Received(1).PublishBotPresentationAsync(
            Arg.Any<string>(),
            Arg.Is<IReadOnlyList<TelegramCommandListing>>(c => c.Count == 0),
            Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TheMiniAppButton_CarriesTheTenant()
    {
        // Without ?t= the bundle cannot know which studio is asking and shows a misconfigured
        // screen — so a menu button missing it would launch a dead end.
        var (handler, api) = Build(new CommandHandler("start", "Підключити"));

        await handler.HandleAsync(Command(), CancellationToken.None);

        await api.Received(1).PublishBotPresentationAsync(
            Arg.Any<string>(),
            Arg.Any<IReadOnlyList<TelegramCommandListing>>(),
            Arg.Any<string>(),
            Arg.Is<string?>(u => u != null && u.Contains($"?t={Tenant.Value}") && u.Contains("/telegram-miniapp/")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ADescription_IsAlwaysPublished()
    {
        var (handler, api) = Build(new CommandHandler("start", "Підключити"));

        await handler.HandleAsync(Command(), CancellationToken.None);

        await api.Received(1).PublishBotPresentationAsync(
            Arg.Any<string>(),
            Arg.Any<IReadOnlyList<TelegramCommandListing>>(),
            Arg.Is<string>(d => !string.IsNullOrWhiteSpace(d)),
            Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PresentationFailure_DoesNotFailTheConnection()
    {
        // A bot that receives updates but looks bare is a smaller failure than a connection
        // refused. The webhook is what connecting is FOR; the menu is decoration on it.
        var (handler, api) = Build(new CommandHandler("start", "Підключити"));
        api.PublishBotPresentationAsync(
                Arg.Any<string>(), Arg.Any<IReadOnlyList<TelegramCommandListing>>(),
                Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new HttpRequestException("telegram unreachable")));

        var result = await handler.HandleAsync(Command(), CancellationToken.None);

        Assert.True(result.Success);
    }

    [Fact]
    public async Task WebhookFailure_StillFailsTheConnection()
    {
        // The other half of the same judgement: presentation is optional, reachability is not.
        var (handler, api) = Build(new CommandHandler("start", "Підключити"));
        api.RegisterWebhookAsync(
                Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new HttpRequestException("telegram unreachable")));

        var result = await handler.HandleAsync(Command(), CancellationToken.None);

        Assert.False(result.Success);
        await api.DidNotReceive().PublishBotPresentationAsync(
            Arg.Any<string>(), Arg.Any<IReadOnlyList<TelegramCommandListing>>(),
            Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Both connect branches must leave the config in the SAME state — that is the whole content
    /// of #3064. #3053 wrote the locale and the advertised commands in Create(...) only, so every
    /// tenant that already had a bot reconnected without them, which is every tenant after its
    /// first connect ever. Six tests passed throughout, because every one of them constructed the
    /// no-existing-config case.
    ///
    /// So these assert the branches AGAINST EACH OTHER rather than each against a literal: a test
    /// that checks only the values I happen to remember today would miss the next field added to
    /// one branch and not the other, which is exactly how this arrived.
    /// </summary>
    private static (ConnectTelegramBotHandler Handler, ITelegramBotConfigRepository Configs) BuildWithExisting(
        TelegramBotConfig existing, params ITelegramUpdateHandler[] handlers)
    {
        var api = Substitute.For<ITelegramBotApiPort>();
        api.ValidateBotTokenAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new TelegramBotInfo(1, "syntez_bot", "Syntez"));

        var configs = Substitute.For<ITelegramBotConfigRepository>();
        configs.FindByTenantAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(existing);

        return (new ConnectTelegramBotHandler(
            api, configs, handlers, NullLogger<ConnectTelegramBotHandler>.Instance), configs);
    }

    private static TelegramBotConfig StaleConfig() =>
        TelegramBotConfig.Create(
            Tenant, "old-webhook-token", "old-secret", "old:token",
            "en", [], DateTimeOffset.UtcNow.AddDays(-2));

    [Fact]
    public async Task Reconnecting_AnExistingBot_WritesTheLocaleAndCommandsToo()
    {
        var existing = StaleConfig();
        var (handler, _) = BuildWithExisting(
            existing, new CommandHandler("start", "Підключити"), new CommandHandler("bookings", "Записи"));

        await handler.HandleAsync(Command(), CancellationToken.None);

        Assert.Equal("uk", existing.DefaultLocale);
        Assert.Equal(["bookings", "start"], existing.EnabledCommands);
    }

    [Fact]
    public async Task BothConnectBranches_LeaveTheSameState()
    {
        ITelegramUpdateHandler[] handlers =
            [new CommandHandler("start", "Підключити"), new CommandHandler("schedule", "Розклад")];

        // fresh branch: capture what Create(...) produced
        TelegramBotConfig? created = null;
        var api = Substitute.For<ITelegramBotApiPort>();
        api.ValidateBotTokenAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(new TelegramBotInfo(1, "syntez_bot", "Syntez"));
        var freshRepo = Substitute.For<ITelegramBotConfigRepository>();
        freshRepo.FindByTenantAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns((TelegramBotConfig?)null);
        await freshRepo.AddAsync(Arg.Do<TelegramBotConfig>(c => created = c), Arg.Any<CancellationToken>());

        await new ConnectTelegramBotHandler(api, freshRepo, handlers,
            NullLogger<ConnectTelegramBotHandler>.Instance).HandleAsync(Command(), CancellationToken.None);

        // existing branch: run Reconnect(...) over a stale config
        var reconnected = StaleConfig();
        var (handler, _) = BuildWithExisting(reconnected, handlers);
        await handler.HandleAsync(Command(), CancellationToken.None);

        Assert.NotNull(created);
        Assert.Equal(created!.DefaultLocale, reconnected.DefaultLocale);
        Assert.Equal(created.EnabledCommands, reconnected.EnabledCommands);
        Assert.Equal(created.IsEnabled, reconnected.IsEnabled);
        Assert.Equal(created.BotToken, reconnected.BotToken);
    }
}
