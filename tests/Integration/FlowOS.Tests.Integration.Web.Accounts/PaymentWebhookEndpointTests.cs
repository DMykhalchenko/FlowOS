using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #2370/DEC-067 — container-level integration coverage for the two anonymous payment webhook endpoints
// (`/payments/callback` LiqPay, `/payments/mono/callback` monobank), driving the real HTTP handlers +
// real ECDSA/SHA1 signature services + a real Postgres. The Application-layer unit tests already fake
// the signature service; these prove the whole endpoint path rejects a forged signature without
// mutating state and is idempotent on a redelivered webhook (no double completion, no duplicate stored
// card). The monobank public-key cache (a live api.monobank.ua call in production) is the only stub —
// swapped for a test ECDSA key we control, so the real MonobankSignatureService still runs.
// #5256 — the world is a CLASS fixture, so the container database, its migrations and the host are
// built ONCE for this class instead of once per [Fact]. xUnit constructs a test class per test, and
// with IAsyncLifetime on the class itself that meant eighteen databases, eighteen migration runs and
// eighteen hosts for eighteen facts — 231 seconds, the single most expensive class in the project.
//
// Sharing is safe here for the same reason the container already is: every test names its own tenant,
// its own client and its own order/invoice id, so what isolates a fact is its DATA, not its database.
public sealed class PaymentWebhookWorld : IAsyncLifetime
{
    public const string LiqPayPrivateKey = "test_liqpay_private_key";

    // #4236 — was its own dedicated PostgreSqlContainer ("flowos_pay_webhook_test"), held as a private
    // field so xUnit re-created it for EACH of this class's [Fact]s. SharedPostgresContainer's
    // .WithReuse(true) collapses this to the SAME physical container every other integration-test
    // project asks for; a fresh GUID-suffixed database on it keeps this world exactly as isolated as its
    // own dedicated container was.
    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _databaseName = "flowos_pay_webhook_test_" + Guid.NewGuid().ToString("N");

    // The key the REAL MonobankSignatureService will verify against (via the stubbed cache). A valid
    // X-Sign is this key's signature; a forged one is signed with a throwaway key.
    public ECDsa MonoKey { get; } = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public PaymentWebhookWebFactory Factory { get; private set; } = default!;

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseAsync(_databaseName);
        var connectionString = _postgres.GetConnectionString(_databaseName);

        // A Payment raises domain events, and since #2550 the outbox interceptor writes them into
        // flowos.outbox_messages inside the SAME SaveChanges — so a database with the payments schema
        // and no outbox table cannot persist a payment at all (#2579). Production has the table because
        // PlatformDbContext's migration owns it; migrating one module's context builds half of that.
        var options = new DbContextOptionsBuilder<PaymentsDbContext>()
            .UseNpgsql(connectionString).Options;
        await using (var ctx = new PaymentsDbContext(options))
            await ctx.Database.MigrateAsync();

        // AFTER the migrations, always — the same order every world uses now (#2995). This world has no
        // Platform, so nothing has created the table and OutboxSchema builds it from the owner's model.
        // The call used to have to come FIRST, and that ordering is what broke the moment a wider world
        // included Platform, whose own migration then found the table already there.
        await OutboxSchema.EnsureCreatedAsync(connectionString);

        Factory = new PaymentWebhookWebFactory(
            connectionString, MonoKey.ExportSubjectPublicKeyInfoPem(), LiqPayPrivateKey);
    }

    public async ValueTask DisposeAsync()
    {
        MonoKey.Dispose();
        await Factory.DisposeAsync();
        await _postgres.DisposeAsync();
    }
}

// the signature service; these prove the whole endpoint path rejects a forged signature without
// mutating state and is idempotent on a redelivered webhook (no double completion, no duplicate stored
// card). The monobank public-key cache (a live api.monobank.ua call in production) is the only stub —
// swapped for a test ECDSA key we control, so the real MonobankSignatureService still runs.
[Trait("Category", "RequiresContainer")]
public sealed class PaymentWebhookEndpointTests(PaymentWebhookWorld world)
    : IClassFixture<PaymentWebhookWorld>
{
    private const string LiqPayPrivateKey = PaymentWebhookWorld.LiqPayPrivateKey;

    private readonly ECDsa _monoKey = world.MonoKey;

    // The log sink is a singleton in the host, and the host is now shared by the whole class — so a
    // "the callback logged exactly one line" assertion has to mean THIS test's line. Cleared per test,
    // which is where isolation lives now that the host is not rebuilt for each one (#5256).
    private readonly PaymentWebhookWebFactory _factory = Fresh(world.Factory);

    private static PaymentWebhookWebFactory Fresh(PaymentWebhookWebFactory factory)
    {
        factory.Logs.Clear();
        return factory;
    }

    [Fact]
    public async Task MonobankCallback_ForgedSignature_Rejected_WithoutMutatingState()
    {
        var tenant = TenantId.New();
        var clientId = PaymentClientId.ForCrmClient(Guid.NewGuid());
        const string invoiceId = "inv_forged";
        await SeedMonobankPaymentAsync(tenant, clientId, orderId: "order_mono_forged", invoiceId);

        var body = MonobankBody(invoiceId, status: "success",
            walletCardToken: "wallet-forged", maskedPan: "444403******1902");
        // Sign with a DIFFERENT key — the endpoint's verifier holds our _monoKey's public part.
        using var wrongKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var forgedSign = Convert.ToBase64String(wrongKey.SignData(
            Encoding.UTF8.GetBytes(body), HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence));

        var response = await PostMonobankAsync(body, forgedSign);

        Assert.False(response.IsSuccessStatusCode);
        var payment = await GetPaymentByInvoiceAsync(invoiceId);
        Assert.Equal(PaymentStatus.Pending, payment.Status);
        Assert.Empty(await GetStoredMethodsAsync(tenant, clientId));
    }

    [Fact]
    public async Task LiqPayCallback_ForgedSignature_Rejected_WithoutMutatingState()
    {
        var tenant = TenantId.New();
        var clientId = PaymentClientId.ForCrmClient(Guid.NewGuid());
        const string orderId = "order_liq_forged";
        await SeedLiqPayPaymentAsync(tenant, clientId, orderId);

        var data = LiqPayData(orderId, status: "success", token: "liq-forged", mask: "473118*50", brand: "visa");

        var response = await PostLiqPayAsync(tenant, data, signature: "obviously_forged_signature");

        Assert.False(response.IsSuccessStatusCode);
        var payment = await GetPaymentByOrderAsync(tenant, orderId);
        Assert.Equal(PaymentStatus.Pending, payment.Status);
        Assert.Empty(await GetStoredMethodsAsync(tenant, clientId));
    }

    // #4318 — both callbacks parse an unauthenticated caller's payload BEFORE the signature check that
    // would refuse it, so a malformed payload used to throw and answer 500, writing an Error line into
    // the prod journal that pages the incidents topic. These assert the exact status, not merely
    // !IsSuccessStatusCode: a 500 is also unsuccessful, which is precisely the bug, so the loose
    // assertion the forged-signature tests above can afford would pass against the defect.
    [Theory]
    [InlineData("not base64 at all !!")]                                   // FormatException, observed on prod
    [InlineData("bm90IGpzb24=")]                                           // valid base64, not JSON
    [InlineData("NQ==")]                                                   // valid base64, JSON scalar 5
    [InlineData("eyJzdGF0dXMiOiJzdWNjZXNzIn0=")]                           // JSON object, no order_id
    public async Task LiqPayCallback_MalformedData_Answers400(string data)
    {
        var response = await PostLiqPayAsync(TenantId.New(), data, signature: "irrelevant");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("not json at all")]
    [InlineData("5")]
    [InlineData("[]")]
    public async Task MonobankCallback_BodyThatIsNotAJsonObject_Answers400(string body)
    {
        var response = await PostMonobankAsync(body, xSign: "irrelevant");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task MonobankCallback_RedeliveredValidWebhook_IsIdempotent()
    {
        var tenant = TenantId.New();
        var clientId = PaymentClientId.ForCrmClient(Guid.NewGuid());
        const string invoiceId = "inv_dup";
        await SeedMonobankPaymentAsync(tenant, clientId, orderId: "order_mono_dup", invoiceId);

        var body = MonobankBody(invoiceId, status: "success",
            walletCardToken: "wallet-dup", maskedPan: "444403******1902");
        // DER, because that is what monobank sends (#5050). This test used .NET's DEFAULT signature format
        // until then, and so did the verifier — two wrongs that agreed with each other, which is why an
        // end-to-end webhook test passed for months against a rail that could not verify a real callback.
        // Signing in the provider's format is what makes this a contract test rather than a mirror.
        var sign = Convert.ToBase64String(_monoKey.SignData(
            Encoding.UTF8.GetBytes(body), HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence));

        var first = await PostMonobankAsync(body, sign);
        var second = await PostMonobankAsync(body, sign);

        Assert.True(first.IsSuccessStatusCode);
        Assert.True(second.IsSuccessStatusCode);
        var payment = await GetPaymentByInvoiceAsync(invoiceId);
        Assert.Equal(PaymentStatus.Completed, payment.Status);
        // One card, not two — dedup by token_hash + the filtered unique index survive redelivery.
        Assert.Single(await GetStoredMethodsAsync(tenant, clientId));
    }

    [Fact]
    public async Task LiqPayCallback_RedeliveredValidWebhook_IsIdempotent()
    {
        var tenant = TenantId.New();
        var clientId = PaymentClientId.ForCrmClient(Guid.NewGuid());
        const string orderId = "order_liq_dup";
        await SeedLiqPayPaymentAsync(tenant, clientId, orderId);

        var data = LiqPayData(orderId, status: "success", token: "liq-dup", mask: "473118*50", brand: "visa");
        var sign = LiqPaySignature(data);

        var first = await PostLiqPayAsync(tenant, data, sign);
        var second = await PostLiqPayAsync(tenant, data, sign);

        Assert.True(first.IsSuccessStatusCode);
        Assert.True(second.IsSuccessStatusCode);
        var payment = await GetPaymentByOrderAsync(tenant, orderId);
        Assert.Equal(PaymentStatus.Completed, payment.Status);
        Assert.Single(await GetStoredMethodsAsync(tenant, clientId));
    }

    // #3967 — the first real LiqPay push on staging left no readable origin: Serilog recorded the
    // request and cloudflared logged no per-request detail, so "this came from LiqPay" had to be
    // ARGUED from the payload and the port bindings. These two assert the endpoint now writes the
    // answer down. They are a pair on purpose: the absence case is the one that matters, because a
    // field omitted from the line is indistinguishable from a line written before this existed, and
    // a silence that reads as a clean result is exactly what epic #3386 exists to stop.
    [Fact]
    public async Task LiqPayCallback_LogsCloudflareConnectingIp_WhenHeaderIsPresent()
    {
        var tenant = TenantId.New();
        const string orderId = "order_liq_origin_present";
        await SeedLiqPayPaymentAsync(tenant, PaymentClientId.ForCrmClient(Guid.NewGuid()), orderId);

        var data = LiqPayData(orderId, status: "success", token: "liq-origin-1", mask: "473118*50", brand: "visa");
        await PostLiqPayAsync(tenant, data, LiqPaySignature(data), new Dictionary<string, string>
        {
            ["CF-Connecting-IP"] = "185.35.145.1",  // flowos-guard:allow
            ["X-Forwarded-For"] = "185.35.145.1, 172.19.0.4",  // flowos-guard:allow
        });

        var line = SingleCallbackLogLineFor(tenant);
        Assert.Contains("CF-Connecting-IP 185.35.145.1", line, StringComparison.Ordinal);  // flowos-guard:allow
        Assert.Contains("X-Forwarded-For 185.35.145.1, 172.19.0.4", line, StringComparison.Ordinal);  // flowos-guard:allow
    }

    [Fact]
    public async Task LiqPayCallback_LogsOriginAsUnknown_WhenHeadersAreAbsent()
    {
        var tenant = TenantId.New();
        const string orderId = "order_liq_origin_absent";
        await SeedLiqPayPaymentAsync(tenant, PaymentClientId.ForCrmClient(Guid.NewGuid()), orderId);

        var data = LiqPayData(orderId, status: "success", token: "liq-origin-2", mask: "473118*50", brand: "visa");
        await PostLiqPayAsync(tenant, data, LiqPaySignature(data));

        // Written down as "unknown", never dropped from the line — that is the whole assertion.
        var line = SingleCallbackLogLineFor(tenant);
        Assert.Contains("CF-Connecting-IP unknown", line, StringComparison.Ordinal);
        Assert.Contains("X-Forwarded-For unknown", line, StringComparison.Ordinal);
    }

    // Nothing on this path may write the payload, the signature or a card field into the log. Asserted
    // over EVERY line the request produced, not over the origin line alone: the origin line cannot
    // contain them by construction, so scoping the check to it would pass green while a LogDebug of the
    // payload added next door leaked exactly what this names. The sink holds the whole request because
    // the factory replaces ILoggerFactory wholesale.
    [Fact]
    public async Task LiqPayCallback_LogsNoPayloadSignatureOrCardData()
    {
        var tenant = TenantId.New();
        const string orderId = "order_liq_origin_clean";
        await SeedLiqPayPaymentAsync(tenant, PaymentClientId.ForCrmClient(Guid.NewGuid()), orderId);

        var data = LiqPayData(orderId, status: "success", token: "liq-secret-token", mask: "473118*50", brand: "visa");
        var signature = LiqPaySignature(data);
        var before = _factory.Logs.Snapshot().Count;
        await PostLiqPayAsync(tenant, data, signature, new Dictionary<string, string>
        {
            ["CF-Connecting-IP"] = "185.35.145.2",  // flowos-guard:allow
        });

        // Everything written from this request onward. Asserting it is non-empty first keeps the three
        // DoesNotContain checks from passing over nothing at all.
        var written = _factory.Logs.Snapshot().Skip(before).ToList();
        Assert.NotEmpty(written);
        foreach (var line in written)
        {
            Assert.DoesNotContain(data, line, StringComparison.Ordinal);
            Assert.DoesNotContain(signature, line, StringComparison.Ordinal);
            Assert.DoesNotContain("liq-secret-token", line, StringComparison.Ordinal);
            Assert.DoesNotContain("473118*50", line, StringComparison.Ordinal);
        }
    }

    // #3967 — the header budget is ~32KB and this endpoint is anonymous and unthrottled, so an
    // unbounded copy into the log is a free amplifier. Bound, and the bound is asserted.
    [Fact]
    public async Task LiqPayCallback_TruncatesAnOverlongOriginHeader()
    {
        var tenant = TenantId.New();
        const string orderId = "order_liq_origin_long";
        await SeedLiqPayPaymentAsync(tenant, PaymentClientId.ForCrmClient(Guid.NewGuid()), orderId);

        var data = LiqPayData(orderId, status: "success", token: "liq-origin-3", mask: "473118*50", brand: "visa");
        var padded = new string('9', 4000);
        await PostLiqPayAsync(tenant, data, LiqPaySignature(data), new Dictionary<string, string>
        {
            ["CF-Connecting-IP"] = padded,
        });

        var line = SingleCallbackLogLineFor(tenant);
        Assert.DoesNotContain(padded, line, StringComparison.Ordinal);
        Assert.Contains("…[truncated]", line, StringComparison.Ordinal);
        Assert.True(line.Length < 500, $"origin line grew to {line.Length} chars — the cap is not holding.");
    }

    // The factory is shared by every test in this class, so the sink holds every callback's line.
    // Each test uses its own TenantId, which the message carries — asserting a SINGLE match also
    // proves the line was emitted exactly once per request rather than not at all.
    private string SingleCallbackLogLineFor(TenantId tenant) =>
        Assert.Single(_factory.Logs.Snapshot(),
            l => l.Contains("LiqPay callback received", StringComparison.Ordinal)
              && l.Contains(tenant.Value.ToString(), StringComparison.OrdinalIgnoreCase));

    // #3971 — the monobank sibling of the pair above (#3967 shipped LiqPay only). Origin is written
    // BEFORE the signature check, so a forged signature — which the pair below deliberately sends,
    // to keep these tests independent of a seeded payment — still leaves the line on the record. The
    // invoice id, not a tenant id, is the correlation key: the monobank endpoint takes no tenant.
    [Fact]
    // The 185.35.145.x literals below are INVENTED client addresses — what a payer's browser looks like
    // arriving through Cloudflare — not FlowOS infrastructure. They carry `flowos-guard:allow` because the
    // open-core identifier guard cannot tell a fabricated public IP from a real staging host, and it scans
    // whole staged files rather than diffs, so without the markers they block any commit that touches this
    // file (they predate the guard's widening to non-markdown files in #4870).
    public async Task MonobankCallback_LogsCloudflareConnectingIp_WhenHeaderIsPresent()
    {
        var body = MonobankBody("inv_origin_present", status: "success",
            walletCardToken: "wallet-origin-1", maskedPan: "444403******1902");

        await PostMonobankAsync(body, xSign: "forged", new Dictionary<string, string>
        {
            ["CF-Connecting-IP"] = "185.35.145.3",  // flowos-guard:allow
            ["X-Forwarded-For"] = "185.35.145.3, 172.19.0.4",  // flowos-guard:allow
        });

        var line = SingleMonobankCallbackLogLine();
        Assert.Contains("CF-Connecting-IP 185.35.145.3", line, StringComparison.Ordinal);  // flowos-guard:allow
        Assert.Contains("X-Forwarded-For 185.35.145.3, 172.19.0.4", line, StringComparison.Ordinal);  // flowos-guard:allow
    }

    [Fact]
    public async Task MonobankCallback_LogsOriginAsUnknown_WhenHeadersAreAbsent()
    {
        var body = MonobankBody("inv_origin_absent", status: "success",
            walletCardToken: "wallet-origin-2", maskedPan: "444403******1902");

        await PostMonobankAsync(body, xSign: "forged");

        var line = SingleMonobankCallbackLogLine();
        Assert.Contains("CF-Connecting-IP unknown", line, StringComparison.Ordinal);
        Assert.Contains("X-Forwarded-For unknown", line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MonobankCallback_LogsNoPayloadOrSignature()
    {
        var body = MonobankBody("inv_origin_clean", status: "success",
            walletCardToken: "wallet-secret-token", maskedPan: "444403******1902");
        const string xSign = "forged-signature-value";
        var before = _factory.Logs.Snapshot().Count;

        await PostMonobankAsync(body, xSign, new Dictionary<string, string>
        {
            ["CF-Connecting-IP"] = "185.35.145.4",  // flowos-guard:allow
        });

        var written = _factory.Logs.Snapshot().Skip(before).ToList();
        Assert.NotEmpty(written);
        foreach (var line in written)
        {
            Assert.DoesNotContain(body, line, StringComparison.Ordinal);
            Assert.DoesNotContain(xSign, line, StringComparison.Ordinal);
            Assert.DoesNotContain("wallet-secret-token", line, StringComparison.Ordinal);
        }
    }

    // Each test uses its own invoice id, which the message carries — asserting a SINGLE match also
    // proves the line was emitted exactly once per request rather than not at all.
    private string SingleMonobankCallbackLogLine() =>
        Assert.Single(_factory.Logs.Snapshot(),
            l => l.Contains("monobank callback received", StringComparison.Ordinal));

    // ── payload builders ─────────────────────────────────────────────────────────

    private static string MonobankBody(string invoiceId, string status, string walletCardToken, string maskedPan) =>
        JsonSerializer.Serialize(new
        {
            invoiceId,
            status,
            walletData = new { cardToken = walletCardToken, walletId = "w-1", status = "created", maskedPan },
        });

    private static string LiqPayData(string orderId, string status, string token, string mask, string brand)
    {
        var json = JsonSerializer.Serialize(new
        {
            order_id = orderId,
            status,
            token,
            sender_card_mask2 = mask,
            sender_card_type = brand,
        });
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
    }

    private static string LiqPaySignature(string data)
    {
        // Workaround: LiqPay v3 mandates SHA1 for signatures — mirrors LiqPaySignatureService.
#pragma warning disable CA5350
        var hash = SHA1.HashData(Encoding.UTF8.GetBytes(LiqPayPrivateKey + data + LiqPayPrivateKey));
#pragma warning restore CA5350
        return Convert.ToBase64String(hash);
    }

    // ── HTTP ─────────────────────────────────────────────────────────────────────

    private async Task<HttpResponseMessage> PostMonobankAsync(
        string body, string xSign, IDictionary<string, string>? headers = null)
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/payments/mono/callback")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        request.Headers.TryAddWithoutValidation("X-Sign", xSign);

        // Request headers, not content headers — CF-Connecting-IP is set by the tunnel on the request.
        foreach (var (name, value) in headers ?? new Dictionary<string, string>())
            request.Headers.TryAddWithoutValidation(name, value);

        return await client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> PostLiqPayAsync(
        TenantId tenant, string data, string signature, IDictionary<string, string>? headers = null)
    {
        using var client = _factory.CreateClient();
        using var request = new HttpRequestMessage(
            HttpMethod.Post, $"/payments/callback?tenantId={tenant.Value}")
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

        return await client.SendAsync(request);
    }

    // ── seeding + read-back (real container DB, via the app's DI) ─────────────────

    private async Task SeedMonobankPaymentAsync(TenantId tenant, PaymentClientId clientId, string orderId, string invoiceId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IPaymentRepository>();
        var order = await scope.ServiceProvider.GetRequiredService<OrderProvisioner>()
            .EnsureAsync(tenant, ConnectionOwner.Studio(tenant), clientId, orderId, 15000, "Test order", CancellationToken.None);
        var payment = Payment.Create(tenant, order.Id, clientId, orderId, amountKopecks: 15000, description: "Test order");
        payment.AttachMonobankInvoice(new MonobankInvoiceId(invoiceId), "https://pay.mono/test", DateTimeOffset.UtcNow);
        await repo.AddAsync(payment, CancellationToken.None);
        await repo.SaveChangesAsync(CancellationToken.None);
    }

    private async Task SeedLiqPayPaymentAsync(TenantId tenant, PaymentClientId clientId, string orderId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IPaymentRepository>();
        var order = await scope.ServiceProvider.GetRequiredService<OrderProvisioner>()
            .EnsureAsync(tenant, ConnectionOwner.Studio(tenant), clientId, orderId, 15000, "Test order", CancellationToken.None);
        var payment = Payment.Create(tenant, order.Id, clientId, orderId, amountKopecks: 15000, description: "Test order");
        await repo.AddAsync(payment, CancellationToken.None);
        await repo.SaveChangesAsync(CancellationToken.None);
    }

    private async Task<Payment> GetPaymentByInvoiceAsync(string invoiceId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IPaymentRepository>();
        return await repo.FindByMonobankInvoiceIdAsync(new MonobankInvoiceId(invoiceId), CancellationToken.None)
            ?? throw new InvalidOperationException($"seeded payment for invoice {invoiceId} not found");
    }

    private async Task<Payment> GetPaymentByOrderAsync(TenantId tenant, string orderId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IPaymentRepository>();
        return await repo.FindByProviderOrderRefAsync(tenant, orderId, CancellationToken.None)
            ?? throw new InvalidOperationException($"seeded payment for order {orderId} not found");
    }

    private async Task<IReadOnlyList<StoredPaymentMethod>> GetStoredMethodsAsync(TenantId tenant, PaymentClientId clientId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var repo = scope.ServiceProvider.GetRequiredService<IStoredPaymentMethodRepository>();
        return await repo.GetByClientAsync(tenant, clientId, CancellationToken.None);
    }
}

// WebApplicationFactory that boots the real app but points PaymentsDbContext at the test Postgres
// container, stubs the monobank public-key cache with a test key, and supplies the LiqPay fallback
// credential via config. Every other module gets a parseable (never-connected) connection string so
// Program can construct their DbContexts at startup — the payment-webhook path touches none of them.
public sealed class PaymentWebhookWebFactory : WebApplicationFactory<Program>
{
    private readonly string _paymentsConnectionString;
    private readonly string _monobankPublicKeyPem;
    private readonly string _liqPayPrivateKey;
    private readonly string _dataProtectionKeyDir =
        Path.Combine(Path.GetTempPath(), "flowos-pay-webhook-tests", Guid.NewGuid().ToString("N"));

    // #3967 — every log line the app writes through ILogger, captured for assertion.
    public CapturedLogSink Logs { get; } = new();

    public PaymentWebhookWebFactory(string paymentsConnectionString, string monobankPublicKeyPem, string liqPayPrivateKey)
    {
        _paymentsConnectionString = paymentsConnectionString;
        _monobankPublicKeyPem = monobankPublicKeyPem;
        _liqPayPrivateKey = liqPayPrivateKey;
    }

    private const string FakeConn = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev";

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
            ["ConnectionStrings:Payments"] = _paymentsConnectionString,
            ["ConnectionStrings:Scheduling"] = FakeConn,
            ["ConnectionStrings:Shop"] = FakeConn,
            ["ConnectionStrings:Telegram"] = FakeConn,
            // No PaymentProviderConnection row is seeded, so the credential resolver falls back to this
            // platform key — the same key the test signs LiqPay callbacks with.
            ["LiqPay:PrivateKey"] = _liqPayPrivateKey,
        }));

        builder.ConfigureTestServices(services =>
        {
            // #3967 — Program calls UseSerilog() WITHOUT writeToProviders, so a plain ILoggerProvider
            // registered here would never be written to and every assertion on the log would pass an
            // empty sink. Replacing ILoggerFactory outright is the one swap that actually intercepts
            // what the endpoint's ILogger<T> emits.
            services.RemoveAll<ILoggerFactory>();
            services.AddSingleton<ILoggerFactory>(new LoggerFactory([new CapturingLoggerProvider(Logs)]));

            services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(_dataProtectionKeyDir))
                .SetApplicationName("FlowOS");

            // Repoint PaymentsDbContext at the container (the app registered it from ConnectionStrings
            // already, but re-register defensively so the webhook and the test read the same DB).
            services.RemoveAll<DbContextOptions<PaymentsDbContext>>();
            services.AddDbContext<PaymentsDbContext>(o => o.UseNpgsql(_paymentsConnectionString));

            // Swap the network-bound monobank public-key cache for a test key so the REAL ECDSA
            // verifier runs against a key we can sign with.
            services.RemoveAll<IMonobankPublicKeyCache>();
            services.AddSingleton<IMonobankPublicKeyCache>(new FakeMonobankPublicKeyCache(_monobankPublicKeyPem));
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(_dataProtectionKeyDir))
            Directory.Delete(_dataProtectionKeyDir, recursive: true);
    }

    private sealed class FakeMonobankPublicKeyCache(string pem) : IMonobankPublicKeyCache
    {
        public Task<string> GetPublicKeyAsync(string merchantToken, CancellationToken cancellationToken) => Task.FromResult(pem);
        // Never asks for a re-fetch: this factory's key is fixed, so a forged-signature test must not
        // be able to make the verifier retry against a different one.
        public bool Invalidate(string merchantToken) => false;
    }
}

// #3967 — the app writes concurrently (the test host serves each request on its own thread), so the
// list is guarded and read back as a snapshot rather than enumerated live.
public sealed class CapturedLogSink
{
    private readonly List<string> _lines = [];

    internal void Add(string line)
    {
        lock (_lines)
            _lines.Add(line);
    }

    // A shared host (#5256) keeps its logger for the whole class, so what it captured outlives the
    // [Fact] that logged it. Cleared per test by whoever asserts on a count.
    internal void Clear()
    {
        lock (_lines)
            _lines.Clear();
    }

    internal IReadOnlyList<string> Snapshot()
    {
        lock (_lines)
            return [.. _lines];
    }
}

internal sealed class CapturingLoggerProvider(CapturedLogSink sink) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new CapturingLogger(sink);

    public void Dispose()
    {
    }

    private sealed class CapturingLogger(CapturedLogSink sink) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
                sink.Add(formatter(state, exception));
        }
    }
}
