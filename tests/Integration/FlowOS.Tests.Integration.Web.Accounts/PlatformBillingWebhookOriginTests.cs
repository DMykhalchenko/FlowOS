using System.Text;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #3971 — the platform-billing sibling of PaymentWebhookEndpointTests' LiqPay/monobank origin pair
// (#3967 shipped only /payments/callback). The origin line is written BEFORE the signature check, so a
// deliberately forged signature — used throughout to keep these tests independent of a seeded
// Subscription/PlatformDbContext — still leaves the line on the record; the 500 the forgery produces
// afterward is not what these assert. CapturedLogSink/CapturingLoggerProvider are reused from
// PaymentWebhookEndpointTests.cs (internal, same assembly).
public sealed class PlatformBillingWebhookOriginTests(PlatformBillingWebFactory factory) : IClassFixture<PlatformBillingWebFactory>
{
    private readonly PlatformBillingWebFactory _factory = Fresh(factory);

    // The log sink and the signature verifier are singletons in the host, and the host is one per class
    // now (#5256) — so both still hold what the previous [Fact] put there. Cleared per test.
    private static PlatformBillingWebFactory Fresh(PlatformBillingWebFactory factory)
    {
        factory.Logs.Clear();
        return factory;
    }


    [Fact]
    public async Task Callback_LogsCloudflareConnectingIp_WhenHeaderIsPresent()
    {
        await PostAsync(LiqPayData("order-origin-present"), signature: "forged", new Dictionary<string, string>
        {
            ["CF-Connecting-IP"] = "185.35.145.5", // flowos-guard:allow — made-up client address of the fixture, no host of ours
            ["X-Forwarded-For"] = "185.35.145.5, 172.19.0.4", // flowos-guard:allow — made-up client address of the fixture, no host of ours
        });

        var line = SingleCallbackLogLine();
        Assert.Contains("CF-Connecting-IP 185.35.145.5", line, StringComparison.Ordinal); // flowos-guard:allow — made-up client address of the fixture, no host of ours
        Assert.Contains("X-Forwarded-For 185.35.145.5, 172.19.0.4", line, StringComparison.Ordinal); // flowos-guard:allow — made-up client address of the fixture, no host of ours
    }

    [Fact]
    public async Task Callback_LogsOriginAsUnknown_WhenHeadersAreAbsent()
    {
        await PostAsync(LiqPayData("order-origin-absent"), signature: "forged");

        var line = SingleCallbackLogLine();
        Assert.Contains("CF-Connecting-IP unknown", line, StringComparison.Ordinal);
        Assert.Contains("X-Forwarded-For unknown", line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Callback_LogsNoPayloadOrSignature()
    {
        var data = LiqPayData("order-origin-clean");
        const string signature = "forged-signature-value";
        var before = _factory.Logs.Snapshot().Count;

        await PostAsync(data, signature, new Dictionary<string, string> { ["CF-Connecting-IP"] = "185.35.145.6" }); // flowos-guard:allow — made-up client address of the fixture, no host of ours

        var written = _factory.Logs.Snapshot().Skip(before).ToList();
        Assert.NotEmpty(written);
        foreach (var line in written)
        {
            Assert.DoesNotContain(data, line, StringComparison.Ordinal);
            Assert.DoesNotContain(signature, line, StringComparison.Ordinal);
        }
    }

    // #5162 — the endpoint is the one place that knows HOW an acquirer carries its payload and signature,
    // and the two we have disagree: LiqPay puts both in form fields, Monobank posts a JSON body and rides
    // its signature in the X-Sign header. Both must arrive at the handler as the same pair, or a whole
    // acquirer's callbacks are rejected for a reason no signature test would ever show.
    [Fact]
    public async Task Callback_ReadsLiqPaysShape_FromFormFields()
    {
        var data = LiqPayData("order-form-shape");

        await PostAsync(data, signature: "forged");

        Assert.Equal(data, _factory.Verifier.LastData);
        Assert.Equal("forged", _factory.Verifier.LastSignature);
    }

    // The body must arrive RAW, byte for byte. A signature is over bytes, so any round trip through a JSON
    // parser — key order, whitespace, escaping — would break verification in a way indistinguishable from
    // a forgery, and would do it only in production, against real callbacks.
    [Fact]
    public async Task Callback_ReadsMonobanksShape_RawBodyPlusXSignHeader()
    {
        const string body = """{"invoiceId":"i-1",  "status":"success",   "reference":"order-json-shape"}""";

        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/platform/billing/callback")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        request.Headers.TryAddWithoutValidation("X-Sign", "MEUCIQ-forged");

        await client.SendAsync(request);

        Assert.Equal(body, _factory.Verifier.LastData);
        Assert.Equal("MEUCIQ-forged", _factory.Verifier.LastSignature);
    }

    // Each test posts exactly once against a fresh factory instance (xUnit gives each [Fact] its own
    // class instance), so a single match also proves the line was emitted exactly once, not zero times.
    private string SingleCallbackLogLine() =>
        Assert.Single(_factory.Logs.Snapshot(),
            l => l.Contains("platform billing callback received", StringComparison.Ordinal));

    private static string LiqPayData(string orderId) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes($$"""{"order_id":"{{orderId}}","status":"success"}"""));

    private async Task PostAsync(string data, string signature, IDictionary<string, string>? headers = null)
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/platform/billing/callback")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["data"] = data,
                ["signature"] = signature,
            }),
        };

        // Request headers, not content headers — CF-Connecting-IP is set by the tunnel on the request.
        foreach (var (name, value) in headers ?? new Dictionary<string, string>())
            request.Headers.TryAddWithoutValidation(name, value);

        await client.SendAsync(request);
    }
}

// WebApplicationFactory that boots the real app with every module's connection string pointed at a
// never-connected placeholder (the callback path, given a forged signature, touches none of them) and
// PlatformDbContext swapped to EF in-memory so no Postgres container is needed at all — mirrors
// ConversionFormEndpointTests' factory.
public sealed class PlatformBillingWebFactory : WebApplicationFactory<Program>
{
    private readonly string _keyRoot =
        Path.Combine(Path.GetTempPath(), "flowos-platform-billing-tests", Guid.NewGuid().ToString("N"));

    private readonly string _platformDbName = "platform-billing-" + Guid.NewGuid().ToString("N");

    private const string FakeConn = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev";

    // #3971 — every log line the app writes through ILogger, captured for assertion.
    public CapturedLogSink Logs { get; } = new();

    // #5162 — what the ENDPOINT handed the verifier, which is the only way to see the shape it read. Always
    // refuses, so every test here keeps the forged-signature behaviour it was written against.
    public RecordingSignatureVerifier Verifier { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Platform"] = FakeConn,
            ["ConnectionStrings:Attendance"] = FakeConn,
            ["ConnectionStrings:Booking"] = FakeConn,
            ["ConnectionStrings:CRM"] = FakeConn,
            ["ConnectionStrings:ContentHub"] = FakeConn,
            ["ConnectionStrings:Gamification"] = FakeConn,
            ["ConnectionStrings:Integrations"] = FakeConn,
            ["ConnectionStrings:LearningPaths"] = FakeConn,
            ["ConnectionStrings:Memberships"] = FakeConn,
            ["ConnectionStrings:Notifications"] = FakeConn,
            ["ConnectionStrings:Payments"] = FakeConn,
            ["ConnectionStrings:Scheduling"] = FakeConn,
            ["ConnectionStrings:Shop"] = FakeConn,
            ["ConnectionStrings:Telegram"] = FakeConn,
            // Any value works — every test here forges the signature, so LiqPayBillingSignatureVerifier
            // never verifies against this key for real.
            ["PlatformBilling:LiqPayPrivateKey"] = "test-platform-billing-key",
        }));

        builder.ConfigureTestServices(services =>
        {
            // #3967 pattern — Program calls UseSerilog() WITHOUT writeToProviders, so a plain
            // ILoggerProvider registered here would never be written to. Replacing ILoggerFactory
            // outright is the one swap that actually intercepts what the endpoint's ILogger<T> emits.
            services.RemoveAll<ILoggerFactory>();
            services.AddSingleton<ILoggerFactory>(new LoggerFactory([new CapturingLoggerProvider(Logs)]));

            services.RemoveAll<FlowOS.Modules.Platform.Application.Billing.IBillingSignatureVerifier>();
            services.AddSingleton<FlowOS.Modules.Platform.Application.Billing.IBillingSignatureVerifier>(Verifier);

            services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(_keyRoot, "dp-keys")))
                .SetApplicationName("FlowOS");

            var inMemoryProvider = new ServiceCollection()
                .AddEntityFrameworkInMemoryDatabase()
                .BuildServiceProvider();
            SwapToInMemory<PlatformDbContext>(services, inMemoryProvider, _platformDbName);
        });
    }

    private static void SwapToInMemory<TContext>(
        IServiceCollection services, IServiceProvider inMemoryProvider, string dbName)
        where TContext : DbContext
    {
        var descriptors = services
            .Where(d => d.ServiceType == typeof(TContext)
                        || (d.ServiceType.IsGenericType
                            && d.ServiceType.GetGenericArguments() is [var arg]
                            && arg == typeof(TContext)))
            .ToList();
        foreach (var descriptor in descriptors)
            services.Remove(descriptor);

        services.AddDbContext<TContext>(options => options
            .UseInMemoryDatabase(dbName)
            .UseInternalServiceProvider(inMemoryProvider));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(_keyRoot))
            Directory.Delete(_keyRoot, recursive: true);
    }
}

public sealed class RecordingSignatureVerifier : FlowOS.Modules.Platform.Application.Billing.IBillingSignatureVerifier
{
    public string? LastData { get; private set; }
    public string? LastSignature { get; private set; }

    public Task<bool> VerifyAsync(string data, string signature, CancellationToken cancellationToken)
    {
        LastData = data;
        LastSignature = signature;
        return Task.FromResult(false);
    }
}
