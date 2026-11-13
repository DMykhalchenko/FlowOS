// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application;
using FlowOS.Modules.Messenger.Application.Commands;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;
using FlowOS.Modules.Messenger.Infrastructure;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FlowOS.Tests.Unit.Messenger.Application;

// The webhook used to say nothing on success, so a binding that never completed could not be told apart from a
// delivery that never arrived. Each outcome now leaves one line; these tests pin that, and that no sender id or
// link code reaches a log.
public sealed class MessengerWebhookLoggingTests
{
    private const string SenderId = "psid-secret-1";
    private const string LinkCode = "code-secret-1";

    private static MessengerWebhookProcessor Build(CapturingLogger logger, MessengerWebhookProcessorTests.FakePageConnectionRepository pages, PlatformMessengerOptions options)
    {
        var bindings = new MessengerWebhookProcessorTests.FakeBindingRepository();

        return new MessengerWebhookProcessor(
            pages,
            bindings,
            new ConsumeMessengerLinkCodeHandler(new MessengerWebhookProcessorTests.FakeLinkCodeRepository(), TimeProvider.System),
            new BindMessengerIdentityHandler(bindings),
            new PlatformMessengerInboundHandler(new FakePlatformBindingRepository(), TimeProvider.System),
            options,
            logger);
    }

    private static string PageJson(string pageId) =>
        "{\"object\":\"page\",\"entry\":[{\"id\":\"" + pageId + "\",\"messaging\":[{\"sender\":{\"id\":\"" + SenderId
        + "\"},\"referral\":{\"ref\":\"" + LinkCode + "\"},\"message\":{\"mid\":\"m1\"}}]}]}";

    [Fact]
    public async Task APlatformEvent_LogsItsRouteAndResult_WithoutTheSenderOrTheCode()
    {
        var logger = new CapturingLogger();
        var processor = Build(
            logger,
            new MessengerWebhookProcessorTests.FakePageConnectionRepository(null),
            new PlatformMessengerOptions { FacebookPageId = "fb-platform", PageAccessToken = "token" });

        await processor.ProcessAsync(PageJson("fb-platform"), CancellationToken.None);

        Assert.Contains(logger.Lines, l => l.Contains("is the platform account; 1 event(s)", StringComparison.Ordinal));
        Assert.Contains(logger.Lines, l => l.Contains("inbound on Facebook: code True, message True, result ", StringComparison.Ordinal));
        Assert.DoesNotContain(logger.Lines, l => l.Contains(SenderId, StringComparison.Ordinal) || l.Contains(LinkCode, StringComparison.Ordinal));
    }

    [Fact]
    public async Task AStudioEvent_LogsItsRouteAndTheBindingOutcome_WithoutTheSenderOrTheCode()
    {
        var logger = new CapturingLogger();
        var pages = new MessengerWebhookProcessorTests.FakePageConnectionRepository(
            MessengerPageConnection.Connect(TenantId.New(), new MetaPageId("page-1"), MessengerSurface.Facebook, "token", TimeProvider.System.GetUtcNow()));
        var processor = Build(logger, pages, new PlatformMessengerOptions());

        await processor.ProcessAsync(PageJson("page-1"), CancellationToken.None);

        Assert.Contains(logger.Lines, l => l.Contains("belongs to a studio connection; 1 event(s)", StringComparison.Ordinal));
        Assert.Contains(logger.Lines, l => l.Contains("studio event on page-1/Facebook: code True, person found False, binding ", StringComparison.Ordinal));
        Assert.DoesNotContain(logger.Lines, l => l.Contains(SenderId, StringComparison.Ordinal) || l.Contains(LinkCode, StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnEvent_LogsItsShape_NamesOnly()
    {
        var logger = new CapturingLogger();
        var processor = Build(
            logger,
            new MessengerWebhookProcessorTests.FakePageConnectionRepository(null),
            new PlatformMessengerOptions { FacebookPageId = "fb-platform", PageAccessToken = "token" });

        await processor.ProcessAsync(
            "{\"object\":\"page\",\"entry\":[{\"id\":\"fb-platform\",\"messaging\":[{\"sender\":{\"id\":\"" + SenderId
            + "\"},\"recipient\":{\"id\":\"fb-platform\"},\"timestamp\":1,"
            + "\"message\":{\"mid\":\"m1\",\"text\":\"message-text-secret\",\"is_echo\":false}}]}]}",
            CancellationToken.None);

        var shape = Assert.Single(logger.Lines, l => l.Contains("event shape on fb-platform/Facebook", StringComparison.Ordinal));
        Assert.Contains("referral False", shape, StringComparison.Ordinal);
        Assert.Contains("message True", shape, StringComparison.Ordinal);
        Assert.Contains("recipient", shape, StringComparison.Ordinal);
        Assert.Contains("timestamp", shape, StringComparison.Ordinal);
        Assert.Contains("is_echo", shape, StringComparison.Ordinal);
        Assert.DoesNotContain("message-text-secret", string.Join('\n', logger.Lines), StringComparison.Ordinal);
        Assert.DoesNotContain(SenderId, string.Join('\n', logger.Lines), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AReferralEvent_LogsItsSourceAndType_ButNotTheCode()
    {
        var logger = new CapturingLogger();
        var processor = Build(
            logger,
            new MessengerWebhookProcessorTests.FakePageConnectionRepository(null),
            new PlatformMessengerOptions { FacebookPageId = "fb-platform", PageAccessToken = "token" });

        await processor.ProcessAsync(
            "{\"object\":\"page\",\"entry\":[{\"id\":\"fb-platform\",\"messaging\":[{\"sender\":{\"id\":\"" + SenderId
            + "\"},\"referral\":{\"ref\":\"" + LinkCode + "\",\"source\":\"SHORTLINK\",\"type\":\"OPEN_THREAD\"}}]}]}",
            CancellationToken.None);

        var shape = Assert.Single(logger.Lines, l => l.Contains("event shape on fb-platform/Facebook", StringComparison.Ordinal));
        Assert.Contains("referral True (SHORTLINK/OPEN_THREAD)", shape, StringComparison.Ordinal);
        Assert.DoesNotContain(LinkCode, string.Join('\n', logger.Lines), StringComparison.Ordinal);
    }

    [Fact]
    public async Task APayloadWithoutEntries_IsLoggedAsSuch()
    {
        var logger = new CapturingLogger();
        var processor = Build(logger, new MessengerWebhookProcessorTests.FakePageConnectionRepository(null), new PlatformMessengerOptions());

        await processor.ProcessAsync("{\"sample\":{\"field\":\"messages\"}}", CancellationToken.None);

        Assert.Contains(logger.Lines, l => l.Contains("no entries in the payload", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnUnknownObject_IsLoggedAsSuch()
    {
        var logger = new CapturingLogger();
        var processor = Build(logger, new MessengerWebhookProcessorTests.FakePageConnectionRepository(null), new PlatformMessengerOptions());

        await processor.ProcessAsync("{\"object\":\"whatsapp\",\"entry\":[{\"id\":\"1\",\"messaging\":[]}]}", CancellationToken.None);

        Assert.Contains(logger.Lines, l => l.Contains("object whatsapp is neither a page nor an instagram account", StringComparison.Ordinal));
    }

    private sealed class CapturingLogger : ILogger<MessengerWebhookProcessor>
    {
        public List<string> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Add(formatter(state, exception));
    }
}
