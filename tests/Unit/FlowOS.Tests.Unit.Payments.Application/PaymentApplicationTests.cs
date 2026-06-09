using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

file sealed class FakePaymentRepository : IPaymentRepository
{
    private readonly List<Payment> _store = [];
    public Task<Payment?> FindAsync(PaymentId id, TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(p => p.Id == id && p.TenantId == tenantId));
    public Task<Payment?> FindByOrderIdAsync(TenantId tenantId, string orderId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(p => p.TenantId == tenantId && p.OrderId == orderId));
    public Task<IReadOnlyList<Payment>> GetByTenantAsync(TenantId tenantId, PaymentStatus? status, int skip, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>(_store.Where(p => p.TenantId == tenantId
            && (status == null || p.Status == status)).Skip(skip).Take(take).ToList());
    public Task<int> CountByTenantAsync(TenantId tenantId, PaymentStatus? status, CancellationToken ct)
        => Task.FromResult(_store.Count(p => p.TenantId == tenantId && (status == null || p.Status == status)));
    public Task AddAsync(Payment p, CancellationToken ct) { _store.Add(p); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

file sealed class FakeSignatureService : ILiqPaySignatureService
{
    public bool NextVerifyResult { get; set; } = true;
    public string ComputeSignature(string data) => "sig_" + data;
    public bool VerifySignature(string data, string signature) => NextVerifyResult;
    public string EncodeData(object payload) => Convert.ToBase64String(
        System.Text.Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(payload)));
}

public sealed class PaymentApplicationTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = new(Guid.NewGuid());

    // ── GenerateLiqPayCheckoutHandler ─────────────────────────────────────

    [Fact]
    public async Task GenerateCheckout_ValidInput_ReturnDataAndSignature()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        var result = await new GenerateLiqPayCheckoutHandler(repo, sig).HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, Client, "order-1", 10000, "Membership", "https://cb", "https://ret"),
            CancellationToken.None);

        Assert.NotEmpty(result.Data);
        Assert.NotEmpty(result.Signature);
        Assert.NotEqual(Guid.Empty, result.PaymentId);
    }

    [Fact]
    public async Task GenerateCheckout_DuplicateOrderId_Throws()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        var handler = new GenerateLiqPayCheckoutHandler(repo, sig);
        await handler.HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, Client, "order-dup", 10000, "Plan", "https://cb", "https://ret"),
            CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new GenerateLiqPayCheckoutCommand(Tenant, Client, "order-dup", 10000, "Plan", "https://cb", "https://ret"),
                CancellationToken.None));
    }

    // ── ProcessLiqPayCallbackHandler ──────────────────────────────────────

    [Fact]
    public async Task ProcessCallback_ValidSignature_Success_CompletesPayment()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();

        var checkout = await new GenerateLiqPayCheckoutHandler(repo, sig).HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, Client, "order-ok", 10000, "Plan", "https://cb", "https://ret"),
            CancellationToken.None);

        var dto = await new ProcessLiqPayCallbackHandler(repo, sig).HandleAsync(
            new ProcessLiqPayCallbackCommand(Tenant, "data", "sig", "order-ok", "success", null),
            CancellationToken.None);

        Assert.Equal("Completed", dto.Status);
    }

    [Fact]
    public async Task ProcessCallback_InvalidSignature_Throws()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService { NextVerifyResult = false };

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ProcessLiqPayCallbackHandler(repo, sig).HandleAsync(
                new ProcessLiqPayCallbackCommand(Tenant, "data", "bad_sig", "order-x", "success", null),
                CancellationToken.None));
    }

    [Fact]
    public async Task ProcessCallback_FailureStatus_MarksPaymentFailed()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        await new GenerateLiqPayCheckoutHandler(repo, sig).HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, Client, "order-fail", 10000, "Plan", "https://cb", "https://ret"),
            CancellationToken.None);

        var dto = await new ProcessLiqPayCallbackHandler(repo, sig).HandleAsync(
            new ProcessLiqPayCallbackCommand(Tenant, "data", "sig", "order-fail", "error", "3ds_verify"),
            CancellationToken.None);

        Assert.Equal("Failed", dto.Status);
    }

    [Fact]
    public async Task ProcessCallback_Duplicate_IsIdempotent()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        await new GenerateLiqPayCheckoutHandler(repo, sig).HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, Client, "order-idem", 10000, "Plan", "https://cb", "https://ret"),
            CancellationToken.None);

        var handler = new ProcessLiqPayCallbackHandler(repo, sig);
        var first = await handler.HandleAsync(
            new ProcessLiqPayCallbackCommand(Tenant, "data", "sig", "order-idem", "success", null), CancellationToken.None);
        var second = await handler.HandleAsync(
            new ProcessLiqPayCallbackCommand(Tenant, "data", "sig", "order-idem", "success", null), CancellationToken.None);

        Assert.Equal("Completed", first.Status);
        Assert.Equal("Completed", second.Status);
    }

    // ── LiqPaySignatureService unit tests ─────────────────────────────────

    [Fact]
    public void LiqPaySignature_ComputeAndVerify_RoundTrip()
    {
        var service = new FlowOS.Modules.Payments.Infrastructure.LiqPay.LiqPaySignatureService("test_key");
        var data = service.EncodeData(new { order_id = "1", amount = "100.00" });
        var sig = service.ComputeSignature(data);
        Assert.True(service.VerifySignature(data, sig));
    }

    [Fact]
    public void LiqPaySignature_TamperedData_FailsVerification()
    {
        var service = new FlowOS.Modules.Payments.Infrastructure.LiqPay.LiqPaySignatureService("test_key");
        var data = service.EncodeData(new { order_id = "1" });
        var sig = service.ComputeSignature(data);
        Assert.False(service.VerifySignature("tampered_data", sig));
    }

    // #794: an unconfigured key must not crash construction (the payments area resolves and renders);
    // signing fails only when actually attempted, with a typed domain error (not a raw 500).
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void LiqPaySignature_UnconfiguredKey_ConstructsButFailsOnSign(string key)
    {
        var service = new FlowOS.Modules.Payments.Infrastructure.LiqPay.LiqPaySignatureService(key);

        // EncodeData needs no key, so it still works.
        var data = service.EncodeData(new { order_id = "1" });

        var ex = Assert.Throws<InvalidOperationException>(() => service.ComputeSignature(data));
        Assert.Equal(
            FlowOS.BuildingBlocks.Application.Errors.DomainErrorCodes.Payment.LiqPayNotConfigured,
            ex.Message);
    }
}
