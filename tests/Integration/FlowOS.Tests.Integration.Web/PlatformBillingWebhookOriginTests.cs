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
public sealed class PlatformBillingWebhookOriginTests : IDisposable
{
    private readonly PlatformBillingWebFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Callback_LogsCloudflareConnectingIp_WhenHeaderIsPresent()
    {
        await PostAsync(LiqPayData("order-origin-present"), signature: "forged", new Dictionary<string, string>
        {
            ["CF-Connecting-IP"] = "185.35.145.5",
            ["X-Forwarded-For"] = "185.35.145.5, 172.19.0.4",
        });

        var line = SingleCallbackLogLine();
        Assert.Contains("CF-Connecting-IP 185.35.145.5", line, StringComparison.Ordinal);
        Assert.Contains("X-Forwarded-For 185.35.145.5, 172.19.0.4", line, StringComparison.Ordinal);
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

        await PostAsync(data, signature, new Dictionary<string, string> { ["CF-Connecting-IP"] = "185.35.145.6" });

        var written = _factory.Logs.Snapshot().Skip(before).ToList();
        Assert.NotEmpty(written);
        foreach (var line in written)
        {
            Assert.DoesNotContain(data, line, StringComparison.Ordinal);
            Assert.DoesNotContain(signature, line, StringComparison.Ordinal);
        }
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
internal sealed class PlatformBillingWebFactory : WebApplicationFactory<Program>
{
    private readonly string _keyRoot =
        Path.Combine(Path.GetTempPath(), "flowos-platform-billing-tests", Guid.NewGuid().ToString("N"));

    private readonly string _platformDbName = "platform-billing-" + Guid.NewGuid().ToString("N");

    private const string FakeConn = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev";

    // #3971 — every log line the app writes through ILogger, captured for assertion.
    public CapturedLogSink Logs { get; } = new();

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
