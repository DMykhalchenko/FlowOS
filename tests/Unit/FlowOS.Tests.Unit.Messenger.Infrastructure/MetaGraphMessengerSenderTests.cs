using System.Net;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Application.Registry;
using FlowOS.Modules.Messenger.Application.Security;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;
using FlowOS.Modules.Messenger.Infrastructure;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Unit.Messenger.Infrastructure;

// #3707 DoD: "Integration test with a substituted/faked provider: success path returns
// Sent-equivalent with provider_message_id; each failure reason has its own test case."
public sealed class MetaGraphMessengerSenderTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly MetaPageId PageId = new("page-123");

    private sealed class FakeRepository : IMessengerPageConnectionRepository
    {
        private readonly MessengerPageConnection? _connection;

        public FakeRepository(MessengerPageConnection? connection) => _connection = connection;

        public Task<MessengerPageConnection?> FindAsync(TenantId tenantId, MetaPageId pageId, MessengerSurface surface, CancellationToken ct)
            => Task.FromResult(_connection);

        public Task<MessengerPageConnection?> FindConnectedByTenantAsync(TenantId tenantId, MessengerSurface surface, CancellationToken ct)
            => Task.FromResult(_connection is { Status: MessengerPageConnectionStatus.Connected } ? _connection : null);

        public Task AddAsync(MessengerPageConnection connection, CancellationToken ct) => Task.CompletedTask;
        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    // Reversible but visibly not-plaintext, so a test can also assert the sender never sends the
    // ciphertext on the wire — only what this fake's Decrypt returns.
    private sealed class FakeEncryption : ICredentialEncryptionService
    {
        public string Encrypt(string plaintext, TenantId tenantId) => $"enc:{plaintext}";
        public string Decrypt(string ciphertext, TenantId tenantId) => ciphertext.StartsWith("enc:") ? ciphertext[4..] : ciphertext;
    }

    private sealed class FakeTemplateRegistry : IMessengerTemplateRegistry
    {
        private readonly Dictionary<string, string> _templates;
        public FakeTemplateRegistry(Dictionary<string, string> templates) => _templates = templates;
        public string? Resolve(string templateKey) => _templates.TryGetValue(templateKey, out var v) ? v : null;
    }

    private static MessengerPageConnection ConnectedPage(string encryptedToken) =>
        MessengerPageConnection.Connect(Tenant, PageId, MessengerSurface.Facebook, encryptedToken, DateTimeOffset.UtcNow);

    private static MetaGraphMessengerSender Make(
        StubHttpMessageHandler handler, MessengerPageConnection? connection, Dictionary<string, string>? templates = null) =>
        new(
            new HttpClient(handler),
            new FakeRepository(connection),
            new FakeTemplateRegistry(templates ?? new Dictionary<string, string> { ["booking_confirmed"] = "booking_confirmed_v1" }),
            new FakeEncryption(),
            Options.Create(new MetaAppOptions { GraphApiBaseUrl = "https://graph.example.test/v19.0" }));

    [Fact]
    public async Task SendAsync_OnSuccess_ReturnsSentWithTheProviderMessageId()
    {
        var connection = ConnectedPage("enc:plain-token");
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK,
            """{"messaging_product":"whatsapp","contacts":[{"input":"psid-1"}],"messages":[{"id":"wamid.ABC123"}]}""");
        var sender = Make(handler, connection);

        var result = await sender.SendAsync(Tenant, "psid-1", PageId, MessengerSurface.Facebook, "booking_confirmed", "uk_UA", CancellationToken.None);

        Assert.True(result.Success);
        Assert.Equal("wamid.ABC123", result.ProviderMessageId);
        Assert.Null(result.FailureReason);
    }

    [Fact]
    public async Task SendAsync_DecryptsTheStoredToken_BeforePuttingItOnTheWire()
    {
        var connection = ConnectedPage("enc:the-real-secret");
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, """{"messages":[{"id":"wamid.X"}]}""");
        var sender = Make(handler, connection);

        await sender.SendAsync(Tenant, "psid-1", PageId, MessengerSurface.Facebook, "booking_confirmed", null, CancellationToken.None);

        var sent = Assert.Single(handler.Requests);
        Assert.Equal("the-real-secret", sent.Headers.Authorization?.Parameter);
        Assert.DoesNotContain("enc:", sent.Headers.Authorization?.Parameter ?? string.Empty);
    }

    [Fact]
    public async Task SendAsync_WhenNoConnectionExistsForTheTenant_FailsWithPageNotConnected_AndNeverCallsTheProvider()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, """{"messages":[{"id":"wamid.X"}]}""");
        var sender = Make(handler, connection: null);

        var result = await sender.SendAsync(Tenant, "psid-1", PageId, MessengerSurface.Facebook, "booking_confirmed", null, CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal(MessengerSendFailureReason.PageNotConnected, result.FailureReason);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task SendAsync_WhenTheConnectionIsDegraded_FailsWithPageNotConnected()
    {
        var degraded = ConnectedPage("enc:token");
        degraded.MarkDegraded("meta_401", DateTimeOffset.UtcNow);
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, """{"messages":[{"id":"wamid.X"}]}""");
        var sender = Make(handler, degraded);

        var result = await sender.SendAsync(Tenant, "psid-1", PageId, MessengerSurface.Facebook, "booking_confirmed", null, CancellationToken.None);

        Assert.Equal(MessengerSendFailureReason.PageNotConnected, result.FailureReason);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task SendAsync_WhenTheTemplateKeyIsUnresolved_FailsWithTemplateNotApproved_AndNeverCallsTheProvider()
    {
        var connection = ConnectedPage("enc:token");
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, """{"messages":[{"id":"wamid.X"}]}""");
        var sender = Make(handler, connection, templates: []);

        var result = await sender.SendAsync(Tenant, "psid-1", PageId, MessengerSurface.Facebook, "unknown_key", null, CancellationToken.None);

        Assert.Equal(MessengerSendFailureReason.TemplateNotApproved, result.FailureReason);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task SendAsync_WhenMetaRejectsTheTemplateItself_FailsWithTemplateNotApproved()
    {
        var connection = ConnectedPage("enc:token");
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK,
            """{"error":{"message":"Template name does not exist","code":132001}}""");
        var sender = Make(handler, connection);

        var result = await sender.SendAsync(Tenant, "psid-1", PageId, MessengerSurface.Facebook, "booking_confirmed", null, CancellationToken.None);

        Assert.Equal(MessengerSendFailureReason.TemplateNotApproved, result.FailureReason);
    }

    [Fact]
    public async Task SendAsync_WhenOutsideTheMessagingWindow_FailsWithOutsideWindow()
    {
        var connection = ConnectedPage("enc:token");
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK,
            """{"error":{"message":"Re-engagement message","code":131047}}""");
        var sender = Make(handler, connection);

        var result = await sender.SendAsync(Tenant, "psid-1", PageId, MessengerSurface.Facebook, "booking_confirmed", null, CancellationToken.None);

        Assert.Equal(MessengerSendFailureReason.OutsideWindow, result.FailureReason);
    }

    [Fact]
    public async Task SendAsync_OnAnUnrecognisedProviderError_FailsWithProviderError()
    {
        var connection = ConnectedPage("enc:token");
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK,
            """{"error":{"message":"Something else broke","code":999}}""");
        var sender = Make(handler, connection);

        var result = await sender.SendAsync(Tenant, "psid-1", PageId, MessengerSurface.Facebook, "booking_confirmed", null, CancellationToken.None);

        Assert.Equal(MessengerSendFailureReason.ProviderError, result.FailureReason);
    }

    [Fact]
    public async Task SendAsync_OnATransportFailure_FailsWithProviderError_RatherThanThrowing()
    {
        var connection = ConnectedPage("enc:token");
        var handler = new StubHttpMessageHandler(_ => throw new HttpRequestException("connection reset"));
        var sender = Make(handler, connection);

        var result = await sender.SendAsync(Tenant, "psid-1", PageId, MessengerSurface.Facebook, "booking_confirmed", null, CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal(MessengerSendFailureReason.ProviderError, result.FailureReason);
    }
}
