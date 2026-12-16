// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text;
using FlowOS.Modules.Telegram.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #5417 — an update the processor cannot handle must not become a retry storm. Telegram redelivers
/// anything that is not 2xx, IN ORDER, so one such update blocks every later one from everyone.
/// </summary>
/// <remarks>
/// Production sat in exactly that state: `pending_update_count` stuck at 1, five sign-in codes issued
/// and none claimed, no `/start` reaching the bot at all, while `last_error` advanced every couple of
/// minutes with `422 Unprocessable Entity`.
///
/// The endpoint already answered 200 to every refusal it could see and said why in its own comment.
/// What it could not see was `DomainProblemDetailsMiddleware`, which sits outside it and turns an
/// escaping domain error into a 422 — correct for an API caller, catastrophic for a retry machine that
/// reads only the status. So these tests assert the COMPOSITION, which is the thing neither file could
/// check on its own and the reason this defect existed at all.
/// </remarks>
public sealed class PlatformTelegramWebhookRetryStormTests : IClassFixture<ThrowingProcessorWebFactory>
{
    private const string Webhook = "/telegram/platform-webhook/test-webhook";

    private readonly ThrowingProcessorWebFactory _factory;

    public PlatformTelegramWebhookRetryStormTests(ThrowingProcessorWebFactory factory) => _factory = factory;

    /// A domain error is DETERMINISTIC — redelivering the identical update produces the identical
    /// throw — so retrying can only ever repeat it. 200 is the only answer that lets the queue advance.
    [Fact]
    public async Task ADomainErrorFromTheProcessor_StillAnswers200()
    {
        _factory.Processor.Throw = () => new InvalidOperationException("telegram.update_not_usable");

        var response = await PostAsync("{\"update_id\":1}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    /// The CONTROL, and the reason this is not a blanket catch: a transient infrastructure failure —
    /// a database briefly down — SHOULD be redelivered, so it must keep reaching Telegram as non-2xx.
    /// A test that only asserted the case above would pass just as well against `catch (Exception)`,
    /// which would silently discard real failures instead of retrying them.
    [Fact]
    public async Task AnInfrastructureFailure_IsNotSwallowed()
    {
        _factory.Processor.Throw = () => new TimeoutException("the database did not answer");

        // #8432 — UnhandledExceptionMiddleware turns an unhandled exception into a 500 (which StatusCodePages
        // then redirects), so the claim is what Telegram reads: not 2xx, hence redelivered.
        AssertRedelivered(await PostAsync("{\"update_id\":2}"));
    }

    /// The strictness of `IsDomainErrorCode` is load-bearing and surprising, so it is pinned here:
    /// a message that appends detail after the code carries spaces, does not qualify, and is therefore
    /// treated as an unexpected failure. Discovered while fixing this — `telegram.binding_code_too_long:
    /// 19 > 16` from #5411 is exactly that shape, and would have jammed the queue as a 500 rather than
    /// a 422. Same outcome, different status.
    [Fact]
    public async Task ACodeWithTrailingDetail_IsNotTreatedAsADomainError()
    {
        _factory.Processor.Throw = () => new InvalidOperationException("telegram.binding_code_too_long: 19 > 16");

        AssertRedelivered(await PostAsync("{\"update_id\":3}"));
    }

    private static void AssertRedelivered(HttpResponseMessage response)
    {
        Assert.False(response.IsSuccessStatusCode);
        Assert.NotEqual(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    private async Task<HttpResponseMessage> PostAsync(string payload)
    {
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var request = new HttpRequestMessage(HttpMethod.Post, Webhook)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("X-Telegram-Bot-Api-Secret-Token", "test-secret");
        return await client.SendAsync(request);
    }
}

public sealed class ThrowingProcessor : IPlatformTelegramWebhookProcessor
{
    public Func<Exception>? Throw { get; set; }

    public Task ProcessAsync(string rawJson, CancellationToken cancellationToken)
        => Throw is null ? Task.CompletedTask : throw Throw();
}

public sealed class ThrowingProcessorWebFactory : WebApplicationFactory<Program>
{
    private readonly string _seed = "tg-webhook-retry-" + Guid.NewGuid().ToString("N");

    public ThrowingProcessor Processor { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Platform"] = $"Host=localhost;Database={_seed};Username=flowos;Password=flowos_dev",
            ["Telegram:WebhookBaseUrl"] = "https://test.invalid",
            ["Telegram:PlatformBot:BotToken"] = "test-token",
            ["Telegram:PlatformBot:WebhookToken"] = "test-webhook",
            ["Telegram:PlatformBot:WebhookSecret"] = "test-secret",
            ["Telegram:PlatformBot:BotUsername"] = "test_bot",
        }));

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IPlatformTelegramWebhookProcessor>();
            services.AddSingleton<IPlatformTelegramWebhookProcessor>(Processor);
        });
    }
}
