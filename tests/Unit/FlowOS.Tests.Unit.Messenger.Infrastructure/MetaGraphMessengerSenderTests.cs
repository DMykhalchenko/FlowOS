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

        public Task<IReadOnlyList<MessengerPageConnection>> ListLiveByTenantAsync(TenantId tenantId, MessengerSurface surface, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<MessengerPageConnection>>(_connection is { Status: MessengerPageConnectionStatus.Connected } ? [_connection] : []);

        public Task<MessengerPageConnection?> FindByPageIdAcrossTenantsAsync(MetaPageId pageId, MessengerSurface surface, CancellationToken ct)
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
        private readonly Dictionary<string, MessengerTemplate> _templates;
        public FakeTemplateRegistry(Dictionary<string, MessengerTemplate> templates) => _templates = templates;
        public MessengerTemplate? Resolve(string templateKey, string locale, IReadOnlyDictionary<string, string>? parameters = null) => _templates.TryGetValue(templateKey, out var v) ? v : null;
    }

    private static MessengerPageConnection ConnectedPage(string encryptedToken) =>
        MessengerPageConnection.Connect(Tenant, PageId, MessengerSurface.Facebook, encryptedToken, DateTimeOffset.UtcNow);

    private static MetaGraphMessengerSender Make(
        StubHttpMessageHandler handler, MessengerPageConnection? connection, Dictionary<string, MessengerTemplate>? templates = null) =>
        new(
            new HttpClient(handler),
            new FakeRepository(connection),
            new FakeTemplateRegistry(templates ?? new Dictionary<string, MessengerTemplate>
            {
                ["booking_confirmed"] = new MessengerTemplate("Your booking is confirmed!", MessengerMessageTags.ConfirmedEventUpdate),
            }),
            new FakeEncryption(),
            Options.Create(new MetaAppOptions { GraphApiBaseUrl = "https://graph.example.test/v19.0" }));

    [Fact]
    public async Task SendAsync_OnSuccess_ReturnsSentWithTheProviderMessageId()
    {
        var connection = ConnectedPage("enc:plain-token");
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK,
            """{"recipient_id":"psid-1","message_id":"mid.ABC123"}""");
        var sender = Make(handler, connection);

        var result = await sender.SendAsync(Tenant, "psid-1", PageId, MessengerSurface.Facebook, "booking_confirmed", "uk_UA", isWithinMessagingWindow: false, CancellationToken.None);

        Assert.True(result.Success);
        Assert.Equal("mid.ABC123", result.ProviderMessageId);
        Assert.Null(result.FailureReason);
    }

    [Fact]
    public async Task SendAsync_SendsTheResolvedRecipientTagAndText()
    {
        var connection = ConnectedPage("enc:token");
        string? capturedBody = null;
        var handler = new StubHttpMessageHandler(request =>
        {
            capturedBody = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"message_id":"mid.X"}""") };
        });
        var sender = Make(handler, connection);

        await sender.SendAsync(Tenant, "psid-1", PageId, MessengerSurface.Facebook, "booking_confirmed", null, isWithinMessagingWindow: false, CancellationToken.None);

        Assert.NotNull(capturedBody);
        Assert.Contains("\"id\":\"psid-1\"", capturedBody);
        Assert.Contains("\"messaging_type\":\"MESSAGE_TAG\"", capturedBody);
        Assert.Contains("\"tag\":\"CONFIRMED_EVENT_UPDATE\"", capturedBody);
        Assert.Contains("\"text\":\"Your booking is confirmed!\"", capturedBody);
        Assert.DoesNotContain("whatsapp", capturedBody);
    }

    // #3863 — inside the window, no tag is sent at all: RESPONSE is a standard messaging type and Meta
    // rejects a tag riding along with it.
    [Fact]
    public async Task SendAsync_WhenWithinTheMessagingWindow_SendsResponseTypeWithNoTag()
    {
        var connection = ConnectedPage("enc:token");
        string? capturedBody = null;
        var handler = new StubHttpMessageHandler(request =>
        {
            capturedBody = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"message_id":"mid.X"}""") };
        });
        var sender = Make(handler, connection);

        await sender.SendAsync(Tenant, "psid-1", PageId, MessengerSurface.Facebook, "booking_confirmed", null, isWithinMessagingWindow: true, CancellationToken.None);

        Assert.NotNull(capturedBody);
        Assert.Contains("\"messaging_type\":\"RESPONSE\"", capturedBody);
        Assert.DoesNotContain("\"tag\"", capturedBody);
        Assert.DoesNotContain("MESSAGE_TAG", capturedBody);
        Assert.Contains("\"text\":\"Your booking is confirmed!\"", capturedBody);
    }

    [Fact]
    public async Task SendAsync_DecryptsTheStoredToken_BeforePuttingItOnTheWire()
    {
        var connection = ConnectedPage("enc:the-real-secret");
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, """{"message_id":"mid.X"}""");
        var sender = Make(handler, connection);

        await sender.SendAsync(Tenant, "psid-1", PageId, MessengerSurface.Facebook, "booking_confirmed", null, isWithinMessagingWindow: false, CancellationToken.None);

        var sent = Assert.Single(handler.Requests);
        Assert.Equal("the-real-secret", sent.Headers.Authorization?.Parameter);
        Assert.DoesNotContain("enc:", sent.Headers.Authorization?.Parameter ?? string.Empty);
    }

    [Fact]
    public async Task SendAsync_WhenNoConnectionExistsForTheTenant_FailsWithPageNotConnected_AndNeverCallsTheProvider()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, """{"message_id":"mid.X"}""");
        var sender = Make(handler, connection: null);

        var result = await sender.SendAsync(Tenant, "psid-1", PageId, MessengerSurface.Facebook, "booking_confirmed", null, isWithinMessagingWindow: false, CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal(MessengerSendFailureReason.PageNotConnected, result.FailureReason);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task SendAsync_WhenTheConnectionIsDegraded_FailsWithPageNotConnected()
    {
        var degraded = ConnectedPage("enc:token");
        degraded.MarkDegraded("meta_401", DateTimeOffset.UtcNow);
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, """{"message_id":"mid.X"}""");
        var sender = Make(handler, degraded);

        var result = await sender.SendAsync(Tenant, "psid-1", PageId, MessengerSurface.Facebook, "booking_confirmed", null, isWithinMessagingWindow: false, CancellationToken.None);

        Assert.Equal(MessengerSendFailureReason.PageNotConnected, result.FailureReason);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task SendAsync_WhenTheTemplateKeyIsUnresolved_FailsWithTemplateNotApproved_AndNeverCallsTheProvider()
    {
        var connection = ConnectedPage("enc:token");
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, """{"message_id":"mid.X"}""");
        var sender = Make(handler, connection, templates: []);

        var result = await sender.SendAsync(Tenant, "psid-1", PageId, MessengerSurface.Facebook, "unknown_key", null, isWithinMessagingWindow: false, CancellationToken.None);

        Assert.Equal(MessengerSendFailureReason.TemplateNotApproved, result.FailureReason);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task SendAsync_WhenOutsideTheMessagingWindow_FailsWithOutsideWindow()
    {
        var connection = ConnectedPage("enc:token");
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK,
            """{"error":{"message":"This message is sent outside of allowed window","code":10}}""");
        var sender = Make(handler, connection);

        var result = await sender.SendAsync(Tenant, "psid-1", PageId, MessengerSurface.Facebook, "booking_confirmed", null, isWithinMessagingWindow: false, CancellationToken.None);

        Assert.Equal(MessengerSendFailureReason.OutsideWindow, result.FailureReason);
    }

    [Fact]
    public async Task SendAsync_OnAnUnrecognisedProviderError_FailsWithProviderError()
    {
        var connection = ConnectedPage("enc:token");
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK,
            """{"error":{"message":"Something else broke","code":999}}""");
        var sender = Make(handler, connection);

        var result = await sender.SendAsync(Tenant, "psid-1", PageId, MessengerSurface.Facebook, "booking_confirmed", null, isWithinMessagingWindow: false, CancellationToken.None);

        Assert.Equal(MessengerSendFailureReason.ProviderError, result.FailureReason);
    }

    // #12200 — the warning must say what Meta said, or an expired token cannot be told from a policy refusal.
    [Fact]
    public async Task SendAsync_OnAProviderErrorEnvelope_CarriesWhatMetaSaid()
    {
        var connection = ConnectedPage("enc:token");
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.BadRequest,
            """{"error":{"message":"Error validating access token: Session has expired","type":"OAuthException","code":190,"error_subcode":463,"fbtrace_id":"AbC123"}}""");
        var sender = Make(handler, connection);

        var result = await sender.SendAsync(Tenant, "psid-1", PageId, MessengerSurface.Facebook, "booking_confirmed", null, isWithinMessagingWindow: false, CancellationToken.None);

        var detail = result.ProviderErrorDetail;
        Assert.NotNull(detail);
        Assert.Equal(400, detail.HttpStatus);
        Assert.Equal(190, detail.Code);
        Assert.Equal(463, detail.Subcode);
        Assert.Equal("OAuthException", detail.Type);
        Assert.Equal("AbC123", detail.FbtraceId);
        Assert.Contains("Session has expired", detail.Message);
        Assert.True(detail.IsConfigurationFault);
        Assert.Contains("code=190", detail.ToString());
    }

    [Fact]
    public async Task SendAsync_OnAnUnrecognisedProviderError_IsNotAConfigurationFault_AndCapsAVeryLongMessage()
    {
        var connection = ConnectedPage("enc:token");
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK,
            "{\"error\":{\"message\":\"" + new string('x', 1000) + "\",\"code\":999}}");
        var sender = Make(handler, connection);

        var result = await sender.SendAsync(Tenant, "psid-1", PageId, MessengerSurface.Facebook, "booking_confirmed", null, isWithinMessagingWindow: false, CancellationToken.None);

        Assert.NotNull(result.ProviderErrorDetail);
        Assert.False(result.ProviderErrorDetail.IsConfigurationFault);
        Assert.Equal(300, result.ProviderErrorDetail.Message!.Length);
    }

    [Fact]
    public async Task SendAsync_OnATransportFailure_FailsWithProviderError_RatherThanThrowing()
    {
        var connection = ConnectedPage("enc:token");
        var handler = new StubHttpMessageHandler(_ => throw new HttpRequestException("connection reset"));
        var sender = Make(handler, connection);

        var result = await sender.SendAsync(Tenant, "psid-1", PageId, MessengerSurface.Facebook, "booking_confirmed", null, isWithinMessagingWindow: false, CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal(MessengerSendFailureReason.ProviderError, result.FailureReason);
        Assert.Equal("meta_error", result.ProviderErrorCode);
    }

    // #5024 — the caller (MessengerNotificationDispatchWorker) needs a specific enough code to record as
    // MessengerPageConnection.DegradeReason; 401/429/503 are the three MarkMessengerPageDegradedCommand's
    // own doc-comment named as connection-health signals, everything else is a generic provider fault.
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "meta_401")]
    [InlineData(HttpStatusCode.TooManyRequests, "meta_429")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "meta_503")]
    [InlineData(HttpStatusCode.BadRequest, "meta_error")]
    public async Task SendAsync_OnAProviderHttpError_ClassifiesTheProviderErrorCodeByStatus(
        HttpStatusCode status, string expectedCode)
    {
        var connection = ConnectedPage("enc:token");
        var handler = StubHttpMessageHandler.Returning(status, """{"error":{"message":"nope","code":999}}""");
        var sender = Make(handler, connection);

        var result = await sender.SendAsync(Tenant, "psid-1", PageId, MessengerSurface.Facebook, "booking_confirmed", null, isWithinMessagingWindow: false, CancellationToken.None);

        Assert.Equal(MessengerSendFailureReason.ProviderError, result.FailureReason);
        Assert.Equal(expectedCode, result.ProviderErrorCode);
    }

    [Fact]
    public async Task SendAsync_OnAProviderHttpErrorWithNoErrorEnvelope_StillClassifiesByStatus()
    {
        var connection = ConnectedPage("enc:token");
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.Unauthorized, "not json");
        var sender = Make(handler, connection);

        var result = await sender.SendAsync(Tenant, "psid-1", PageId, MessengerSurface.Facebook, "booking_confirmed", null, isWithinMessagingWindow: false, CancellationToken.None);

        Assert.Equal(MessengerSendFailureReason.ProviderError, result.FailureReason);
        Assert.Equal("meta_401", result.ProviderErrorCode);
    }
}
