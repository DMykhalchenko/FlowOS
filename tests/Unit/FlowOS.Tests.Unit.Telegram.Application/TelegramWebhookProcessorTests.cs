using System.Diagnostics.Metrics;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Application;

/// <summary>
/// Feeds the processor the RAW JSON Telegram actually POSTs (#3051).
///
/// Every other Telegram test in this project constructs a <see cref="TelegramUpdate"/> by hand —
/// which is downstream of the only line that was broken. So the whole inbound surface (commands,
/// callback buttons, account linking) was dead in production for the entire life of the feature
/// while this suite stayed green: <c>JsonSerializer.Deserialize&lt;Update&gt;</c> was called without
/// Telegram.Bot's required options, <c>update_id</c> bound anyway so nothing threw, <c>message</c>
/// came back null, and no handler could match an all-null update.
///
/// The lesson these tests encode is that the seam worth testing is the one where OUR types meet a
/// FOREIGN wire format. Assert from the raw bytes inward, or the parsing bug lives forever.
/// </summary>
public sealed class TelegramWebhookProcessorTests
{
    private const string WebhookToken = "test-webhook-token";
    private static readonly TenantId TenantId = new(Guid.NewGuid());

    private static readonly TelegramBotConfiguration Config =
        new(TenantId, "test-secret", "uk", []);

    /// <summary>A real /start exactly as Telegram sends it, snake_case and all.</summary>
    private const string StartCommandJson = """
    {"update_id":871350001,"message":{"message_id":11,"date":1770000000,
     "chat":{"id":552210001,"type":"private","first_name":"Danylo"},
     "from":{"id":552210001,"is_bot":false,"first_name":"Danylo","language_code":"uk"},
     "text":"/start"}}
    """;

    /// <summary>A callback_query — the other half of the surface (booking buttons).</summary>
    private const string CallbackQueryJson = """
    {"update_id":871350002,"callback_query":{"id":"4382bfdc","chat_instance":"-1",
     "from":{"id":552210001,"is_bot":false,"first_name":"Danylo"},
     "message":{"message_id":12,"date":1770000000,"chat":{"id":552210001,"type":"private"}},
     "data":"booking:create:abc"}}
    """;

    /// <summary>A shared contact from WebApp.requestContact() — self-share, contact.user_id == from.id.
    /// #4513.</summary>
    private const string ContactSharedJson = """
    {"update_id":871350003,"message":{"message_id":13,"date":1770000000,
     "chat":{"id":552210001,"type":"private","first_name":"Danylo"},
     "from":{"id":552210001,"is_bot":false,"first_name":"Danylo","language_code":"uk"},
     "contact":{"phone_number":"+380501234567","first_name":"Danylo","user_id":552210001}}}
    """;

    /// <summary>/start typed in an ordinary GROUP, not a private chat with the bot. #4503.</summary>
    private const string StartCommandInGroupJson = """
    {"update_id":871350004,"message":{"message_id":14,"date":1770000000,
     "chat":{"id":-100552210099,"type":"group","title":"Studio clients"},
     "from":{"id":552210001,"is_bot":false,"first_name":"Danylo","language_code":"uk"},
     "text":"/start"}}
    """;

    private static (TelegramWebhookProcessor Processor, ITelegramUpdateHandler Handler) Build()
    {
        var configProvider = Substitute.For<ITelegramBotConfigurationProvider>();
        configProvider.GetByWebhookTokenAsync(WebhookToken, Arg.Any<CancellationToken>())
            .Returns(Config);

        var handler = Substitute.For<ITelegramUpdateHandler>();
        handler.CanHandle(Arg.Any<TelegramUpdate>()).Returns(true);

        var dedup = Substitute.For<ITelegramDeduplicationStore>();
        dedup.IsDuplicateAsync(Arg.Any<TenantId>(), Arg.Any<long>(), Arg.Any<CancellationToken>())
            .Returns(false);

        var dispatcher = new TelegramUpdateDispatcher(
            [handler], dedup, new TestMeterFactory(), NullLogger<TelegramUpdateDispatcher>.Instance);

        return (new TelegramWebhookProcessor(dispatcher, configProvider), handler);
    }

    private static async Task<TelegramUpdate> CaptureAsync(string rawJson)
    {
        var (processor, handler) = Build();
        TelegramUpdate? seen = null;
        await handler.HandleAsync(
            Arg.Any<TenantId>(),
            Arg.Do<TelegramUpdate>(u => seen = u),
            Arg.Any<CancellationToken>());

        await processor.ProcessAsync(WebhookToken, rawJson, CancellationToken.None);

        Assert.NotNull(seen);
        return seen!;
    }

    [Fact]
    public async Task RawStartCommand_ReachesAHandler_WithItsTextIntact()
    {
        var update = await CaptureAsync(StartCommandJson);

        // Each of these was null in production. MessageText being null is what made every
        // handler's CanHandle return false, which is what silently killed the bot.
        Assert.Equal("/start", update.MessageText);
        Assert.Equal(552210001L, update.FromUserId);
        Assert.Equal(552210001L, update.ChatId);
        Assert.Equal(871350001L, update.UpdateId);
    }

    [Fact]
    public async Task RawCallbackQuery_ReachesAHandler_WithItsDataIntact()
    {
        var update = await CaptureAsync(CallbackQueryJson);

        Assert.Equal("booking:create:abc", update.CallbackData);
        Assert.Equal("4382bfdc", update.CallbackQueryId);
        Assert.Equal(552210001L, update.FromUserId);
    }

    [Fact]
    public async Task RawUpdate_IsNotMappedToTheUnknownFallback()
    {
        // The precise production symptom: Type fell to Unknown, so TelegramUpdateMapper took its
        // '_ =>' branch and produced an update with every field null. Naming it directly means a
        // future regression reads as "Unknown" rather than as a vague missing-field failure.
        var update = await CaptureAsync(StartCommandJson);

        Assert.Equal("Message", update.UpdateType);
        Assert.NotEqual("Unknown", update.UpdateType);
    }

    [Fact]
    public async Task RawContactShare_ReachesAHandler_WithThePhoneAndOwningUserIdIntact()
    {
        var update = await CaptureAsync(ContactSharedJson);

        Assert.Equal("+380501234567", update.ContactPhoneNumber);
        Assert.Equal(552210001L, update.ContactUserId);
        Assert.Equal(552210001L, update.FromUserId);
        Assert.Null(update.MessageText);
    }

    [Fact]
    public async Task RawGroupStart_CarriesGroupChatType_NotPrivate()
    {
        var update = await CaptureAsync(StartCommandInGroupJson);

        Assert.Equal("Group", update.ChatType);
        Assert.Equal("/start", update.MessageText);
    }

    [Fact]
    public async Task RawPrivateStart_CarriesPrivateChatType()
    {
        var update = await CaptureAsync(StartCommandJson);

        Assert.Equal("Private", update.ChatType);
    }

    [Fact]
    public async Task UnknownWebhookToken_IsIgnored()
    {
        var (processor, handler) = Build();

        await processor.ProcessAsync("not-a-known-token", StartCommandJson, CancellationToken.None);

        await handler.DidNotReceive().HandleAsync(
            Arg.Any<TenantId>(), Arg.Any<TelegramUpdate>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task MalformedJson_IsSwallowed_NotThrown()
    {
        var (processor, handler) = Build();

        // Telegram retries on non-2xx, so a malformed body must not surface as an exception.
        await processor.ProcessAsync(WebhookToken, "{ this is not json", CancellationToken.None);

        await handler.DidNotReceive().HandleAsync(
            Arg.Any<TenantId>(), Arg.Any<TelegramUpdate>(), Arg.Any<CancellationToken>());
    }

    private sealed class TestMeterFactory : IMeterFactory
    {
        private readonly List<Meter> _meters = [];

        public Meter Create(MeterOptions options)
        {
            var meter = new Meter(options.Name, options.Version);
            _meters.Add(meter);
            return meter;
        }

        public void Dispose()
        {
            foreach (var m in _meters) m.Dispose();
        }
    }
}
