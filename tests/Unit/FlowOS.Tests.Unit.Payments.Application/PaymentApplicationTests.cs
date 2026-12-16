using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using NSubstitute;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

file sealed class FakePaymentProviderCredentialResolver : IPaymentProviderCredentialResolver
{
    public string Credential { get; set; } = "fake-credential";
    public string? PublicKey { get; set; } = "fake-public-key";

    // #5051 — WHICH owner was asked about. Without this the fake answers identically for every owner, so
    // a test asserting "the payee's credential is used" passes just as well when the handler asks about
    // the tenant instead. That is the exact substitution the assertion is supposed to rule out.
    public ConnectionOwner? LastOwner { get; private set; }

    // Set to make ResolveAsync refuse, the way the real resolver refuses a Disconnected connection.
    public InvalidOperationException? Refusal { get; set; }

    public Task<ResolvedProviderCredential> ResolveAsync(ConnectionOwner owner, PaymentProvider provider, CancellationToken ct)
    {
        LastOwner = owner;
        return Refusal is null
            ? Task.FromResult(new ResolvedProviderCredential(Credential, IsPlatformFallback: false, PublicKey: PublicKey))
            : Task.FromException<ResolvedProviderCredential>(Refusal);
    }
}

// ADR-0017 — the order store every settlement path now provisions against. In-memory and per-handler,
// which is enough here: these tests exercise the settlement rows, and the order is what they hang on.
file sealed class FakeOrderRepository : IOrderRepository
{

    private readonly List<Order> _store = [];
    public Task<Order?> FindAsync(OrderId id, TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(o => o.Id == id && o.TenantId == tenantId));
    public Task<Order?> FindBySubjectRefAsync(TenantId tenantId, string subjectRef, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(o => o.TenantId == tenantId && o.SubjectRefs.Contains(subjectRef)));
    public Task<IReadOnlyList<Order>> GetByTenantInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    => Task.FromResult<IReadOnlyList<Order>>([]);

    public Task<IReadOnlyList<Order>> GetByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<Order>>(_store.Where(o => o.TenantId == tenantId).ToList());

    public Task<IReadOnlyList<Order>> GetUnattemptedAsync(
        DateTimeOffset createdBefore, IReadOnlyList<string> subjectPrefixes, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Order>>([]);

    public Task<IReadOnlyList<Order>> GetByClientAsync(PaymentClientId clientId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Order>>(_store.Where(o => o.ClientId == clientId).ToList());

    // #6293 — this fixture's orders are never payee-scoped, so the honest answer is the store's own
    // Payee match, matching GetByClientAsync's own style.
    public Task<IReadOnlyList<Order>> GetByPayeeInWindowAsync(ConnectionOwner payee, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Order>>(_store.Where(o => o.Payee == payee && o.CreatedAt >= from && o.CreatedAt <= to).ToList());
    public Task<IReadOnlyList<Order>> GetByPayeeAsync(ConnectionOwner payee, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Order>>(_store.Where(o => o.Payee == payee).ToList());

    public Task AddAsync(Order order, CancellationToken ct) { _store.Add(order); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

file static class Fakes
{
    public static OrderProvisioner Orders() => new(new FakeOrderRepository());

    // #5051 — ProcessMonobankCallbackHandler now reads the order to learn the payee whose merchant token
    // fetches the verification key, so a callback test must provision against the SAME store the invoice
    // was created in. A fresh one per call would leave the order invisible and the callback unverifiable.
    public static OrderProvisioner Orders(FakeOrderRepository repository) => new(repository);
}

// #4564 — a subject-configurable Pro fake for GenerateLiqPayCheckoutHandler's entitlement gate.
// Defaults to Pro on both overloads: every pre-existing GenerateCheckout test in this file predates
// the gate and asserts behaviour on the charge path itself, not on entitlement, so the fake must not
// silently start refusing them.
file sealed class FakeProEntitlementQuery(bool isPro = true) : IProEntitlementQuery
{
    public Task<bool> IsProAsync(TenantId tenant, CancellationToken cancellationToken) => Task.FromResult(isPro);
    public Task<bool> IsProAsync(PlatformActorId actor, CancellationToken cancellationToken) => Task.FromResult(isPro);
    public Task<bool> IsAtLeastAsync(TenantId tenant, ProTier minimumTier, CancellationToken cancellationToken) => Task.FromResult(isPro);
    public Task<bool> IsAtLeastAsync(PlatformActorId actor, ProTier minimumTier, CancellationToken cancellationToken) => Task.FromResult(isPro);
}

file sealed class FakePaymentRepository : IPaymentRepository
{

    private readonly List<Payment> _store = [];

    // #5064 — a mutation test proved the retry tests below were vacuous: this fake's Find* methods return
    // the SAME shared instance the first attempt already mutated (no clone, no rollback on a simulated
    // failure), so deleting a handler's entire retry block still left the assertions green — the
    // in-memory mutation was visible either way. These counters are what actually distinguishes "the
    // reload+reapply code ran" from "it didn't": the reload call site lives INSIDE the retry block, so
    // deleting that block drops the count from 2 to 1 regardless of what the shared object looks like.
    public int FindCallCount { get; private set; }
    public int FindByProviderOrderRefCallCount { get; private set; }
    public int FindByMonobankInvoiceIdCallCount { get; private set; }

    public Task<Payment?> FindAsync(PaymentId id, TenantId tenantId, CancellationToken ct)
    {
        FindCallCount++;
        return Task.FromResult(_store.FirstOrDefault(p => p.Id == id && p.TenantId == tenantId));
    }
    public Task<Payment?> FindByProviderOrderRefAsync(TenantId tenantId, string providerOrderRef, CancellationToken ct)
    {
        FindByProviderOrderRefCallCount++;
        return Task.FromResult(_store.FirstOrDefault(p => p.TenantId == tenantId && p.ProviderOrderRef == providerOrderRef));
    }
    public Task<IReadOnlyList<Payment>> GetByOrderAsync(OrderId orderId, TenantId tenantId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>(_store.Where(p => p.TenantId == tenantId && p.OrderId == orderId).ToList());
    public Task<Payment?> FindByMonobankInvoiceIdAsync(MonobankInvoiceId invoiceId, CancellationToken ct)
    {
        FindByMonobankInvoiceIdCallCount++;
        return Task.FromResult(_store.FirstOrDefault(p => p.MonobankInvoiceId == invoiceId));
    }
    // #2479 — the «Оплати» cell's window; this fake holds no payments, so an empty span is the honest answer.
    public Task<IReadOnlyList<Payment>> GetByTenantInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);

    // #6293 — Payment carries no Payee of its own; this fake has no orders to join against, so an
    // empty span is the honest answer, matching GetByTenantInWindowAsync's own style.
    public Task<IReadOnlyList<Payment>> GetByPayeeInWindowAsync(ConnectionOwner payee, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);

    public Task<IReadOnlyList<Payment>> GetByTenantAsync(TenantId tenantId, PaymentStatus? status, int skip, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>(_store.Where(p => p.TenantId == tenantId
            && (status == null || p.Status == status)).Skip(skip).Take(take).ToList());
    public Task<int> CountByTenantAsync(TenantId tenantId, PaymentStatus? status, CancellationToken ct)
        => Task.FromResult(_store.Count(p => p.TenantId == tenantId && (status == null || p.Status == status)));
    public Task<int> CountByTenantAndProviderAsync(TenantId tenantId, PaymentProvider provider, PaymentStatus? status, CancellationToken ct)
        => Task.FromResult(_store.Count(p => p.TenantId == tenantId && p.Provider == provider && (status == null || p.Status == status)));
    // #3417 — cross-tenant on purpose (the sweep has no tenant in context), so this fake does NOT filter
    // by tenant either: a fake that quietly narrowed it would hide the very property under test.
    // #4544 — the guard counts by PAYEE now. This fixture's payments are all the tenant's own, so the
    // faithful answer is the same rows CountByTenantAndProviderAsync sees; answering a flat zero would
    // have silently disarmed every INV-PAY-012 test in this file.
    public Task<int> CountBlockingPendingForPayeeAsync(ConnectionOwner payee, PaymentProvider provider, bool credentialProven, CancellationToken ct)
        => Task.FromResult(_store.Count(p => p.Provider == provider && p.Status == PaymentStatus.Pending
           && (credentialProven || p.MonobankInvoiceId is not null || p.PosOperationToken is not null
       || p.Kind == SettlementKind.Refund)));
    public Task<IReadOnlyList<Payment>> GetStalePendingAsync(DateTimeOffset createdBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>(_store
            .Where(p => p.Status == PaymentStatus.Pending && p.CreatedAt < createdBefore)
            .OrderBy(p => p.CreatedAt).Take(take).ToList());
    public Task<IReadOnlyList<Payment>> GetReminderCandidatesAsync(DateTimeOffset createdBefore, DateTimeOffset expiredNotBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>(_store
            .Where(p => p.CreatedAt < createdBefore
                && (p.Status == PaymentStatus.Pending
                    || (p.Status == PaymentStatus.Expired
                        && p.ExpiredAt is not null && p.ExpiredAt >= expiredNotBefore)))
            .OrderBy(p => p.CreatedAt).Take(take).ToList());
    public Task<IReadOnlyList<Payment>> GetRefundOwedAsync(int skip, int take, CancellationToken ct) => throw new NotSupportedException();
    public Task<IReadOnlyList<Payment>> GetLapsedFailuresAsync(DateTimeOffset failedBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>(_store
            .Where(p => p.Status == PaymentStatus.Failed && p.FailureLapsedAt is null
                     && p.FailedAt is not null && p.FailedAt < failedBefore)
            .OrderBy(p => p.FailedAt).Take(take).ToList());
    public Task<Payment?> FindUnconfirmedRefundOfAsync(TenantId tenantId, PaymentId originalId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(p => p.TenantId == tenantId && p.Kind == SettlementKind.Refund && p.RefundOfPaymentId == originalId
                                                       && p.Status == PaymentStatus.Pending && p.RefundUnconfirmedAt is not null));
    public Task<IReadOnlyList<Payment>> GetStuckRefundsAsync(DateTimeOffset createdBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>(_store
            .Where(p => p.Kind == SettlementKind.Refund && p.Status == PaymentStatus.Pending && p.CreatedAt < createdBefore && p.RefundUnconfirmedAt is null)
            .OrderBy(p => p.CreatedAt).Take(take).ToList());
    // #5053 — cross-tenant like the three sweeps above, and narrowed exactly the way the real query is:
    // a fake that dropped the Kind/Provider/invoice-id filters would answer for rows production never
    // hands the reconciler, which is the substitution those filters exist to prevent. #5073 adds the
    // older edge for the same reason: without it this fake would keep answering for a row the real query
    // has aged out, and the bound would be untestable here.
    public Task<IReadOnlyList<Payment>> GetStuckMonobankInvoicesAsync(DateTimeOffset createdBefore, DateTimeOffset createdNotBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>(_store
            .Where(p => p.Kind == SettlementKind.Charge && p.Status == PaymentStatus.Pending
                     && p.Provider == PaymentProvider.Monobank && p.MonobankInvoiceId is not null
                     && p.CreatedAt < createdBefore && p.CreatedAt >= createdNotBefore)
            .OrderBy(p => p.CreatedAt).Take(take).ToList());

    public Task<IReadOnlyList<Payment>> GetStuckTerminalChargesAsync(DateTimeOffset createdBefore, DateTimeOffset createdNotBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>(_store
            .Where(p => p.Kind == SettlementKind.Charge && p.Status == PaymentStatus.Pending
                     && p.Provider == PaymentProvider.MonobankTerminal && p.PosOperationToken is not null
                     && p.CreatedAt < createdBefore && p.CreatedAt >= createdNotBefore)
            .OrderBy(p => p.CreatedAt).Take(take).ToList());

    // #6425 — the Refund-kind sibling of the query above.
    public Task<IReadOnlyList<Payment>> GetStuckTerminalRefundsAsync(DateTimeOffset createdBefore, DateTimeOffset createdNotBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>(_store
            .Where(p => p.Kind == SettlementKind.Refund && p.Status == PaymentStatus.Pending
                     && p.Provider == PaymentProvider.MonobankTerminal && p.PosOperationToken is not null
                     && (p.RefundUnconfirmedAt is null || (p.RefundSuccessWithoutAmount && p.ReportedRefundKopecks is null))
                     && p.CreatedAt < createdBefore && p.CreatedAt >= createdNotBefore)
            .OrderBy(p => p.RefundUnconfirmedAt is not null).ThenBy(p => p.CreatedAt).Take(take).ToList());

    public Task<IReadOnlyList<Payment>> GetByClientAsync(PaymentClientId clientId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>(_store.Where(p => p.ClientId == clientId).ToList());

    public Task AddAsync(Payment p, CancellationToken ct) { _store.Add(p); return Task.CompletedTask; }

    // Both aggregates ride the same PaymentsDbContext, so this one commit is what persists the #3388
    // verification stamp too. Counted because the stamp on the LiqPay callback's idempotent early-return
    // branch is otherwise unfalsifiable: the assertions read the in-memory aggregate the handler already
    // mutated, so deleting that commit would leave every test green.
    public int SaveCount { get; private set; }
    // #4605 — a real SaveChanges honours its token, so this one must too: without the throw, a handler
    // that passed a cancelled request token here would still look like it committed.
    public Task SaveChangesAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        SaveCount++;
        return Task.CompletedTask;
    }

    // #4612 — whether the order-id index actually refuses a concurrent duplicate is a PostgreSQL fact,
    // proved in DuplicateOrderIdRaceTests against a real database. What this flag is for is the OTHER
    // half, which lives in the handler and nothing else covers: that a lost race is turned into
    // `payment.order_id_exists` rather than propagating as whatever the repository felt like.
    public bool NextSaveLosesTheOrderIdRace { get; set; }

    public Task<bool> TrySaveChangesAsync(Payment payment, CancellationToken ct)
    {
        if (NextSaveLosesTheOrderIdRace)
            return Task.FromResult(false);

        // Counted like the plain save it replaced, so an assertion about "how many times did this commit"
        // keeps meaning that across both paths.
        SaveCount++;
        return Task.FromResult(true);
    }

    // #5064 — whether the xmin token actually rejects a concurrent writer is a PostgreSQL fact, proved
    // against a real database elsewhere. What this flag is for is the call-site behavior nothing else
    // covers: that a lost race is turned into a reload-and-retry (webhooks) or a skip-and-log (sweeps),
    // never propagated or silently overwritten. One-shot, like a real race: the SECOND attempt on the
    // same row is not itself racing anyone.
    public bool NextSaveLosesTheConcurrencyRace { get; set; }
    public int DiscardCount { get; private set; }
    public void DiscardUnsaved() => DiscardCount++;

    // #5887 review — the one-shot flag above can't express "lost the race TWICE", which the replay
    // sweep's bounded-to-one-retry branch needs a test to reach at all.
    public bool AlwaysLoseTheConcurrencyRace { get; set; }

    // #12438 — sees the rows as they are at the commit: an assertion on the in-memory aggregate passes with the save deleted or moved above the change.
    public Action<IReadOnlyCollection<Payment>>? OnConcurrentSave { get; set; }

    public Task<bool> TrySaveConcurrentlyAsync(Payment payment, CancellationToken ct)
        => TrySaveConcurrentlyAsync([payment], ct);

    public Task<bool> TrySaveConcurrentlyAsync(IReadOnlyCollection<Payment> payments, CancellationToken ct)
    {
        if (AlwaysLoseTheConcurrencyRace)
            return Task.FromResult(false);

        if (NextSaveLosesTheConcurrencyRace)
        {
            NextSaveLosesTheConcurrencyRace = false;
            return Task.FromResult(false);
        }

        OnConcurrentSave?.Invoke(payments);
        SaveCount++;
        return Task.FromResult(true);
    }
}

// #2872 — a seedable connection store so a handler test can exercise "connection Connected" vs "no
// connection" without touching the real repository.
file sealed class FakeProviderConnectionRepository : IPaymentProviderConnectionRepository
{
    private readonly List<PaymentProviderConnection> _store = [];
    public FakeProviderConnectionRepository(params PaymentProviderConnection[] seed) => _store.AddRange(seed);

    public Task<PaymentProviderConnection?> FindAsync(ConnectionOwner owner, PaymentProvider provider, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(c => c.Owner == owner && c.Provider == provider));
    public Task<IReadOnlyList<PaymentProviderConnection>> GetByOwnerAsync(ConnectionOwner owner, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<PaymentProviderConnection>>(_store.Where(c => c.Owner == owner).ToList());
    public Task AddAsync(PaymentProviderConnection connection, CancellationToken ct) { _store.Add(connection); return Task.CompletedTask; }
    public int SaveCount { get; private set; }
    public Task SaveChangesAsync(CancellationToken ct) { SaveCount++; return Task.CompletedTask; }
}

file sealed class FakeMonobankApiClient : IMonobankApiClient
{
    public string InvoiceId { get; set; } = "inv_fake";
    public string PageUrl { get; set; } = "https://pay.monobank.ua/inv_fake";
    // #4605 — the two ways the call can end without an answer: monobank refuses the token, or it mints
    // the invoice and the response is lost. From here they are the same throw; the property under test is
    // that neither leaves a row behind, so one seam covers both.
    public Exception? Throws { get; set; }
    public int Calls { get; private set; }
    // #4605 — stands in for the client dropping mid-checkout: monobank has minted, and the request token
    // the handler was called with is now cancelled. Nothing past this point may honour it.
    public CancellationTokenSource? CancelWhenCalled { get; set; }
    public Task<(string InvoiceId, string PageUrl)> CreateInvoiceAsync(
        long amountKopecks, string description, string orderId,
        string webHookUrl, string redirectUrl, string merchantToken,
        bool saveCard, string? walletId, CancellationToken ct)
    {
        Calls++;
        CancelWhenCalled?.Cancel();
        return Throws is null ? Task.FromResult((InvoiceId, PageUrl)) : Task.FromException<(string, string)>(Throws);
    }

    // #5053 — the status re-query. `null` is the INCONCLUSIVE answer the real client gives for a
    // transport error or an unparseable body, and is the default here deliberately: a fake that answered
    // some status by default would let a test pass without ever saying what monobank said.
    public MonobankInvoiceStatusResult? StatusResult { get; set; }
    public string? LastStatusInvoiceId { get; private set; }
    public string? LastStatusToken { get; private set; }
    public int StatusCalls { get; private set; }

    // #5053 — a row that blows up rather than answering. The real client swallows transport failures, so
    // this stands in for what it CANNOT swallow: a defect, a mapping error, anything unforeseen. The
    // property under test is that one such row does not become a permanent head-of-batch blocker.
    public Exception? ThrowsOnFirstStatusCall { get; set; }

    public Task<MonobankInvoiceStatusResult?> GetInvoiceStatusAsync(
        string invoiceId, string merchantToken, CancellationToken ct)
    {
        StatusCalls++;
        LastStatusInvoiceId = invoiceId;
        LastStatusToken = merchantToken;

        if (StatusCalls == 1 && ThrowsOnFirstStatusCall is { } boom)
            return Task.FromException<MonobankInvoiceStatusResult?>(boom);

        return Task.FromResult(StatusResult);
    }

    public Task<byte[]?> GetReceiptAsync(string invoiceId, string merchantToken, CancellationToken cancellationToken)
        => throw new NotSupportedException("This fake covers checkout, not receipts.");

    // #5057 — a checkout fake never refunds; this is the honest answer, not a silent success.
    public Task<MonobankCancelResult?> CancelInvoiceAsync(
        string invoiceId, string extRef, long amountKopecks, string merchantToken, CancellationToken cancellationToken)
        => throw new NotSupportedException("This fake covers checkout, not refunds.");

}

file sealed class FakeStoredPaymentMethodRepository : IStoredPaymentMethodRepository
{
    public List<FlowOS.Modules.Payments.Domain.Aggregates.StoredPaymentMethod> Store { get; } = [];
    public Task<FlowOS.Modules.Payments.Domain.Aggregates.StoredPaymentMethod?> FindAsync(
        StoredPaymentMethodId id, TenantId tenantId, CancellationToken ct)
        => Task.FromResult(Store.FirstOrDefault(m => m.Id == id && m.TenantId == tenantId));
    public Task<FlowOS.Modules.Payments.Domain.Aggregates.StoredPaymentMethod?> FindActiveByTokenHashAsync(
        TenantId tenantId, PaymentClientId clientId, PaymentProvider provider, string tokenHash, CancellationToken ct)
        => Task.FromResult(Store.FirstOrDefault(m =>
            m.TenantId == tenantId && m.ClientId == clientId && m.Provider == provider
            && m.TokenHash == tokenHash && m.Status == FlowOS.Modules.Payments.Domain.Aggregates.StoredPaymentMethodStatus.Active));
    public Task<IReadOnlyList<FlowOS.Modules.Payments.Domain.Aggregates.StoredPaymentMethod>> GetByClientAsync(
        TenantId tenantId, PaymentClientId clientId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<FlowOS.Modules.Payments.Domain.Aggregates.StoredPaymentMethod>>(
            Store.Where(m => m.TenantId == tenantId && m.ClientId == clientId).ToList());
    public Task<bool> TryAddAsync(FlowOS.Modules.Payments.Domain.Aggregates.StoredPaymentMethod method, CancellationToken ct)
    {
        Store.Add(method);
        return Task.FromResult(true);
    }
    public Task<bool> HasActiveMethodAsync(TenantId tenantId, PaymentClientId clientId, CancellationToken ct)
        => Task.FromResult(Store.Any(m => m.TenantId == tenantId && m.ClientId == clientId
            && m.Status == FlowOS.Modules.Payments.Domain.Aggregates.StoredPaymentMethodStatus.Active));
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

file sealed class FakeMonobankSignatureService : IMonobankSignatureService
{
    public bool NextVerifyResult { get; set; } = true;

    // #5051 — the token the caller resolved, recorded so a test can assert the callback is verified
    // against the PAYEE's credential rather than whatever happened to be lying around.
    public string? LastMerchantToken { get; private set; }

    public Task<bool> VerifySignatureAsync(string body, string xSignBase64, string merchantToken, CancellationToken cancellationToken)
    {
        LastMerchantToken = merchantToken;
        return Task.FromResult(NextVerifyResult);
    }
}

file sealed class FakeSignatureService : ILiqPaySignatureService
{
    public bool NextVerifyResult { get; set; } = true;
    public string ComputeSignature(string data, string privateKey) => "sig_" + data;
    public bool VerifySignature(string data, string signature, string privateKey) => NextVerifyResult;
    public string EncodeData(object payload) => Convert.ToBase64String(
        System.Text.Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(payload, new System.Text.Json.JsonSerializerOptions
        {
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        })));
}

file sealed class FakeCredentialEncryptionService : ICredentialEncryptionService
{
    public string Encrypt(string plaintext, ConnectionOwner owner) => "enc:" + plaintext;
    public string Decrypt(string ciphertext, ConnectionOwner owner) => ciphertext["enc:".Length..];
}

file sealed class FakeProviderTokenHasher : IProviderTokenHasher
{
    public string Hash(string token) => "hash:" + token;
}

// #5887 — in-memory, per-handler, mirrors every other Fake*Repository in this file: enough to
// exercise the queue-and-replay path without a real DbContext.
file sealed class FakeQueuedMonobankCallbackRepository : IQueuedMonobankCallbackRepository
{
    private readonly List<QueuedMonobankCallback> _store = [];
    public IReadOnlyList<QueuedMonobankCallback> All => _store;

    public Task<QueuedMonobankCallback?> FindAsync(TenantId tenantId, MonobankInvoiceId invoiceId, bool isWalletCallback, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(q =>
            q.TenantId == tenantId && q.MonobankInvoiceId == invoiceId && q.IsWalletCallback == isWalletCallback));

    public Task<int> CountAsync(TenantId tenantId, MonobankInvoiceId invoiceId, bool isWalletCallback, CancellationToken ct)
        => Task.FromResult(_store.Count(q => q.TenantId == tenantId && q.MonobankInvoiceId == invoiceId && q.IsWalletCallback == isWalletCallback));

    public Task<bool> ExistsAsync(TenantId tenantId, MonobankInvoiceId invoiceId, bool isWalletCallback, string bodyHash, CancellationToken ct)
        => Task.FromResult(_store.Any(q =>
            q.TenantId == tenantId && q.MonobankInvoiceId == invoiceId && q.IsWalletCallback == isWalletCallback && q.BodyHash == bodyHash));

    public Task<bool> TryAddAsync(QueuedMonobankCallback callback, CancellationToken ct)
    {
        if (_store.Any(q => q.TenantId == callback.TenantId && q.MonobankInvoiceId == callback.MonobankInvoiceId
                            && q.IsWalletCallback == callback.IsWalletCallback && q.BodyHash == callback.BodyHash))
            return Task.FromResult(false);

        _store.Add(callback);
        return Task.FromResult(true);
    }

    public Task<IReadOnlyList<QueuedMonobankCallback>> GetPendingAsync(int batchSize, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<QueuedMonobankCallback>>(
            _store.Where(q => q.Status == QueuedCallbackStatus.Pending).OrderBy(q => q.ReceivedAt).Take(batchSize).ToList());

    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

file sealed class FakeQueuedLiqPayCallbackRepository : IQueuedLiqPayCallbackRepository
{
    private readonly List<QueuedLiqPayCallback> _store = [];
    public IReadOnlyList<QueuedLiqPayCallback> All => _store;

    public Task<int> CountAsync(TenantId tenantId, string providerOrderRef, CancellationToken ct)
        => Task.FromResult(_store.Count(q => q.TenantId == tenantId && q.ProviderOrderRef == providerOrderRef));

    public Task<bool> ExistsAsync(TenantId tenantId, string providerOrderRef, string bodyHash, CancellationToken ct)
        => Task.FromResult(_store.Any(q => q.TenantId == tenantId && q.ProviderOrderRef == providerOrderRef && q.BodyHash == bodyHash));

    public Task<bool> TryAddAsync(QueuedLiqPayCallback callback, CancellationToken ct)
    {
        if (_store.Any(q => q.TenantId == callback.TenantId && q.ProviderOrderRef == callback.ProviderOrderRef && q.BodyHash == callback.BodyHash))
            return Task.FromResult(false);

        _store.Add(callback);
        return Task.FromResult(true);
    }

    public Task<IReadOnlyList<QueuedLiqPayCallback>> GetPendingAsync(int batchSize, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<QueuedLiqPayCallback>>(
            _store.Where(q => q.Status == QueuedCallbackStatus.Pending).OrderBy(q => q.ReceivedAt).Take(batchSize).ToList());

    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

// Answers «no such payment» unless a test says otherwise: the ordinary state of a checkout nobody paid.
file sealed class FakeLiqPayStatusClient : ILiqPayStatusClient
{
    public Func<string, string?> Answer { get; init; } = _ => "{\"status\":\"error\",\"err_code\":\"payment_not_found\"}";

    public Task<string?> GetChargeStatusAsync(ConnectionOwner payee, string providerOrderRef, CancellationToken ct)
        => Task.FromResult(Answer(providerOrderRef));
}

file sealed class FixedClock(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

file sealed class CapturingLogger<T> : Microsoft.Extensions.Logging.ILogger<T>
{
    public List<(Microsoft.Extensions.Logging.LogLevel Level, string Message)> Entries { get; } = [];
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;
    public void Log<TState>(
        Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId,
        TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        => Entries.Add((logLevel, formatter(state, exception)));
}

public sealed class PaymentApplicationTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());

    // #3388 — both the LiqPay callback and the monobank invoice handler now stamp the tenant's connection,
    // so they take the connection store. Unseeded it holds nothing to stamp, which is what the tests that
    // are not about verification want; the tests that ARE about it seed a connection and read it back.
    private static IPaymentProviderConnectionRepository Connections(params PaymentProviderConnection[] seed)
        => new FakeProviderConnectionRepository(seed);

    // ── PrivatBank «Термінал» (NFC POS) in-person charge (#2872) ──────────

    private static readonly PosOperationToken PosToken = new("jwt-operation-token");

    private static PaymentProviderConnection ConnectedTerminal() =>
        PaymentProviderConnection.Connect(ConnectionOwner.Studio(Tenant), PaymentProvider.PrivatBankTerminal,
            new ProviderCredential("cipher"), null, Guid.NewGuid(), DateTimeOffset.UtcNow);

    [Fact]
    public async Task InitiatePosCharge_NoConnection_Refuses()
    {
        var handler = new InitiatePosChargeHandler(new FakePaymentRepository(), Fakes.Orders(), new FakeProviderConnectionRepository());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new InitiatePosChargeCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-1", 85000, "Mat", PosToken), CancellationToken.None));
        Assert.Equal("payment.pos_provider_not_connected", ex.Message);
    }

    [Fact]
    public async Task InitiatePosCharge_Connected_CreatesPendingPayment_CarryingTheToken()
    {
        var payments = new FakePaymentRepository();
        var handler = new InitiatePosChargeHandler(payments, Fakes.Orders(), new FakeProviderConnectionRepository(ConnectedTerminal()));

        var id = await handler.HandleAsync(
            new InitiatePosChargeCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-ok", 85000, "Mat", PosToken), CancellationToken.None);

        var payment = await payments.FindAsync(id, Tenant, CancellationToken.None);
        Assert.NotNull(payment);
        Assert.Equal(PaymentStatus.Pending, payment!.Status);
        Assert.Equal(PosToken, payment.PosOperationToken);
    }

    [Fact]
    public async Task InitiatePosCharge_DuplicateOrder_Refuses()
    {
        var payments = new FakePaymentRepository();
        var handler = new InitiatePosChargeHandler(payments, Fakes.Orders(), new FakeProviderConnectionRepository(ConnectedTerminal()));
        await handler.HandleAsync(new InitiatePosChargeCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-dup", 85000, "Mat", PosToken), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new InitiatePosChargeCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-dup", 85000, "Mat", PosToken), CancellationToken.None));
        Assert.Equal("payment.order_already_recorded", ex.Message);
    }

    [Fact]
    public async Task MarkPosChargeCompleted_SettlesTheCharge()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedTerminal());
        var id = await new InitiatePosChargeHandler(payments, Fakes.Orders(), connections)
            .HandleAsync(new InitiatePosChargeCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-c", 85000, "Mat", PosToken), CancellationToken.None);

        await new MarkPosChargeCompletedHandler(payments, new FakeOrderRepository(), connections)
            .HandleAsync(new MarkPosChargeCompletedCommand(Tenant, id, "bank-ref-77"), CancellationToken.None);

        var payment = await payments.FindAsync(id, Tenant, CancellationToken.None);
        Assert.Equal(PaymentStatus.Completed, payment!.Status);
        Assert.Equal("bank-ref-77", payment.CallbackData);
    }

    // #5064 — a lost race must not throw or silently drop the settlement: the handler reloads and
    // reapplies MarkPosChargeCompleted once (already idempotent at the aggregate), and the terminal's
    // confirmed charge still lands.
    [Fact]
    public async Task MarkPosChargeCompleted_LosesConcurrencyRaceOnce_RetriesAndStillSettles()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedTerminal());
        var id = await new InitiatePosChargeHandler(payments, Fakes.Orders(), connections)
            .HandleAsync(new InitiatePosChargeCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-retry", 85000, "Mat", PosToken), CancellationToken.None);

        payments.NextSaveLosesTheConcurrencyRace = true;
        var findsBefore = payments.FindCallCount;

        await new MarkPosChargeCompletedHandler(payments, new FakeOrderRepository(), connections)
            .HandleAsync(new MarkPosChargeCompletedCommand(Tenant, id, "bank-ref-retry"), CancellationToken.None);

        // #5064 — a mutation test proved a version of this assertion alone is vacuous: the fake's FindAsync
        // returns the SAME instance the first attempt already mutated, so the final status looks right
        // even with the whole retry block deleted. The call-count delta is what actually distinguishes
        // "the handler reloaded and reapplied" from "the in-memory mutation was visible anyway" — the
        // reload's FindAsync call lives INSIDE the retry block, so deleting it drops this from 2 to 1.
        Assert.Equal(2, payments.FindCallCount - findsBefore);

        var payment = await payments.FindAsync(id, Tenant, CancellationToken.None);
        Assert.Equal(PaymentStatus.Completed, payment!.Status);
        Assert.Equal("bank-ref-retry", payment.CallbackData);
    }

    // #4606 — the rail could take money indefinitely and still read as never verified: MarkVerified had
    // exactly two call sites, neither of them PrivatBank's. A confirmed check.php result is the bank
    // accepting the tenant's own credential, which is what the stamp means (#3388).
    [Fact]
    public async Task MarkPosChargeCompleted_StampsTheTerminalConnectionAsVerified()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedTerminal());
        var id = await new InitiatePosChargeHandler(payments, Fakes.Orders(), connections)
            .HandleAsync(new InitiatePosChargeCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-v", 85000, "Mat", PosToken), CancellationToken.None);

        var before = await connections.FindAsync(ConnectionOwner.Studio(Tenant), PaymentProvider.PrivatBankTerminal, CancellationToken.None);
        Assert.Null(before!.LastVerifiedAt);

        await new MarkPosChargeCompletedHandler(payments, new FakeOrderRepository(), connections)
            .HandleAsync(new MarkPosChargeCompletedCommand(Tenant, id, "bank-ref-88"), CancellationToken.None);

        var after = await connections.FindAsync(ConnectionOwner.Studio(Tenant), PaymentProvider.PrivatBankTerminal, CancellationToken.None);
        Assert.NotNull(after!.LastVerifiedAt);
    }

    // The stamp must not outlive a transition that threw. Both repositories share one scoped
    // PaymentsDbContext, so a connection mutated before the throw stays tracked and dirty and commits on
    // the next SaveChanges in the circuit — recording the credential as provider-verified on the one path
    // where the provider result was unusable.
    [Fact]
    public async Task MarkPosChargeCompleted_BlankBankReference_LeavesTheConnectionUnverified()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedTerminal());
        var id = await new InitiatePosChargeHandler(payments, Fakes.Orders(), connections)
            .HandleAsync(new InitiatePosChargeCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-nv", 85000, "Mat", PosToken), CancellationToken.None);

        await Assert.ThrowsAsync<ArgumentException>(() => new MarkPosChargeCompletedHandler(payments, new FakeOrderRepository(), connections)
            .HandleAsync(new MarkPosChargeCompletedCommand(Tenant, id, "   "), CancellationToken.None));

        var connection = await connections.FindAsync(ConnectionOwner.Studio(Tenant), PaymentProvider.PrivatBankTerminal, CancellationToken.None);
        Assert.Null(connection!.LastVerifiedAt);
    }

    // No row means the charge ran on a credential that belongs to no connection — nothing to stamp, and
    // the settlement must still go through rather than throwing on the missing connection.
    [Fact]
    public async Task MarkPosChargeCompleted_NoConnection_StillSettles()
    {
        var payments = new FakePaymentRepository();
        var id = await new InitiatePosChargeHandler(payments, Fakes.Orders(), new FakeProviderConnectionRepository(ConnectedTerminal()))
            .HandleAsync(new InitiatePosChargeCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-nc", 85000, "Mat", PosToken), CancellationToken.None);

        await new MarkPosChargeCompletedHandler(payments, new FakeOrderRepository(), new FakeProviderConnectionRepository())
            .HandleAsync(new MarkPosChargeCompletedCommand(Tenant, id, "bank-ref-99"), CancellationToken.None);

        var payment = await payments.FindAsync(id, Tenant, CancellationToken.None);
        Assert.Equal(PaymentStatus.Completed, payment!.Status);
    }

    [Fact]
    public async Task MarkPosChargeFailed_FailsTheCharge()
    {
        var payments = new FakePaymentRepository();
        var id = await new InitiatePosChargeHandler(payments, Fakes.Orders(), new FakeProviderConnectionRepository(ConnectedTerminal()))
            .HandleAsync(new InitiatePosChargeCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-f", 85000, "Mat", PosToken), CancellationToken.None);

        await new MarkPosChargeFailedHandler(payments)
            .HandleAsync(new MarkPosChargeFailedCommand(Tenant, id, "terminal.declined"), CancellationToken.None);

        var payment = await payments.FindAsync(id, Tenant, CancellationToken.None);
        Assert.Equal(PaymentStatus.Failed, payment!.Status);
    }

    // ── Rail-neutral, retryable terminal charge + monobank Tap-to-Phone start (#6407) ──────────

    private static PaymentProviderConnection ConnectedMonobankTerminal() =>
        PaymentProviderConnection.Connect(ConnectionOwner.Studio(Tenant), PaymentProvider.MonobankTerminal,
            new ProviderCredential("cipher"), null, Guid.NewGuid(), DateTimeOffset.UtcNow);

    private static FlowOS.Modules.Payments.Infrastructure.Monobank.MonobankTerminalDeeplinkBuilder Deeplinks(string? integratorId = "integrator-6407") =>
        new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["MonobankTerminal:IntegratorId"] = integratorId,
        }).Build());

    private static readonly string T2PCredential = MonobankTerminalCredential.Create("uXtoken", "MT012345").Encode();

    private static ConfirmTerminalChargeHandler ConfirmHandler(
        IPaymentRepository payments, IPaymentProviderConnectionRepository connections, IMonobankTerminalApiClient monobank) =>
        new(payments, new FakeOrderRepository(), new FixedCredentialResolver(T2PCredential), monobank,
            new MarkPosChargeCompletedHandler(payments, new FakeOrderRepository(), connections), new MarkPosChargeFailedHandler(payments));

    private static StartMonobankTerminalChargeHandler StartHandler(
        IPaymentRepository payments, IPaymentProviderConnectionRepository connections, string? integratorId = "integrator-6407",
        IMonobankTerminalApiClient? monobank = null, OrderProvisioner? orders = null, TimeProvider? clock = null)
    {
        orders ??= Fakes.Orders();
        return new(new InitiatePosChargeHandler(payments, orders, connections), connections,
            new FixedCredentialResolver(T2PCredential), Deeplinks(integratorId),
            payments, orders, ConfirmHandler(payments, connections, monobank ?? new ScriptedTerminalStatus()), clock);
    }

    // Opens one T2P attempt and returns its id, through the real initiate path.
    private static async Task<PaymentId> OpenT2PAttemptAsync(
        IPaymentRepository payments, IPaymentProviderConnectionRepository connections, string orderId, OrderProvisioner? orders = null) =>
        await new InitiatePosChargeHandler(payments, orders ?? Fakes.Orders(), connections).HandleAsync(new InitiatePosChargeCommand(
            Tenant, ConnectionOwner.Studio(Tenant), Client, orderId, 85000, "Mat", Token: null, Provider: PaymentProvider.MonobankTerminal), CancellationToken.None);

    private static StartMonobankTerminalChargeCommand StartCommand(string orderId) =>
        new(Tenant, ConnectionOwner.Studio(Tenant), Client, orderId, 85000, "Хатха йога", "https://app.test/payments/mono-terminal/callback", "https://app.test/terminal/return");

    // An online provider has no desk handoff; the POS vocabulary must refuse it rather than open a charge
    // nothing would ever confirm.
    [Fact]
    public async Task InitiatePosCharge_OnlineProvider_Refuses()
    {
        var handler = new InitiatePosChargeHandler(new FakePaymentRepository(), Fakes.Orders(), new FakeProviderConnectionRepository(ConnectedTerminal()));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new InitiatePosChargeCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-online", 85000, "Mat", PosToken, Provider: PaymentProvider.Monobank), CancellationToken.None));
        Assert.Equal("payment.provider_not_supported", ex.Message);
    }

    // PrivatBank's handle is token.php's JWT — FlowOS cannot invent it, so only a minted-handle rail may omit it.
    [Fact]
    public async Task InitiatePosCharge_PrivatBankWithoutToken_Throws()
    {
        var handler = new InitiatePosChargeHandler(new FakePaymentRepository(), Fakes.Orders(), new FakeProviderConnectionRepository(ConnectedTerminal()));

        await Assert.ThrowsAsync<ArgumentException>(() => handler.HandleAsync(
            new InitiatePosChargeCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-notoken", 85000, "Mat", Token: null), CancellationToken.None));
    }

    // #6407 — the retry gap: a declined card used to leave the order unpayable at the desk for good, because ANY
    // prior row refused. The next attempt is now a new row under a retry reference of the same subject.
    [Fact]
    public async Task InitiatePosCharge_AfterAFailedAttempt_OpensANewAttempt()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedTerminal());
        var handler = new InitiatePosChargeHandler(payments, Fakes.Orders(), connections);
        var first = await handler.HandleAsync(new InitiatePosChargeCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-retry-pos", 85000, "Mat", PosToken), CancellationToken.None);
        await new MarkPosChargeFailedHandler(payments).HandleAsync(new MarkPosChargeFailedCommand(Tenant, first, "terminal.declined"), CancellationToken.None);

        var second = await handler.HandleAsync(new InitiatePosChargeCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-retry-pos", 85000, "Mat", new PosOperationToken("jwt-2")), CancellationToken.None);

        Assert.NotEqual(first, second);
        var retry = await payments.FindAsync(second, Tenant, CancellationToken.None);
        Assert.Equal(PaymentStatus.Pending, retry!.Status);
        Assert.Equal("order-retry-pos:retry:2", retry.ProviderOrderRef);
        Assert.True(LiqPayAttemptReference.BelongsTo(retry.ProviderOrderRef, "order-retry-pos"));
        Assert.Equal("order-retry-pos", LiqPayAttemptReference.SubjectRefOf(retry.ProviderOrderRef));
    }

    // #6407 review — the double-tap guard for a RETRY: two concurrent "charge again" taps see the same recorded
    // attempts, so they must derive the same reference for uq_payments_tenant_order_id to refuse the second. A
    // random suffix (NewRetryRef) would let both insert and open two live charges on one order.
    [Fact]
    public void NumberedRetryRef_IsDerivedFromTheRecordedAttempts_NotRandom()
    {
        Assert.Equal(
            LiqPayAttemptReference.NumberedRetryRef("order-x", priorAttempts: 1),
            LiqPayAttemptReference.NumberedRetryRef("order-x", priorAttempts: 1));
        Assert.NotEqual(
            LiqPayAttemptReference.NumberedRetryRef("order-x", priorAttempts: 1),
            LiqPayAttemptReference.NumberedRetryRef("order-x", priorAttempts: 2));
    }

    // Control for the test above: a settled order still refuses — through the ledger, not the old row check.
    [Fact]
    public async Task InitiatePosCharge_AfterACompletedAttempt_RefusesAsSettled()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedTerminal());
        var handler = new InitiatePosChargeHandler(payments, Fakes.Orders(), connections);
        var first = await handler.HandleAsync(new InitiatePosChargeCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-paid-pos", 85000, "Mat", PosToken), CancellationToken.None);
        await new MarkPosChargeCompletedHandler(payments, new FakeOrderRepository(), connections).HandleAsync(new MarkPosChargeCompletedCommand(Tenant, first, "bank-ref"), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new InitiatePosChargeCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-paid-pos", 85000, "Mat", new PosOperationToken("jwt-3")), CancellationToken.None));
        Assert.Equal(DomainErrorCodes.Payment.OrderAlreadySettled, ex.Message);
    }

    // A monobank Tap-to-Phone attempt carries no provider token: FlowOS mints the handle, and it is the PaymentId
    // — the deeplink id monobank's status read will be asked about (#6408).
    [Fact]
    public async Task InitiatePosCharge_MonobankTerminal_MintsTheHandleFromThePaymentId()
    {
        var payments = new FakePaymentRepository();
        var handler = new InitiatePosChargeHandler(payments, Fakes.Orders(), new FakeProviderConnectionRepository(ConnectedMonobankTerminal()));

        var id = await handler.HandleAsync(new InitiatePosChargeCommand(
            Tenant, ConnectionOwner.Studio(Tenant), Client, "order-mono", 85000, "Mat", Token: null, Provider: PaymentProvider.MonobankTerminal), CancellationToken.None);

        var payment = await payments.FindAsync(id, Tenant, CancellationToken.None);
        Assert.Equal(PaymentProvider.MonobankTerminal, payment!.Provider);
        Assert.Equal(id.Value.ToString("D"), payment.PosOperationToken!.Value.Value);
    }

    // The monobank terminal's connection must not be satisfied by PrivatBank's (and vice versa).
    [Fact]
    public async Task InitiatePosCharge_MonobankTerminal_WithOnlyPrivatBankConnected_Refuses()
    {
        var handler = new InitiatePosChargeHandler(new FakePaymentRepository(), Fakes.Orders(), new FakeProviderConnectionRepository(ConnectedTerminal()));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(new InitiatePosChargeCommand(
            Tenant, ConnectionOwner.Studio(Tenant), Client, "order-mono-nc", 85000, "Mat", Token: null, Provider: PaymentProvider.MonobankTerminal), CancellationToken.None));
        Assert.Equal("payment.pos_provider_not_connected", ex.Message);
    }

    // #6407 — the stamp lands on the terminal that took the money. Both terminals are connected; only
    // monobank's may be verified by a monobank charge.
    [Fact]
    public async Task MarkPosChargeCompleted_MonobankTerminal_StampsItsOwnConnection_NotPrivatBanks()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedTerminal(), ConnectedMonobankTerminal());
        var id = await new InitiatePosChargeHandler(payments, Fakes.Orders(), connections).HandleAsync(new InitiatePosChargeCommand(
            Tenant, ConnectionOwner.Studio(Tenant), Client, "order-mono-v", 85000, "Mat", Token: null, Provider: PaymentProvider.MonobankTerminal), CancellationToken.None);

        await new MarkPosChargeCompletedHandler(payments, new FakeOrderRepository(), connections)
            .HandleAsync(new MarkPosChargeCompletedCommand(Tenant, id, "21255300123"), CancellationToken.None);

        var monobank = await connections.FindAsync(ConnectionOwner.Studio(Tenant), PaymentProvider.MonobankTerminal, CancellationToken.None);
        var privat = await connections.FindAsync(ConnectionOwner.Studio(Tenant), PaymentProvider.PrivatBankTerminal, CancellationToken.None);
        Assert.NotNull(monobank!.LastVerifiedAt);
        Assert.Null(privat!.LastVerifiedAt);
    }

    [Fact]
    public async Task StartMonobankTerminalCharge_ReturnsTheDeeplinkForThisAttempt()
    {
        var payments = new FakePaymentRepository();
        var result = await StartHandler(payments, new FakeProviderConnectionRepository(ConnectedMonobankTerminal()))
            .HandleAsync(StartCommand("order-start"), CancellationToken.None);

        var id = result.PaymentId.Value.ToString("D");
        var query = System.Web.HttpUtility.ParseQueryString(new Uri(result.DeeplinkUrl).Query);
        Assert.StartsWith("https://terminal.mono.bank/payment/start?", result.DeeplinkUrl, StringComparison.Ordinal);
        Assert.Equal(id, query["id"]);
        Assert.Equal("integrator-6407", query["integratorId"]);
        Assert.Equal("MT012345", query["terminal"]);
        Assert.Equal("85000", query["amount"]);
        Assert.Equal("Хатха йога", query["purpose"]);
        Assert.Equal($"https://app.test/payments/mono-terminal/callback/{Tenant.Value:D}/{id}", query["callbackSuccess"]);
        Assert.Equal(query["callbackSuccess"], query["callbackFail"]);
        Assert.Equal($"https://app.test/terminal/return/{id}", query["deeplinkCallback"]);
        Assert.Equal(PaymentStatus.Pending, (await payments.FindAsync(result.PaymentId, Tenant, CancellationToken.None))!.Status);
    }

    // A link that was opened and not paid cannot be reused — every retry needs a NEW deeplink id.
    [Fact]
    public async Task StartMonobankTerminalCharge_RetryAfterAFailure_UsesANewDeeplinkId()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        var first = await StartHandler(payments, connections).HandleAsync(StartCommand("order-start-retry"), CancellationToken.None);
        await new MarkPosChargeFailedHandler(payments).HandleAsync(new MarkPosChargeFailedCommand(Tenant, first.PaymentId, "801-55"), CancellationToken.None);

        var second = await StartHandler(payments, connections).HandleAsync(StartCommand("order-start-retry"), CancellationToken.None);

        Assert.NotEqual(first.PaymentId, second.PaymentId);
        Assert.Contains($"id={second.PaymentId.Value:D}", second.DeeplinkUrl, StringComparison.Ordinal);
    }

    // #6407 review — a studio that never connected the monobank terminal is told exactly that, before the
    // credential is resolved (which would otherwise answer with a generic or credential-format refusal).
    [Fact]
    public async Task StartMonobankTerminalCharge_NotConnected_SaysSo_AndWritesNothing()
    {
        var payments = new FakePaymentRepository();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => StartHandler(
            payments, new FakeProviderConnectionRepository(ConnectedTerminal()))
            .HandleAsync(StartCommand("order-start-nc"), CancellationToken.None));

        Assert.Equal("payment.pos_provider_not_connected", ex.Message);
        Assert.Null(await payments.FindByProviderOrderRefAsync(Tenant, "order-start-nc", CancellationToken.None));
    }

    // Without the platform's integrator id no link can be built — refuse BEFORE writing, or the stranded Pending
    // row would block the next attempt for a charge that never began.
    [Fact]
    public async Task StartMonobankTerminalCharge_NoIntegratorId_RefusesAndWritesNothing()
    {
        var payments = new FakePaymentRepository();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => StartHandler(
            payments, new FakeProviderConnectionRepository(ConnectedMonobankTerminal()), integratorId: null)
            .HandleAsync(StartCommand("order-start-nocfg"), CancellationToken.None));

        Assert.Equal(DomainErrorCodes.Payment.TerminalIntegratorNotConfigured, ex.Message);
        Assert.Null(await payments.FindByProviderOrderRefAsync(Tenant, "order-start-nocfg", CancellationToken.None));
    }

    // ── Settle-by-status: INV-PAY-023 (#6408) ─────────────────────────────

    private static MonobankTerminalStatusAnswer Found(string status, long? amount = 85000, string? txn = "21255300123",
        string? internalId = "cddd581a-5e7c-41bb-b855-b620987de280", string? responseCode = null, string? errorMessage = null, string? ccy = "UAH") =>
        new(MonobankTerminalStatusKind.Found, status, amount, ccy, txn, internalId, responseCode, errorMessage, "MT012345");

    [Fact]
    public async Task ConfirmTerminalCharge_Success_SettlesOnTheBanksReference_AndStampsTheMonobankConnection()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        var id = await OpenT2PAttemptAsync(payments, connections, "order-t2p-ok");
        var monobank = new ScriptedTerminalStatus(Found("success"));

        var outcome = await ConfirmHandler(payments, connections, monobank).HandleAsync(new ConfirmTerminalChargeCommand(Tenant, id), CancellationToken.None);

        Assert.Equal(TerminalChargeOutcome.Completed, outcome);
        var payment = await payments.FindAsync(id, Tenant, CancellationToken.None);
        Assert.Equal(PaymentStatus.Completed, payment!.Status);
        Assert.Equal("21255300123", payment.CallbackData);
        // Asked about THIS payment's own id, with THIS studio's token.
        Assert.Equal((id.Value.ToString("D"), "uXtoken"), monobank.Calls.Single());
        Assert.NotNull((await connections.FindAsync(ConnectionOwner.Studio(Tenant), PaymentProvider.MonobankTerminal, CancellationToken.None))!.LastVerifiedAt);
    }

    // #8692 (AUD-PAYM-001) — the callback route takes any payment id of the tenant, and a Tap-to-Phone refund
    // attempt carries a handle and the same provider as the charge it reverses. It is not a charge: the bank is
    // not asked, and nothing is settled as money received.
    [Fact]
    public async Task ConfirmTerminalCharge_OnARefundAttempt_IsNotApplicable_AndLeavesBothRowsAlone()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        var chargeId = await OpenT2PAttemptAsync(payments, connections, "order-t2p-refund-confirm");
        var charge = (await payments.FindAsync(chargeId, Tenant, CancellationToken.None))!;
        var settledAt = new DateTimeOffset(2026, 10, 26, 9, 0, 0, TimeSpan.Zero);
        charge.MarkPosChargeCompleted("21255300123", settledAt);
        charge.MarkRefundOwed(RefundOwedReason.BookingCancelled, settledAt);
        var attempt = Payment.CreateRefundAttempt(Tenant, charge.OrderId, charge, 85000, $"{charge.ProviderOrderRef}:refund:a", "host_settled", settledAt);
        attempt.InitiatePosRefund(new PosOperationToken("mono-terminal-refund-id"), settledAt);
        await payments.AddAsync(attempt, CancellationToken.None);
        var monobank = new ScriptedTerminalStatus(Found("success"));

        var outcome = await ConfirmHandler(payments, connections, monobank).HandleAsync(new ConfirmTerminalChargeCommand(Tenant, attempt.Id), CancellationToken.None);

        Assert.Equal(TerminalChargeOutcome.NotApplicable, outcome);
        Assert.Empty(monobank.Calls);
        Assert.Equal(PaymentStatus.Pending, attempt.Status);
        Assert.Empty(attempt.DomainEvents.OfType<PosChargeCompleted>());
        Assert.Equal(PaymentStatus.RefundOwed, charge.Status);
    }

    // rrn/approvalCode/transactionId may still be missing on the first success read; monobank's internal id is enough.
    [Fact]
    public async Task ConfirmTerminalCharge_SuccessWithoutTransactionId_FallsBackToTheInternalId()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        var id = await OpenT2PAttemptAsync(payments, connections, "order-t2p-int");

        await ConfirmHandler(payments, connections, new ScriptedTerminalStatus(Found("success", txn: null)))
            .HandleAsync(new ConfirmTerminalChargeCommand(Tenant, id), CancellationToken.None);

        Assert.Equal("cddd581a-5e7c-41bb-b855-b620987de280", (await payments.FindAsync(id, Tenant, CancellationToken.None))!.CallbackData);
    }

    [Fact]
    public async Task ConfirmTerminalCharge_SuccessWithNoReferenceAtAll_IsInconclusive_AndChangesNothing()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        var id = await OpenT2PAttemptAsync(payments, connections, "order-t2p-noref");

        var outcome = await ConfirmHandler(payments, connections, new ScriptedTerminalStatus(Found("success", txn: null, internalId: null)))
            .HandleAsync(new ConfirmTerminalChargeCommand(Tenant, id), CancellationToken.None);

        Assert.Equal(TerminalChargeOutcome.Inconclusive, outcome);
        Assert.Equal(PaymentStatus.Pending, (await payments.FindAsync(id, Tenant, CancellationToken.None))!.Status);
    }

    // The money is real, so it settles — and the discrepancy is flagged in the same commit (#5889).
    [Fact]
    public async Task ConfirmTerminalCharge_AmountMismatch_SettlesAndFlagsRefundOwed()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        var id = await OpenT2PAttemptAsync(payments, connections, "order-t2p-amt");

        await ConfirmHandler(payments, connections, new ScriptedTerminalStatus(Found("success", amount: 90000)))
            .HandleAsync(new ConfirmTerminalChargeCommand(Tenant, id), CancellationToken.None);

        var payment = await payments.FindAsync(id, Tenant, CancellationToken.None);
        Assert.Equal(PaymentStatus.RefundOwed, payment!.Status);
        Assert.Equal(RefundOwedReason.AmountMismatch, payment.RefundReason);
    }

    [Theory]
    [InlineData("rejected", null, "801-55:Невірний пін-код", "801-55")]
    [InlineData("rejected", "05", "801-55:Невірний пін-код", "05")]
    [InlineData("payment_not_completed", null, null, "monobank.payment_not_completed")]
    public async Task ConfirmTerminalCharge_DeclineOrUnfinished_FailsWithACodeOnly(
        string status, string? responseCode, string? errorMessage, string expectedCode)
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        var id = await OpenT2PAttemptAsync(payments, connections, $"order-t2p-{status}-{responseCode}");

        var outcome = await ConfirmHandler(payments, connections,
                new ScriptedTerminalStatus(Found(status, txn: null, internalId: null, responseCode: responseCode, errorMessage: errorMessage)))
            .HandleAsync(new ConfirmTerminalChargeCommand(Tenant, id), CancellationToken.None);

        Assert.Equal(TerminalChargeOutcome.Failed, outcome);
        var payment = await payments.FindAsync(id, Tenant, CancellationToken.None);
        Assert.Equal(PaymentStatus.Failed, payment!.Status);
        Assert.Equal(expectedCode, payment.FailureCode);
    }

    // #10905 (audit H5) — a refused terminal charge was never asked again: AlreadyResolved, no event, no log, no item. A bank that later reports the same operation paid
    // moved real money, so once the refusal's grace has lapsed the charge lands RefundOwed (not Completed over its refusal), exactly as a Monobank success after a failure does.
    [Fact]
    public async Task ConfirmTerminalCharge_BankReportsPaidAfterARefusal_LandsRefundOwed()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        var id = await OpenT2PAttemptAsync(payments, connections, "order-t2p-paid-after-refusal");
        await ConfirmHandler(payments, connections, new ScriptedTerminalStatus(Found("rejected", txn: null, internalId: null, responseCode: "05")))
            .HandleAsync(new ConfirmTerminalChargeCommand(Tenant, id), CancellationToken.None);
        var refused = (await payments.FindAsync(id, Tenant, CancellationToken.None))!;
        Assert.Equal(PaymentStatus.Failed, refused.Status);
        refused.LapseAfterFailure(new DateTimeOffset(2026, 11, 23, 12, 0, 0, TimeSpan.Zero));

        var outcome = await ConfirmHandler(payments, connections, new ScriptedTerminalStatus(Found("success")))
            .HandleAsync(new ConfirmTerminalChargeCommand(Tenant, id), CancellationToken.None);

        Assert.Equal(TerminalChargeOutcome.Completed, outcome);
        var payment = await payments.FindAsync(id, Tenant, CancellationToken.None);
        Assert.Equal(PaymentStatus.RefundOwed, payment!.Status);
        Assert.Equal(RefundOwedReason.LateSettlementAfterFailure, payment.RefundReason);
        Assert.Equal("21255300123", payment.CallbackData);
    }

    // #11263 — inside the grace window nothing the refusal implied has been undone, so the bank's success completes the charge, as a Monobank success inside the grace does (#10908).
    [Fact]
    public async Task ConfirmTerminalCharge_BankReportsPaidInsideTheGrace_Completes()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        var id = await OpenT2PAttemptAsync(payments, connections, "order-t2p-paid-inside-grace");
        await ConfirmHandler(payments, connections, new ScriptedTerminalStatus(Found("rejected", txn: null, internalId: null, responseCode: "05")))
            .HandleAsync(new ConfirmTerminalChargeCommand(Tenant, id), CancellationToken.None);

        var outcome = await ConfirmHandler(payments, connections, new ScriptedTerminalStatus(Found("success")))
            .HandleAsync(new ConfirmTerminalChargeCommand(Tenant, id), CancellationToken.None);

        Assert.Equal(TerminalChargeOutcome.Completed, outcome);
        var payment = await payments.FindAsync(id, Tenant, CancellationToken.None);
        Assert.Equal(PaymentStatus.Completed, payment!.Status);
        Assert.Null(payment.RefundReason);
        Assert.Equal("21255300123", payment.CallbackData);
    }

    [Fact]
    public async Task ConfirmTerminalCharge_BankStillSaysRefused_LeavesTheFailedRowAndItsCodeAlone()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        var id = await OpenT2PAttemptAsync(payments, connections, "order-t2p-refused-twice");
        var refused = Found("rejected", txn: null, internalId: null, responseCode: "05");
        await ConfirmHandler(payments, connections, new ScriptedTerminalStatus(refused))
            .HandleAsync(new ConfirmTerminalChargeCommand(Tenant, id), CancellationToken.None);

        var outcome = await ConfirmHandler(payments, connections, new ScriptedTerminalStatus(Found("rejected", txn: null, internalId: null, responseCode: "99")))
            .HandleAsync(new ConfirmTerminalChargeCommand(Tenant, id), CancellationToken.None);

        Assert.Equal(TerminalChargeOutcome.AlreadyResolved, outcome);
        var payment = await payments.FindAsync(id, Tenant, CancellationToken.None);
        Assert.Equal(PaymentStatus.Failed, payment!.Status);
        Assert.Equal("05", payment.FailureCode);
    }

    // INV-PAY-023's point: a forged "success" POST only makes FlowOS ask the bank. The bank says pending (or has
    // never heard of it, or cannot be read, or says something undocumented) — and nothing moves.
    [Theory]
    [InlineData("pending", TerminalChargeOutcome.Pending)]
    [InlineData("notfound", TerminalChargeOutcome.NotFound)]
    [InlineData("inconclusive", TerminalChargeOutcome.Inconclusive)]
    [InlineData("processing_somehow", TerminalChargeOutcome.Inconclusive)]
    public async Task ConfirmTerminalCharge_WhatTheBankDidNotConfirm_ChangesNothing(string answer, TerminalChargeOutcome expected)
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        var id = await OpenT2PAttemptAsync(payments, connections, $"order-t2p-{answer}");
        var scripted = answer switch
        {
            "notfound" => MonobankTerminalStatusAnswer.NotFound,
            "inconclusive" => null,
            _ => Found(answer),
        };

        var outcome = await ConfirmHandler(payments, connections, new ScriptedTerminalStatus(scripted))
            .HandleAsync(new ConfirmTerminalChargeCommand(Tenant, id), CancellationToken.None);

        Assert.Equal(expected, outcome);
        Assert.Equal(PaymentStatus.Pending, (await payments.FindAsync(id, Tenant, CancellationToken.None))!.Status);
    }

    // INV-PAY-013: the callback URL names a tenant; another tenant's id with this payment finds nothing, and the bank
    // is never asked.
    [Fact]
    public async Task ConfirmTerminalCharge_AnotherTenantsId_IsNotApplicable_AndAsksNobody()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        var id = await OpenT2PAttemptAsync(payments, connections, "order-t2p-xt");
        var monobank = new ScriptedTerminalStatus(Found("success"));

        var outcome = await ConfirmHandler(payments, connections, monobank)
            .HandleAsync(new ConfirmTerminalChargeCommand(TenantId.New(), id), CancellationToken.None);

        Assert.Equal(TerminalChargeOutcome.NotApplicable, outcome);
        Assert.Empty(monobank.Calls);
        Assert.Equal(PaymentStatus.Pending, (await payments.FindAsync(id, Tenant, CancellationToken.None))!.Status);
    }

    // A PrivatBank POS row is settled by check.php, never by monobank's status read.
    [Fact]
    public async Task ConfirmTerminalCharge_PrivatBankPayment_IsNotApplicable()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedTerminal());
        var id = await new InitiatePosChargeHandler(payments, Fakes.Orders(), connections)
            .HandleAsync(new InitiatePosChargeCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-privat-c", 85000, "Mat", PosToken), CancellationToken.None);
        var monobank = new ScriptedTerminalStatus(Found("success"));

        Assert.Equal(TerminalChargeOutcome.NotApplicable,
            await ConfirmHandler(payments, connections, monobank).HandleAsync(new ConfirmTerminalChargeCommand(Tenant, id), CancellationToken.None));
        Assert.Empty(monobank.Calls);
    }

    // An expiry is a presumption; a success monobank confirms afterwards still lands (INV-PAY-016).
    [Fact]
    public async Task ConfirmTerminalCharge_LateSuccessOnAnExpiredAttempt_StillSettles()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        var id = await OpenT2PAttemptAsync(payments, connections, "order-t2p-late");
        (await payments.FindAsync(id, Tenant, CancellationToken.None))!.Expire(DateTimeOffset.UtcNow);

        var outcome = await ConfirmHandler(payments, connections, new ScriptedTerminalStatus(Found("success")))
            .HandleAsync(new ConfirmTerminalChargeCommand(Tenant, id), CancellationToken.None);

        Assert.Equal(TerminalChargeOutcome.Completed, outcome);
        Assert.Equal(PaymentStatus.Completed, (await payments.FindAsync(id, Tenant, CancellationToken.None))!.Status);
    }

    // ── The lost-callback sweep (#6409) ───────────────

    private static readonly TimeSpan SweepGrace = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan SweepNotFoundExpiry = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan SweepRecentHorizon = TimeSpan.FromHours(1);
    private static readonly TimeSpan SweepMaxAge = TimeSpan.FromHours(24);

    private static ReconcileTerminalChargesHandler SweepHandler(
        IPaymentRepository payments, IPaymentProviderConnectionRepository connections, IMonobankTerminalApiClient monobank) =>
        new(payments, ConfirmHandler(payments, connections, monobank), NullLogger<ReconcileTerminalChargesHandler>.Instance);

    // "now" as seen by the sweep, this far after the attempt was opened.
    private static ReconcileTerminalChargesCommand SweepAt(TimeSpan after) =>
        new(DateTimeOffset.UtcNow + after, SweepGrace, SweepNotFoundExpiry, SweepRecentHorizon, SweepMaxAge);

    [Fact]
    public async Task ReconcileTerminalCharges_LostCallback_SettlesOnTheStatusRead()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        var id = await OpenT2PAttemptAsync(payments, connections, "order-sweep-ok");
        var monobank = new ScriptedTerminalStatus(Found("success"));

        var result = await SweepHandler(payments, connections, monobank).HandleAsync(SweepAt(TimeSpan.FromMinutes(3)), CancellationToken.None);

        Assert.Equal(new TerminalChargesReconciled(1, 0), result);
        Assert.Equal(PaymentStatus.Completed, (await payments.FindAsync(id, Tenant, CancellationToken.None))!.Status);
        Assert.Equal((id.Value.ToString("D"), "uXtoken"), monobank.Calls.Single());
    }

    [Fact]
    public async Task ReconcileTerminalCharges_LostDeclineCallback_Fails()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        var id = await OpenT2PAttemptAsync(payments, connections, "order-sweep-rejected");

        var result = await SweepHandler(payments, connections, new ScriptedTerminalStatus(Found("rejected", responseCode: "05")))
            .HandleAsync(SweepAt(TimeSpan.FromMinutes(3)), CancellationToken.None);

        // #10937 L5 — a decline is resolved but settles nothing: it is counted as failed, not as settled.
        Assert.Equal(new TerminalChargesReconciled(0, 0, 1), result);
        Assert.Equal(PaymentStatus.Failed, (await payments.FindAsync(id, Tenant, CancellationToken.None))!.Status);
    }

    // The operator may still be tapping: an attempt inside the grace window is not asked about at all.
    [Fact]
    public async Task ReconcileTerminalCharges_YoungAttempt_IsNotAsked()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        await OpenT2PAttemptAsync(payments, connections, "order-sweep-young");
        var monobank = new ScriptedTerminalStatus(Found("success"));

        await SweepHandler(payments, connections, monobank).HandleAsync(SweepAt(TimeSpan.FromMinutes(1)), CancellationToken.None);

        Assert.Empty(monobank.Calls);
    }

    // A 404 that persists past the window: the link was never opened in the terminal app — presumed never started.
    [Fact]
    public async Task ReconcileTerminalCharges_PersistentNotFound_PastTheWindow_Expires()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        var id = await OpenT2PAttemptAsync(payments, connections, "order-sweep-404");

        var result = await SweepHandler(payments, connections, new ScriptedTerminalStatus(MonobankTerminalStatusAnswer.NotFound))
            .HandleAsync(SweepAt(SweepNotFoundExpiry + TimeSpan.FromMinutes(1)), CancellationToken.None);

        Assert.Equal(new TerminalChargesReconciled(0, 1), result);
        Assert.Equal(PaymentStatus.Expired, (await payments.FindAsync(id, Tenant, CancellationToken.None))!.Status);
    }

    // Inside the window a 404 decides nothing (the phone may sync late); and a `pending` is never expired here — the
    // bank says the operation exists. An unreadable answer is not a 404 either.
    [Theory]
    [InlineData("notfound", 10)]
    [InlineData("pending", 31)]
    [InlineData("inconclusive", 31)]
    public async Task ReconcileTerminalCharges_WhatIsNotAPersistentNotFound_StaysPending(string answer, int minutesAfter)
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        var id = await OpenT2PAttemptAsync(payments, connections, $"order-sweep-stay-{answer}");
        var scripted = answer switch
        {
            "notfound" => MonobankTerminalStatusAnswer.NotFound,
            "inconclusive" => null,
            _ => Found(answer),
        };

        var result = await SweepHandler(payments, connections, new ScriptedTerminalStatus(scripted))
            .HandleAsync(SweepAt(TimeSpan.FromMinutes(minutesAfter)), CancellationToken.None);

        Assert.Equal(new TerminalChargesReconciled(0, 0), result);
        Assert.Equal(PaymentStatus.Pending, (await payments.FindAsync(id, Tenant, CancellationToken.None))!.Status);
    }

    // The expiry is a presumption (INV-PAY-016): a success monobank reports afterwards still settles the row — and
    // if the order was meanwhile paid by a new attempt, both rows stand, so the order reads over-settled instead of
    // the second payment being hidden.
    [Fact]
    public async Task ReconcileTerminalCharges_ExpiredAttempt_LateSuccessAfterANewAttemptPaid_BothSettle()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        var orders = Fakes.Orders();
        var first = await OpenT2PAttemptAsync(payments, connections, "order-sweep-late", orders);
        await SweepHandler(payments, connections, new ScriptedTerminalStatus(MonobankTerminalStatusAnswer.NotFound))
            .HandleAsync(SweepAt(SweepNotFoundExpiry + TimeSpan.FromMinutes(1)), CancellationToken.None);
        var second = await OpenT2PAttemptAsync(payments, connections, "order-sweep-late", orders);
        var success = new ScriptedTerminalStatus(Found("success"));
        await ConfirmHandler(payments, connections, success).HandleAsync(new ConfirmTerminalChargeCommand(Tenant, second), CancellationToken.None);

        var outcome = await ConfirmHandler(payments, connections, success)
            .HandleAsync(new ConfirmTerminalChargeCommand(Tenant, first), CancellationToken.None);

        Assert.Equal(TerminalChargeOutcome.Completed, outcome);
        Assert.Equal(PaymentStatus.Completed, (await payments.FindAsync(first, Tenant, CancellationToken.None))!.Status);
        Assert.Equal(PaymentStatus.Completed, (await payments.FindAsync(second, Tenant, CancellationToken.None))!.Status);
    }

    // The review finding this split exists for: rows monobank keeps calling `pending` are left Pending and sit at the
    // head of an oldest-first batch for a day. A full batch of them must not keep a fresh lost callback from being asked.
    [Fact]
    public async Task ReconcileTerminalCharges_AFullBatchOfUnresolvedOldRows_DoesNotStarveAFreshLostCallback()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        var now = DateTimeOffset.UtcNow;
        const int batch = 3;
        for (var i = 0; i < batch + 1; i++)
        {
            var old = await OpenT2PAttemptAsync(payments, connections, $"order-sweep-stale-{i}");
            Backdate((await payments.FindAsync(old, Tenant, CancellationToken.None))!, now - TimeSpan.FromHours(3) + TimeSpan.FromMinutes(i));
        }
        var fresh = await OpenT2PAttemptAsync(payments, connections, "order-sweep-fresh");
        Backdate((await payments.FindAsync(fresh, Tenant, CancellationToken.None))!, now - TimeSpan.FromMinutes(5));
        var monobank = new PerPaymentTerminalStatus(fresh.Value.ToString("D"), Found("success"), Found("pending"));

        await SweepHandler(payments, connections, monobank).HandleAsync(
            new ReconcileTerminalChargesCommand(now, SweepGrace, SweepNotFoundExpiry, SweepRecentHorizon, SweepMaxAge, batch),
            CancellationToken.None);

        Assert.Equal(PaymentStatus.Completed, (await payments.FindAsync(fresh, Tenant, CancellationToken.None))!.Status);
    }

    // Payment.Create stamps CreatedAt from the wall clock and nothing may overwrite it; a sweep over rows of different
    // ages needs them to have different ages.
    private static void Backdate(Payment payment, DateTimeOffset createdAt) =>
        typeof(Payment).GetProperty(nameof(Payment.CreatedAt))!.SetValue(payment, createdAt);

    [Fact]
    public void ReconcileTerminalChargesCommand_InvertedWindow_Refuses()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ReconcileTerminalChargesCommand(DateTimeOffset.UtcNow, SweepNotFoundExpiry, SweepGrace, SweepRecentHorizon, SweepMaxAge));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ReconcileTerminalChargesCommand(DateTimeOffset.UtcNow, SweepGrace, SweepRecentHorizon, SweepNotFoundExpiry, SweepMaxAge));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ReconcileTerminalChargesCommand(DateTimeOffset.UtcNow, SweepGrace, SweepNotFoundExpiry, SweepMaxAge, SweepRecentHorizon));
    }

    // ── The live-attempt pre-step on a new T2P link (#6408) ───────────────

    [Fact]
    public async Task StartMonobankTerminalCharge_LiveAttemptStillPending_AndYoung_Refuses()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        var orders = Fakes.Orders();
        await StartHandler(payments, connections, orders: orders).HandleAsync(StartCommand("order-live-young"), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => StartHandler(
                payments, connections, monobank: new ScriptedTerminalStatus(Found("pending")), orders: orders)
            .HandleAsync(StartCommand("order-live-young"), CancellationToken.None));

        Assert.Equal(DomainErrorCodes.Payment.TerminalChargeInProgress, ex.Message);
    }

    // A used link cannot be reused: past the retry window, a conclusively-unfinished attempt is expired and a new
    // one opened — the old one is no longer Pending, the new one is.
    [Theory]
    [InlineData("pending")]
    [InlineData("notfound")]
    public async Task StartMonobankTerminalCharge_LiveAttemptConclusivelyUnfinished_AndOld_IsReplaced(string answer)
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        var orders = Fakes.Orders();
        var first = await StartHandler(payments, connections, orders: orders).HandleAsync(StartCommand($"order-live-old-{answer}"), CancellationToken.None);
        var later = new ShiftedClock(StartMonobankTerminalChargeHandler.RetryWindow + TimeSpan.FromSeconds(1));
        var scripted = answer == "notfound" ? MonobankTerminalStatusAnswer.NotFound : Found("pending");

        var second = await StartHandler(payments, connections, monobank: new ScriptedTerminalStatus(scripted), orders: orders, clock: later)
            .HandleAsync(StartCommand($"order-live-old-{answer}"), CancellationToken.None);

        Assert.NotEqual(first.PaymentId, second.PaymentId);
        Assert.Equal(PaymentStatus.Expired, (await payments.FindAsync(first.PaymentId, Tenant, CancellationToken.None))!.Status);
        Assert.Equal(PaymentStatus.Pending, (await payments.FindAsync(second.PaymentId, Tenant, CancellationToken.None))!.Status);
    }

    // A replaceable attempt is expired only once the new one is certain to be written: a start the order then
    // refuses (here an over-charge) leaves it Pending, not expired-in-memory for whatever commits next on the scope.
    [Fact]
    public async Task StartMonobankTerminalCharge_ReplaceableAttempt_ButTheOrderRefuses_StaysPending()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        var orders = Fakes.Orders();
        var first = await StartHandler(payments, connections, orders: orders).HandleAsync(StartCommand("order-live-refused"), CancellationToken.None);
        var later = new ShiftedClock(StartMonobankTerminalChargeHandler.RetryWindow + TimeSpan.FromSeconds(1));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => StartHandler(
                payments, connections, monobank: new ScriptedTerminalStatus(Found("pending")), orders: orders, clock: later)
            .HandleAsync(StartCommand("order-live-refused") with { AmountKopecks = 85001 }, CancellationToken.None));

        Assert.Equal(DomainErrorCodes.Payment.AmountExceedsOutstanding, ex.Message);
        Assert.Equal(PaymentStatus.Pending, (await payments.FindAsync(first.PaymentId, Tenant, CancellationToken.None))!.Status);
    }

    // An inconclusive read (rate limit, outage) never expires anything, however old — that payment may have just
    // succeeded.
    [Fact]
    public async Task StartMonobankTerminalCharge_LiveAttemptUnreadable_IsNeverExpired()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        var orders = Fakes.Orders();
        var first = await StartHandler(payments, connections, orders: orders).HandleAsync(StartCommand("order-live-unread"), CancellationToken.None);
        var later = new ShiftedClock(TimeSpan.FromHours(1));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => StartHandler(
                payments, connections, monobank: new ScriptedTerminalStatus(null), orders: orders, clock: later)
            .HandleAsync(StartCommand("order-live-unread"), CancellationToken.None));

        Assert.Equal(DomainErrorCodes.Payment.TerminalChargeInProgress, ex.Message);
        Assert.Equal(PaymentStatus.Pending, (await payments.FindAsync(first.PaymentId, Tenant, CancellationToken.None))!.Status);
    }

    // The live attempt turns out to have been paid: it is recorded, and the order — now settled — refuses a new link.
    [Fact]
    public async Task StartMonobankTerminalCharge_LiveAttemptTurnsOutPaid_SettlesItAndRefusesANewLink()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        var orders = Fakes.Orders();
        var first = await StartHandler(payments, connections, orders: orders).HandleAsync(StartCommand("order-live-paid"), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => StartHandler(
                payments, connections, monobank: new ScriptedTerminalStatus(Found("success")), orders: orders)
            .HandleAsync(StartCommand("order-live-paid"), CancellationToken.None));

        Assert.Equal(DomainErrorCodes.Payment.OrderAlreadySettled, ex.Message);
        Assert.Equal(PaymentStatus.Completed, (await payments.FindAsync(first.PaymentId, Tenant, CancellationToken.None))!.Status);
    }

    // ── #11727 (D52-X49, INV-PAY-040) — the terminal belongs to the payee ──

    [Fact]
    public async Task APractitionersOrder_IsChargedOnTheirOwnTerminal_AndTheBankIsAskedWithTheirToken()
    {
        var stand = RentedStand.Create("order-rented-charge");

        var started = await stand.StartChargeAsync(stand.Teacher);
        await stand.ConfirmCharge().HandleAsync(new ConfirmTerminalChargeCommand(Tenant, started.PaymentId), CancellationToken.None);

        Assert.Equal("MT999999", System.Web.HttpUtility.ParseQueryString(new Uri(started.DeeplinkUrl).Query)["terminal"]);
        Assert.Equal("teacherToken", Assert.Single(stand.BankCalls).Token);
        Assert.Equal(PaymentStatus.Completed, (await stand.Payments.FindAsync(started.PaymentId, Tenant, CancellationToken.None))!.Status);
        Assert.NotNull(stand.TeachersTerminal.LastVerifiedAt);
        Assert.Null(stand.StudiosTerminal.LastVerifiedAt);
    }

    [Fact]
    public async Task APractitionersOrder_IsNotChargedByTheStudio_OnEitherDoor()
    {
        var stand = RentedStand.Create("order-rented-studio");
        var studio = ConnectionOwner.Studio(Tenant);

        var start = await Assert.ThrowsAsync<InvalidOperationException>(() => stand.StartChargeAsync(studio));
        var initiate = await Assert.ThrowsAsync<InvalidOperationException>(() => stand.Initiate().HandleAsync(
            new InitiatePosChargeCommand(Tenant, studio, Client, "order-rented-studio", 85000, "Mat", Token: null, Provider: PaymentProvider.MonobankTerminal), CancellationToken.None));

        Assert.Equal(DomainErrorCodes.Payment.ActorNotPayee, start.Message);
        Assert.Equal(DomainErrorCodes.Payment.ActorNotPayee, initiate.Message);
        Assert.Empty(await stand.Payments.GetByOrderAsync(stand.Order.Id, Tenant, CancellationToken.None));
        Assert.Empty(stand.BankCalls);
    }

    // Resolving a live attempt asks the bank and can settle it: a stranger's start is refused before that.
    [Fact]
    public async Task TheStudiosStart_DoesNotTouchThePractitionersLiveAttempt()
    {
        var stand = RentedStand.Create("order-rented-live");
        var live = await stand.StartChargeAsync(stand.Teacher);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => stand.StartChargeAsync(ConnectionOwner.Studio(Tenant)));

        Assert.Equal(DomainErrorCodes.Payment.ActorNotPayee, refused.Message);
        Assert.Empty(stand.BankCalls);
        Assert.Equal(PaymentStatus.Pending, (await stand.Payments.FindAsync(live.PaymentId, Tenant, CancellationToken.None))!.Status);
    }

    [Fact]
    public async Task APractitionerWithoutATerminal_NeverGetsTheStudios()
    {
        var stand = RentedStand.Create("order-rented-none", teacherHasTerminal: false);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => stand.StartChargeAsync(stand.Teacher));

        Assert.Equal(DomainErrorCodes.Payment.PosProviderNotConnected, refused.Message);
        Assert.Empty(await stand.Payments.GetByOrderAsync(stand.Order.Id, Tenant, CancellationToken.None));
    }

    [Fact]
    public async Task APractitionersRefund_RunsOnTheirTerminal_FromStartToTheBanksAnswer()
    {
        var stand = RentedStand.Create("order-rented-refund");
        var chargeId = await stand.SettledAndOwedBackAsync();

        var refund = await stand.RefundStart().HandleAsync(
            new StartMonobankTerminalRefundCommand(Tenant, stand.Teacher, chargeId, AmountKopecks: null, "client asked", "https://app.test/cb"), CancellationToken.None);
        await stand.RefundConfirm().HandleAsync(new ConfirmMonobankTerminalRefundCommand(Tenant, refund.RefundAttemptId), CancellationToken.None);

        Assert.Equal("MT999999", System.Web.HttpUtility.ParseQueryString(new Uri(refund.DeeplinkUrl).Query)["terminal"]);
        Assert.All(stand.BankCalls, call => Assert.Equal("teacherToken", call.Token));
        Assert.Equal(PaymentStatus.Refunded, (await stand.Payments.FindAsync(chargeId, Tenant, CancellationToken.None))!.Status);
    }

    [Fact]
    public async Task APractitionersRefund_IsNotStartedByTheStudio()
    {
        var stand = RentedStand.Create("order-rented-refund-studio");
        var chargeId = await stand.SettledAndOwedBackAsync();
        stand.BankCalls.Clear();

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => stand.RefundStart().HandleAsync(
            new StartMonobankTerminalRefundCommand(Tenant, ConnectionOwner.Studio(Tenant), chargeId, AmountKopecks: null, "client asked", "https://app.test/cb"), CancellationToken.None));

        Assert.Equal(DomainErrorCodes.Payment.ActorNotPayee, refused.Message);
        Assert.Single(await stand.Payments.GetByOrderAsync(stand.Order.Id, Tenant, CancellationToken.None));
        Assert.Empty(stand.BankCalls);
    }

    // An order a practitioner is owed on the studio's tenant, with a terminal connected by each of the two.
    private sealed class RentedStand
    {
        private static readonly DateTimeOffset Anchor = new(2026, 11, 28, 9, 0, 0, TimeSpan.Zero);

        public ConnectionOwner Teacher { get; private init; }
        public required Order Order { get; init; }
        public required IOrderRepository Orders { get; init; }
        public required PaymentProviderConnection StudiosTerminal { get; init; }
        public required PaymentProviderConnection TeachersTerminal { get; init; }
        public required IPaymentProviderConnectionRepository Connections { get; init; }
        public IPaymentRepository Payments { get; } = new FakePaymentRepository();
        public IMonobankTerminalApiClient Bank { get; private init; } = null!;
        public required List<(string ExternalPaymentId, string Token)> BankCalls { get; init; }
        private IPaymentProviderCredentialResolver Credentials { get; } = new PerOwnerCredentialResolver();

        public static RentedStand Create(string subjectRef, bool teacherHasTerminal = true)
        {
            var teacher = ConnectionOwner.Practitioner(PlatformActorId.New());
            var order = Order.Create(Tenant, teacher, Client, subjectRef, 85000, "Mat", Anchor);
            var orders = new FakeOrderRepository();
            orders.AddAsync(order, CancellationToken.None);
            var studios = ConnectedMonobankTerminal();
            var teachers = PaymentProviderConnection.Connect(teacher, PaymentProvider.MonobankTerminal,
                new ProviderCredential("cipher"), null, Guid.NewGuid(), Anchor);
            var bank = new ScriptedTerminalStatus(Found("success") with { Rrn = "12345678" });
            return new RentedStand
            {
                Bank = bank,
                BankCalls = bank.Calls,
                Teacher = teacher,
                Order = order,
                Orders = orders,
                StudiosTerminal = studios,
                TeachersTerminal = teachers,
                Connections = teacherHasTerminal ? new FakeProviderConnectionRepository(studios, teachers) : new FakeProviderConnectionRepository(studios),
            };
        }

        public InitiatePosChargeHandler Initiate() => new(Payments, new OrderProvisioner(Orders), Connections);

        public ConfirmTerminalChargeHandler ConfirmCharge() => new(Payments, Orders, Credentials, Bank,
            new MarkPosChargeCompletedHandler(Payments, Orders, Connections), new MarkPosChargeFailedHandler(Payments));

        public Task<MonobankTerminalChargeStarted> StartChargeAsync(ConnectionOwner acting) =>
            new StartMonobankTerminalChargeHandler(Initiate(), Connections, Credentials, Deeplinks(), Payments, new OrderProvisioner(Orders), ConfirmCharge())
                .HandleAsync(new StartMonobankTerminalChargeCommand(Tenant, acting, Client, Order.CurrentSubjectRef, 85000, "Mat", "https://app.test/cb"), CancellationToken.None);

        public StartMonobankTerminalRefundHandler RefundStart() => new(Payments, Orders, Connections, Credentials, Bank, Deeplinks());

        public ConfirmMonobankTerminalRefundHandler RefundConfirm() => new(Payments, Orders, Credentials, Bank);

        public async Task<PaymentId> SettledAndOwedBackAsync()
        {
            var started = await StartChargeAsync(Teacher);
            await ConfirmCharge().HandleAsync(new ConfirmTerminalChargeCommand(Tenant, started.PaymentId), CancellationToken.None);
            (await Payments.FindAsync(started.PaymentId, Tenant, CancellationToken.None))!.MarkRefundOwed(RefundOwedReason.BookingCancelled, Anchor);
            return started.PaymentId;
        }
    }

    // ── T2P refund: Start/Confirm (#6425) ─────────────────────────────────

    // A charge opened, settled, and moved to RefundOwed — the state StartMonobankTerminalRefundHandler
    // requires on the original row.
    private static async Task<PaymentId> OpenSettledAndRefundOwedT2PChargeAsync(
        IPaymentRepository payments, IPaymentProviderConnectionRepository connections, string orderId)
    {
        var id = await OpenT2PAttemptAsync(payments, connections, orderId);
        await ConfirmHandler(payments, connections, new ScriptedTerminalStatus(Found("success"))).HandleAsync(
            new ConfirmTerminalChargeCommand(Tenant, id), CancellationToken.None);

        var original = (await payments.FindAsync(id, Tenant, CancellationToken.None))!;
        original.MarkRefundOwed(RefundOwedReason.BookingCancelled, DateTimeOffset.UtcNow);
        return id;
    }

    private static StartMonobankTerminalRefundHandler RefundStartHandler(
        IPaymentRepository payments, IPaymentProviderConnectionRepository connections, IMonobankTerminalApiClient? monobank = null,
        Microsoft.Extensions.Logging.ILogger<StartMonobankTerminalRefundHandler>? logger = null) =>
        new(payments, new FakeOrderRepository(), connections, new FixedCredentialResolver(T2PCredential), monobank ?? new ScriptedTerminalStatus(Found("success") with { Rrn = "12345678" }), Deeplinks(), logger: logger);

    private static ConfirmMonobankTerminalRefundHandler RefundConfirmHandler(
        IPaymentRepository payments, IMonobankTerminalApiClient monobank) =>
        new(payments, new FakeOrderRepository(), new FixedCredentialResolver(T2PCredential), monobank);

    [Fact]
    public async Task StartMonobankTerminalRefund_Success_OpensARefundDeeplinkKeyedOnTheOriginalRrn()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        var originalId = await OpenSettledAndRefundOwedT2PChargeAsync(payments, connections, "order-refund-ok");

        var result = await RefundStartHandler(payments, connections).HandleAsync(
            new StartMonobankTerminalRefundCommand(Tenant, ConnectionOwner.Studio(Tenant), originalId, AmountKopecks: null, "client asked", "https://app.test/payments/mono-terminal/refund-callback"),
            CancellationToken.None);

        Assert.Contains("paymentType=refund", result.DeeplinkUrl);
        Assert.Contains("rrn=12345678", result.DeeplinkUrl);
        var attempt = (await payments.FindAsync(result.RefundAttemptId, Tenant, CancellationToken.None))!;
        Assert.Equal(SettlementKind.Refund, attempt.Kind);
        Assert.Equal(PaymentStatus.Pending, attempt.Status);
        Assert.Equal(85000, attempt.AmountKopecks);
        Assert.Equal(originalId, attempt.RefundOfPaymentId);
        Assert.NotNull(attempt.PosOperationToken);
    }

    // The refund deeplink is keyed on the ORIGINAL charge's rrn — monobank fills it in only once the
    // statement is built, so a refund started too soon must refuse rather than poll or guess.
    [Fact]
    public async Task StartMonobankTerminalRefund_OriginalRrnNotYetAvailable_Refuses()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        var originalId = await OpenSettledAndRefundOwedT2PChargeAsync(payments, connections, "order-refund-norrn");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RefundStartHandler(
                payments, connections, new ScriptedTerminalStatus(Found("success") with { Rrn = null }))
            .HandleAsync(new StartMonobankTerminalRefundCommand(Tenant, ConnectionOwner.Studio(Tenant), originalId, null, "reason", "https://app.test/cb"), CancellationToken.None));

        Assert.Equal(DomainErrorCodes.Payment.TerminalRefundRrnUnavailable, ex.Message);
        var original = (await payments.FindAsync(originalId, Tenant, CancellationToken.None))!;
        var settlements = await payments.GetByOrderAsync(original.OrderId, Tenant, CancellationToken.None);
        Assert.DoesNotContain(settlements, p => p.Kind is SettlementKind.Refund);
    }

    // #10905 — a Tap-to-Phone refund link nobody opened. Since H3 nothing expires a refund attempt, so it held the order's single pending-refund slot for good and every new
    // refund of the charge answered payment.refund_already_pending (found in review of #10929). Past NotFoundExpiry of the bank answering «not found» it is closed as
    // RefundFailed under a code of its own; the charge stays RefundOwed and a new refund can start. «Now» is read off the attempt, not the clock.
    private static ReconcileTerminalRefundsCommand TerminalRefundSweepAt(DateTimeOffset now) =>
        new(now, Grace: TimeSpan.FromMinutes(2), NotFoundExpiry: TimeSpan.FromMinutes(30), RecentHorizon: TimeSpan.FromHours(1), MaxAge: TimeSpan.FromHours(24.5));

    // #12401 — a terminal refund the sweep cannot settle is handed to the host after UnconfirmedAfter, as an online one is: «Не пройшло» / «Повернення пройшло».
    private static ReconcileTerminalRefundsCommand FlaggingSweepAt(DateTimeOffset now) => TerminalRefundSweepAt(now) with { UnconfirmedAfter = TimeSpan.FromHours(24) };

    private static ReconcileTerminalRefundsHandler SweepAnswering(IPaymentRepository payments, IMonobankTerminalApiClient bank) =>
        new(payments, RefundConfirmHandler(payments, bank), NullLogger<ReconcileTerminalRefundsHandler>.Instance);

    [Theory]
    [InlineData("pending", 85000L, 24)]
    [InlineData("success", 1L, 24)]
    [InlineData("pending", 85000L, 72)]
    public async Task ATerminalRefundStillUnsettledAfterTheLimit_IsFlaggedForTheHost_AndNotAskedAgain(string status, long amount, int hours)
    {
        var (payments, _, originalId, attempt) = await AnUnopenedT2PRefundAsync($"order-refund-stuck-{status}-{hours}");
        var bank = new ScriptedTerminalStatus(Found(status, amount));
        var sweep = SweepAnswering(payments, bank);
        var now = attempt.CreatedAt.AddHours(hours);

        await sweep.HandleAsync(FlaggingSweepAt(now), CancellationToken.None);

        Assert.Equal(now, attempt.RefundUnconfirmedAt);
        Assert.Equal(PaymentStatus.Pending, attempt.Status);
        Assert.Equal(attempt.Id, (await payments.FindUnconfirmedRefundOfAsync(Tenant, originalId, CancellationToken.None))!.Id);
        var asked = bank.Calls.Count;

        await sweep.HandleAsync(FlaggingSweepAt(now.AddMinutes(1)), CancellationToken.None);

        Assert.Equal(asked, bank.Calls.Count);
    }

    // #12415 (D52-X73 п. 2) — «success» with no sum in UAH: the host is asked after the limit, and the bank is asked on, until it names the sum.
    [Theory]
    [InlineData(null, "UAH")]
    [InlineData(85000L, "USD")]
    public async Task ATerminalRefundReportedMadeWithNoSumInHryvnias_IsFlagged_AndStillAskedAbout_UntilTheSumArrives(long? amount, string currency)
    {
        var (payments, _, originalId, attempt) = await AnUnopenedT2PRefundAsync($"order-refund-unpriced-{currency}");
        var now = attempt.CreatedAt.AddHours(25);
        await SweepAnswering(payments, new ScriptedTerminalStatus(Found("success", amount: amount, ccy: currency)))
            .HandleAsync(FlaggingSweepAt(now), CancellationToken.None);
        Assert.True(attempt.RefundSuccessWithoutAmount);
        Assert.Equal(now, attempt.RefundUnconfirmedAt);

        var later = new ScriptedTerminalStatus(Found("success", amount: attempt.AmountKopecks));
        await SweepAnswering(payments, later).HandleAsync(FlaggingSweepAt(now.AddMinutes(1)), CancellationToken.None);

        Assert.NotEmpty(later.Calls);
        Assert.Equal(PaymentStatus.Completed, attempt.Status);
        Assert.Equal(PaymentStatus.Refunded, (await payments.FindAsync(originalId, Tenant, CancellationToken.None))!.Status);
    }

    [Fact]
    public async Task ATerminalRefundOnceReportedMade_IsNotClosedAsNeverOpened_WhenTheBankLaterDoesNotKnowIt()
    {
        var (payments, _, _, attempt) = await AnUnopenedT2PRefundAsync("order-refund-made-then-unknown");
        attempt.RecordRefundSuccessWithoutAmount();

        await SweepAnswering(payments, new ScriptedTerminalStatus(MonobankTerminalStatusAnswer.NotFound))
            .HandleAsync(FlaggingSweepAt(attempt.CreatedAt.AddMinutes(45)), CancellationToken.None);

        Assert.Equal(PaymentStatus.Pending, attempt.Status);
        Assert.Null(attempt.RefundUnconfirmedAt);
    }

    [Fact]
    public async Task ATerminalRefundYoungerThanTheLimit_IsNotFlagged()
    {
        var (payments, _, _, attempt) = await AnUnopenedT2PRefundAsync("order-refund-young");

        await SweepAnswering(payments, new ScriptedTerminalStatus(Found("pending")))
            .HandleAsync(FlaggingSweepAt(attempt.CreatedAt.AddHours(23)), CancellationToken.None);

        Assert.Null(attempt.RefundUnconfirmedAt);
    }

    // #12415 — a status read that throws every time is no answer either: past the limit the host is asked, before it the row is only retried.
    [Fact]
    public async Task ATerminalRefundWhoseStatusReadAlwaysThrows_IsFlaggedOnceTheLimitHasPassed()
    {
        var (payments, _, _, attempt) = await AnUnopenedT2PRefundAsync("order-refund-throws");
        var bank = Substitute.For<IMonobankTerminalApiClient>();
        bank.GetPaymentStatusAsync(default!, default!, default)
            .ReturnsForAnyArgs<Task<MonobankTerminalStatusAnswer?>>(_ => throw new HttpRequestException("down"));
        var sweep = SweepAnswering(payments, bank);

        await sweep.HandleAsync(FlaggingSweepAt(attempt.CreatedAt.AddHours(23)), CancellationToken.None);
        Assert.Null(attempt.RefundUnconfirmedAt);

        var now = attempt.CreatedAt.AddHours(25);
        await sweep.HandleAsync(FlaggingSweepAt(now), CancellationToken.None);

        Assert.Equal(now, attempt.RefundUnconfirmedAt);
        Assert.Equal(PaymentStatus.Pending, attempt.Status);
    }

    // A worker being stopped is not the bank failing to answer.
    [Fact]
    public async Task ATerminalSweepBeingStopped_FlagsNothing()
    {
        var (payments, _, _, attempt) = await AnUnopenedT2PRefundAsync("order-refund-stopping");
        using var stopping = new CancellationTokenSource();
        var bank = Substitute.For<IMonobankTerminalApiClient>();
        bank.GetPaymentStatusAsync(default!, default!, default)
            .ReturnsForAnyArgs<Task<MonobankTerminalStatusAnswer?>>(_ =>
            {
                stopping.Cancel();
                throw new OperationCanceledException(stopping.Token);
            });

        await Record.ExceptionAsync(() => SweepAnswering(payments, bank).HandleAsync(FlaggingSweepAt(attempt.CreatedAt.AddHours(25)), stopping.Token));

        Assert.Null(attempt.RefundUnconfirmedAt);
    }

    private static async Task<(IPaymentRepository Payments, IPaymentProviderConnectionRepository Connections, PaymentId OriginalId, Payment Attempt)> AnUnopenedT2PRefundAsync(string orderId)
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        var originalId = await OpenSettledAndRefundOwedT2PChargeAsync(payments, connections, orderId);
        var started = await RefundStartHandler(payments, connections).HandleAsync(
            new StartMonobankTerminalRefundCommand(Tenant, ConnectionOwner.Studio(Tenant), originalId, null, "client asked", "https://app.test/cb"), CancellationToken.None);
        return (payments, connections, originalId, (await payments.FindAsync(started.RefundAttemptId, Tenant, CancellationToken.None))!);
    }

    [Fact]
    public async Task ATerminalRefundTheBankNeverSaw_IsClosedAsNeverOpened_AndTheSlotIsFreeAgain()
    {
        var (payments, connections, originalId, attempt) = await AnUnopenedT2PRefundAsync("order-refund-never-opened");
        var sweep = new ReconcileTerminalRefundsHandler(
            payments, RefundConfirmHandler(payments, new ScriptedTerminalStatus(MonobankTerminalStatusAnswer.NotFound)),
            NullLogger<ReconcileTerminalRefundsHandler>.Instance);

        var result = await sweep.HandleAsync(TerminalRefundSweepAt(attempt.CreatedAt.AddMinutes(45)), CancellationToken.None);

        Assert.Equal(1, result.Failed);
        Assert.Equal(PaymentStatus.RefundFailed, attempt.Status);
        Assert.Equal(ConfirmMonobankTerminalRefundHandler.NeverOpenedCode, attempt.FailureCode);
        Assert.Equal(PaymentStatus.RefundOwed, (await payments.FindAsync(originalId, Tenant, CancellationToken.None))!.Status);

        // The slot is free: a new refund of the same charge starts instead of answering refund_already_pending.
        var second = await RefundStartHandler(payments, connections).HandleAsync(
            new StartMonobankTerminalRefundCommand(Tenant, ConnectionOwner.Studio(Tenant), originalId, null, "again", "https://app.test/cb"), CancellationToken.None);
        Assert.NotEqual(attempt.Id, second.RefundAttemptId);
    }

    // The control: before NotFoundExpiry the operator may simply not have tapped yet.
    [Fact]
    public async Task ATerminalRefundTheBankNeverSaw_IsLeftPendingWhileItIsYoungerThanNotFoundExpiry()
    {
        var (payments, _, _, attempt) = await AnUnopenedT2PRefundAsync("order-refund-not-yet");
        var sweep = new ReconcileTerminalRefundsHandler(
            payments, RefundConfirmHandler(payments, new ScriptedTerminalStatus(MonobankTerminalStatusAnswer.NotFound)),
            NullLogger<ReconcileTerminalRefundsHandler>.Instance);

        var result = await sweep.HandleAsync(TerminalRefundSweepAt(attempt.CreatedAt.AddMinutes(10)), CancellationToken.None);

        Assert.Equal(0, result.Failed);
        Assert.Equal(PaymentStatus.Pending, attempt.Status);
    }

    // The closing is a presumption. If the operator DOES tap the link later and the bank makes the refund, the money has left: a host who pressed «Повернути» again would pay
    // twice. The callback reaches the confirm handler, which now settles the attempt (#10937) through the same path the confirmation of an open attempt takes.
    [Fact]
    public async Task AClosedNeverOpenedRefund_ThatTheBankLaterReportsPaid_IsSettled_AndTheChargeIsRefunded()
    {
        var (payments, _, originalId, attempt) = await AnUnopenedT2PRefundAsync("order-refund-paid-late");
        attempt.MarkRefundRejected(ConfirmMonobankTerminalRefundHandler.NeverOpenedCode, attempt.CreatedAt.AddMinutes(45));
        var log = new CapturingLogger<ConfirmMonobankTerminalRefundHandler>();

        var outcome = await new ConfirmMonobankTerminalRefundHandler(payments, new FakeOrderRepository(), new FixedCredentialResolver(T2PCredential), new ScriptedTerminalStatus(Found("success", amount: attempt.AmountKopecks)), log)
            .HandleAsync(new ConfirmMonobankTerminalRefundCommand(Tenant, attempt.Id), CancellationToken.None);

        Assert.Equal(TerminalRefundOutcome.PaidAfterClosed, outcome);
        Assert.Equal(PaymentStatus.Completed, attempt.Status);
        Assert.Null(attempt.FailureCode);
        Assert.Null(attempt.FailedAt);
        var original = await payments.FindAsync(originalId, Tenant, CancellationToken.None);
        Assert.Equal(PaymentStatus.Refunded, original!.Status);
        Assert.DoesNotContain(log.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Error);
        Assert.Contains(attempt.DomainEvents, e => e is PaymentRefundConfirmed);
    }

    // A refund for ANOTHER amount is not the refund the ledger would record: nothing moves, and a person is told at Error.
    [Fact]
    public async Task AClosedNeverOpenedRefund_ThatTheBankReportsPaidForAnotherAmount_IsReportedAtError_AndChangesNothing()
    {
        var (payments, _, originalId, attempt) = await AnUnopenedT2PRefundAsync("order-refund-paid-late-amount");
        attempt.MarkRefundRejected(ConfirmMonobankTerminalRefundHandler.NeverOpenedCode, attempt.CreatedAt.AddMinutes(45));
        var log = new CapturingLogger<ConfirmMonobankTerminalRefundHandler>();

        var outcome = await new ConfirmMonobankTerminalRefundHandler(payments, new FakeOrderRepository(), new FixedCredentialResolver(T2PCredential), new ScriptedTerminalStatus(Found("success", amount: attempt.AmountKopecks - 1)), log)
            .HandleAsync(new ConfirmMonobankTerminalRefundCommand(Tenant, attempt.Id), CancellationToken.None);

        Assert.Equal(TerminalRefundOutcome.PaidAfterClosedAmountDiffers, outcome);
        Assert.Equal(PaymentStatus.RefundFailed, attempt.Status);
        Assert.Equal(PaymentStatus.RefundOwed, (await payments.FindAsync(originalId, Tenant, CancellationToken.None))!.Status);
        var line = Assert.Single(log.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Error);
        Assert.Contains(attempt.Id.ToString(), line.Message);
        Assert.Contains("Do not refund the charge again", line.Message);
        // Less than was asked is no line of D52-X73.
        Assert.DoesNotContain(attempt.DomainEvents, e => e is PaymentRefundBankReturnedMore);
    }

    // #12438 — more left than was asked: still nothing settles, and the space is told once however often the bank is asked.
    [Fact]
    public async Task AClosedNeverOpenedRefund_ThatTheBankReportsPaidForMore_IsToldOnce_AndSettlesNothing()
    {
        var (payments, _, originalId, attempt) = await AnUnopenedT2PRefundAsync("order-refund-paid-late-more");
        attempt.MarkRefundRejected(ConfirmMonobankTerminalRefundHandler.NeverOpenedCode, attempt.CreatedAt.AddMinutes(45));
        var returned = attempt.AmountKopecks + 5000;
        var handler = new ConfirmMonobankTerminalRefundHandler(payments, new FakeOrderRepository(), new FixedCredentialResolver(T2PCredential), new ScriptedTerminalStatus(Found("success", amount: returned)), new CapturingLogger<ConfirmMonobankTerminalRefundHandler>());

        var saved = new List<long?>();
        ((FakePaymentRepository)payments).OnConcurrentSave = rows => saved.Add(rows.Single(r => r.Id == attempt.Id).ReportedRefundKopecks);

        var first = await handler.HandleAsync(new ConfirmMonobankTerminalRefundCommand(Tenant, attempt.Id), CancellationToken.None);
        Assert.Equal(returned, Assert.Single(saved));
        await handler.HandleAsync(new ConfirmMonobankTerminalRefundCommand(Tenant, attempt.Id), CancellationToken.None);

        Assert.Equal(TerminalRefundOutcome.PaidAfterClosedAmountDiffers, first);
        var said = Assert.Single(attempt.DomainEvents.OfType<PaymentRefundBankReturnedMore>());
        Assert.Equal((attempt.AmountKopecks, returned), (said.AskedKopecks, said.ReturnedKopecks));
        Assert.Equal(returned, attempt.ReportedRefundKopecks);
        Assert.Equal(PaymentStatus.RefundFailed, attempt.Status);
        Assert.Equal(PaymentStatus.RefundOwed, (await payments.FindAsync(originalId, Tenant, CancellationToken.None))!.Status);
    }

    [Fact]
    public async Task AClosedNeverOpenedRefund_ThatTheBankReportsPaidWithNoAmount_IsReportedAtError_AndChangesNothing()
    {
        var (payments, _, _, attempt) = await AnUnopenedT2PRefundAsync("order-refund-paid-late-no-amount");
        attempt.MarkRefundRejected(ConfirmMonobankTerminalRefundHandler.NeverOpenedCode, attempt.CreatedAt.AddMinutes(45));

        var outcome = await new ConfirmMonobankTerminalRefundHandler(payments, new FakeOrderRepository(), new FixedCredentialResolver(T2PCredential), new ScriptedTerminalStatus(Found("success", amount: null)), new CapturingLogger<ConfirmMonobankTerminalRefundHandler>())
            .HandleAsync(new ConfirmMonobankTerminalRefundCommand(Tenant, attempt.Id), CancellationToken.None);

        Assert.Equal(TerminalRefundOutcome.PaidAfterClosedAmountDiffers, outcome);
        Assert.Equal(PaymentStatus.RefundFailed, attempt.Status);
    }

    [Theory]
    [InlineData("notfound")]
    [InlineData("rejected")]
    public async Task AClosedNeverOpenedRefund_ThatTheBankStillDoesNotConfirm_IsAlreadyResolved_AndSilent(string answer)
    {
        var (payments, _, _, attempt) = await AnUnopenedT2PRefundAsync($"order-refund-closed-{answer}");
        attempt.MarkRefundRejected(ConfirmMonobankTerminalRefundHandler.NeverOpenedCode, attempt.CreatedAt.AddMinutes(45));
        var log = new CapturingLogger<ConfirmMonobankTerminalRefundHandler>();
        var scripted = answer == "notfound" ? MonobankTerminalStatusAnswer.NotFound : Found("rejected", txn: null, internalId: null, responseCode: "05");

        var outcome = await new ConfirmMonobankTerminalRefundHandler(payments, new FakeOrderRepository(), new FixedCredentialResolver(T2PCredential), new ScriptedTerminalStatus(scripted), log)
            .HandleAsync(new ConfirmMonobankTerminalRefundCommand(Tenant, attempt.Id), CancellationToken.None);

        Assert.Equal(TerminalRefundOutcome.AlreadyResolved, outcome);
        Assert.Equal(PaymentStatus.RefundFailed, attempt.Status);
        Assert.DoesNotContain(log.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Error);
    }

    // #10905 (audit M4) — a refusal used to be a bare throw: the host was told «not now» and no line said which check refused, or for which charge.
    [Fact]
    public async Task StartMonobankTerminalRefund_ARefusal_SaysWhichCheckRefusedAndForWhichCharge()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        var originalId = await OpenSettledAndRefundOwedT2PChargeAsync(payments, connections, "order-refund-too-much");
        var log = new CapturingLogger<StartMonobankTerminalRefundHandler>();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RefundStartHandler(payments, connections, logger: log)
            .HandleAsync(new StartMonobankTerminalRefundCommand(Tenant, ConnectionOwner.Studio(Tenant), originalId, AmountKopecks: 999_999, "reason", "https://app.test/cb"), CancellationToken.None));

        Assert.Equal(DomainErrorCodes.Payment.RefundAmountInvalid, ex.Message);
        var line = Assert.Single(log.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Warning);
        Assert.Contains(originalId.ToString(), line.Message);
        Assert.Contains(DomainErrorCodes.Payment.RefundAmountInvalid, line.Message);
        Assert.Contains("remain refundable", line.Message);
    }

    [Fact]
    public async Task StartMonobankTerminalRefund_Success_SaysWhichAttemptNowHoldsThePendingRefundSlot()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        var originalId = await OpenSettledAndRefundOwedT2PChargeAsync(payments, connections, "order-refund-logged");
        var log = new CapturingLogger<StartMonobankTerminalRefundHandler>();

        var result = await RefundStartHandler(payments, connections, logger: log).HandleAsync(
            new StartMonobankTerminalRefundCommand(Tenant, ConnectionOwner.Studio(Tenant), originalId, null, "client asked", "https://app.test/cb"), CancellationToken.None);

        var line = Assert.Single(log.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Information);
        Assert.Contains(result.RefundAttemptId.ToString(), line.Message);
        Assert.Contains(originalId.ToString(), line.Message);
        Assert.DoesNotContain(log.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Warning);
    }

    [Fact]
    public async Task StartMonobankTerminalRefund_OriginalNotRefundOwed_Refuses()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        var id = await OpenT2PAttemptAsync(payments, connections, "order-refund-notowed");
        await ConfirmHandler(payments, connections, new ScriptedTerminalStatus(Found("success"))).HandleAsync(
            new ConfirmTerminalChargeCommand(Tenant, id), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RefundStartHandler(payments, connections)
            .HandleAsync(new StartMonobankTerminalRefundCommand(Tenant, ConnectionOwner.Studio(Tenant), id, null, "reason", "https://app.test/cb"), CancellationToken.None));

        Assert.Equal("payment.refund_requires_refund_owed", ex.Message);
    }

    [Fact]
    public async Task StartMonobankTerminalRefund_APendingRefundAlreadyExists_Refuses()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        var originalId = await OpenSettledAndRefundOwedT2PChargeAsync(payments, connections, "order-refund-double");
        await RefundStartHandler(payments, connections).HandleAsync(
            new StartMonobankTerminalRefundCommand(Tenant, ConnectionOwner.Studio(Tenant), originalId, null, "first", "https://app.test/cb"), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RefundStartHandler(payments, connections)
            .HandleAsync(new StartMonobankTerminalRefundCommand(Tenant, ConnectionOwner.Studio(Tenant), originalId, null, "second", "https://app.test/cb"), CancellationToken.None));

        Assert.Equal("payment.refund_already_pending", ex.Message);
    }

    [Fact]
    public async Task ConfirmMonobankTerminalRefund_Success_ConfirmsTheAttempt_AndRefundsTheOriginalOnceFullyCovered()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        var originalId = await OpenSettledAndRefundOwedT2PChargeAsync(payments, connections, "order-refund-confirm-ok");
        var started = await RefundStartHandler(payments, connections).HandleAsync(
            new StartMonobankTerminalRefundCommand(Tenant, ConnectionOwner.Studio(Tenant), originalId, null, "reason", "https://app.test/cb"), CancellationToken.None);

        var outcome = await RefundConfirmHandler(payments, new ScriptedTerminalStatus(Found("success")))
            .HandleAsync(new ConfirmMonobankTerminalRefundCommand(Tenant, started.RefundAttemptId), CancellationToken.None);

        Assert.Equal(TerminalRefundOutcome.Completed, outcome);
        Assert.Equal(PaymentStatus.Completed, (await payments.FindAsync(started.RefundAttemptId, Tenant, CancellationToken.None))!.Status);
        Assert.Equal(PaymentStatus.Refunded, (await payments.FindAsync(originalId, Tenant, CancellationToken.None))!.Status);
    }

    // A partial refund attempt settles the attempt itself, but leaves the original charge RefundOwed —
    // no PartiallyRefunded status (DEC-069-A ruling #1).
    [Fact]
    public async Task ConfirmMonobankTerminalRefund_PartialAmount_OriginalStaysRefundOwed()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        var originalId = await OpenSettledAndRefundOwedT2PChargeAsync(payments, connections, "order-refund-partial");
        var started = await RefundStartHandler(payments, connections).HandleAsync(
            new StartMonobankTerminalRefundCommand(Tenant, ConnectionOwner.Studio(Tenant), originalId, 30000, "partial", "https://app.test/cb"), CancellationToken.None);

        var outcome = await RefundConfirmHandler(payments, new ScriptedTerminalStatus(Found("success", amount: 30000)))
            .HandleAsync(new ConfirmMonobankTerminalRefundCommand(Tenant, started.RefundAttemptId), CancellationToken.None);

        Assert.Equal(TerminalRefundOutcome.Completed, outcome);
        Assert.Equal(PaymentStatus.Completed, (await payments.FindAsync(started.RefundAttemptId, Tenant, CancellationToken.None))!.Status);
        Assert.Equal(PaymentStatus.RefundOwed, (await payments.FindAsync(originalId, Tenant, CancellationToken.None))!.Status);
    }

    // #12390 — a `success` for another amount, for none, or in another currency is not the refund the ledger would record: nothing moves, a person is told.
    [Theory]
    [InlineData(84999L, "UAH")]
    [InlineData(null, "UAH")]
    [InlineData(85000L, "USD")]
    public async Task ConfirmMonobankTerminalRefund_ASuccessWhoseAmountIsNotTheAttempts_SettlesNothing_AndSaysSoAtError(long? amount, string currency)
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        var originalId = await OpenSettledAndRefundOwedT2PChargeAsync(payments, connections, "order-refund-other-amount");
        var started = await RefundStartHandler(payments, connections).HandleAsync(
            new StartMonobankTerminalRefundCommand(Tenant, ConnectionOwner.Studio(Tenant), originalId, null, "reason", "https://app.test/cb"), CancellationToken.None);
        var log = new CapturingLogger<ConfirmMonobankTerminalRefundHandler>();

        var outcome = await new ConfirmMonobankTerminalRefundHandler(
                payments, new FakeOrderRepository(), new FixedCredentialResolver(T2PCredential), new ScriptedTerminalStatus(Found("success", amount: amount, ccy: currency)), log)
            .HandleAsync(new ConfirmMonobankTerminalRefundCommand(Tenant, started.RefundAttemptId), CancellationToken.None);

        Assert.Equal(TerminalRefundOutcome.AmountDiffers, outcome);
        var kept = (await payments.FindAsync(started.RefundAttemptId, Tenant, CancellationToken.None))!;
        Assert.Equal(PaymentStatus.Pending, kept.Status);
        // #12415 — only a figure in the attempt's own currency is one the host can be offered to record.
        Assert.Equal(amount is not null && currency == "UAH" ? amount : null, kept.ReportedRefundKopecks);
        Assert.Equal(85000, kept.AmountKopecks);
        Assert.Equal(PaymentStatus.RefundOwed, (await payments.FindAsync(originalId, Tenant, CancellationToken.None))!.Status);
        var line = Assert.Single(log.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Error);
        Assert.Contains(started.RefundAttemptId.ToString(), line.Message);
    }

    // A decline settles only the attempt (RefundFailed); the original stays untouched (RefundOwed) so the
    // host can retry.
    [Fact]
    public async Task ConfirmMonobankTerminalRefund_Rejected_FailsOnlyTheAttempt_OriginalUntouched()
    {
        var payments = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ConnectedMonobankTerminal());
        var originalId = await OpenSettledAndRefundOwedT2PChargeAsync(payments, connections, "order-refund-declined");
        var started = await RefundStartHandler(payments, connections).HandleAsync(
            new StartMonobankTerminalRefundCommand(Tenant, ConnectionOwner.Studio(Tenant), originalId, null, "reason", "https://app.test/cb"), CancellationToken.None);

        var outcome = await RefundConfirmHandler(payments, new ScriptedTerminalStatus(Found("rejected")))
            .HandleAsync(new ConfirmMonobankTerminalRefundCommand(Tenant, started.RefundAttemptId), CancellationToken.None);

        Assert.Equal(TerminalRefundOutcome.Failed, outcome);
        Assert.Equal(PaymentStatus.RefundFailed, (await payments.FindAsync(started.RefundAttemptId, Tenant, CancellationToken.None))!.Status);
        Assert.Equal(PaymentStatus.RefundOwed, (await payments.FindAsync(originalId, Tenant, CancellationToken.None))!.Status);
    }

    // ── GenerateLiqPayCheckoutHandler ─────────────────────────────────────

    [Fact]
    public async Task GenerateCheckout_ValidInput_ReturnDataAndSignature()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        var result = await new GenerateLiqPayCheckoutHandler(repo, Fakes.Orders(), sig, new FakePaymentProviderCredentialResolver(), new FakeProEntitlementQuery(), NullLogger<GenerateLiqPayCheckoutHandler>.Instance).HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-1", 10000, "Membership", "https://cb", "https://ret"),
            CancellationToken.None);

        Assert.NotEmpty(result.Data);
        Assert.NotEmpty(result.Signature);
        Assert.NotEqual(Guid.Empty, result.PaymentId);
    }

    // #2869 — the LiqPay payload offers the wallet methods so Apple Pay (apay) and Google Pay (gpay)
    // appear on a supported device, alongside card. The data is base64-encoded JSON, so decode and check.
    [Fact]
    public async Task GenerateCheckout_Payload_OffersAppleAndGooglePay()
    {
        var result = await new GenerateLiqPayCheckoutHandler(new FakePaymentRepository(), Fakes.Orders(), new FakeSignatureService(), new FakePaymentProviderCredentialResolver(), new FakeProEntitlementQuery(), NullLogger<GenerateLiqPayCheckoutHandler>.Instance)
            .HandleAsync(new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-wallets", 10000, "Membership", "https://cb", "https://ret"), CancellationToken.None);

        var json = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(result.Data));
        Assert.Contains("\"paytypes\"", json);
        Assert.Contains("apay", json);
        Assert.Contains("gpay", json);
    }

    // #3392 — the payload's public_key must be the resolved credential's real key, never the
    // never-substituted "{{liqpay_public_key}}" template literal LiqPay always rejected.
    [Fact]
    public async Task GenerateCheckout_Payload_UsesResolvedPublicKey()
    {
        var resolver = new FakePaymentProviderCredentialResolver { PublicKey = "sandbox_i00000000" };
        var result = await new GenerateLiqPayCheckoutHandler(new FakePaymentRepository(), Fakes.Orders(), new FakeSignatureService(), resolver, new FakeProEntitlementQuery(), NullLogger<GenerateLiqPayCheckoutHandler>.Instance)
            .HandleAsync(new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-pubkey", 10000, "Membership", "https://cb", "https://ret"), CancellationToken.None);

        var json = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(result.Data));
        Assert.Contains("\"public_key\":\"sandbox_i00000000\"", json);
        Assert.DoesNotContain("{{liqpay_public_key}}", json);
    }

    [Fact]
    public async Task GenerateCheckout_NoPublicKeyResolved_Throws()
    {
        var resolver = new FakePaymentProviderCredentialResolver { PublicKey = null };
        var handler = new GenerateLiqPayCheckoutHandler(new FakePaymentRepository(), Fakes.Orders(), new FakeSignatureService(), resolver, new FakeProEntitlementQuery(), NullLogger<GenerateLiqPayCheckoutHandler>.Instance);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-nopubkey", 10000, "Membership", "https://cb", "https://ret"), CancellationToken.None));
        Assert.Equal("payment.liqpay_public_key_missing", ex.Message);
    }

    // #3668 — a Connected-but-incomplete LiqPay credential used to fail silently: the same UI copy as
    // "never connected", and nothing logged anywhere to tell the two apart. This pins that the refusal now
    // leaves a trace.
    [Fact]
    public async Task GenerateCheckout_NoPublicKeyResolved_LogsAWarning()
    {
        var resolver = new FakePaymentProviderCredentialResolver { PublicKey = null };
        var logger = new CapturingLogger<GenerateLiqPayCheckoutHandler>();
        var handler = new GenerateLiqPayCheckoutHandler(new FakePaymentRepository(), Fakes.Orders(), new FakeSignatureService(), resolver, new FakeProEntitlementQuery(), logger);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-nopubkey-logged", 10000, "Membership", "https://cb", "https://ret"), CancellationToken.None));

        Assert.Contains(logger.Entries, e =>
            e.Level == Microsoft.Extensions.Logging.LogLevel.Warning && e.Message.Contains(Tenant.Value.ToString()));
    }

    // #3408 — the refusal used to run AFTER the Payment row was committed, so every attempt by a studio
    // whose credential predates the public-key split stranded a Pending payment. That was not merely
    // untidy: a Pending payment blocks RotatePaymentProviderCredential tenant-wide, so the wreckage of the
    // failed attempt locked the owner out of the one change that would have fixed it, and the next attempt
    // found the stranded row and offered no checkout at all.
    [Fact]
    public async Task GenerateCheckout_NoPublicKeyResolved_StrandsNoPaymentRow()
    {
        var repo = new FakePaymentRepository();
        var handler = new GenerateLiqPayCheckoutHandler(
            repo, Fakes.Orders(), new FakeSignatureService(), new FakePaymentProviderCredentialResolver { PublicKey = null }, new FakeProEntitlementQuery(), NullLogger<GenerateLiqPayCheckoutHandler>.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-stranded", 10000, "Membership", "https://cb", "https://ret"), CancellationToken.None));

        Assert.Null(await repo.FindByProviderOrderRefAsync(Tenant, "order-stranded", CancellationToken.None));
        Assert.Equal(0, await repo.CountByTenantAsync(Tenant, PaymentStatus.Pending, CancellationToken.None));
    }

    // #3881 — a DEMO tenant's declared placeholder is refused here, in the app, instead of being posted to
    // LiqPay for LiqPay to reject on its own domain. Distinct from the empty-key refusal above, because the
    // copy is: nothing here is misconfigured and nobody should reconnect anything.
    [Fact]
    public async Task GenerateCheckout_PlaceholderCredential_RefusesWithTheDemoCode()
    {
        var resolver = new FakePaymentProviderCredentialResolver { PublicKey = LiqPayCredential.Placeholder("demo_stand").PublicKey };
        var handler = new GenerateLiqPayCheckoutHandler(
            new FakePaymentRepository(), Fakes.Orders(), new FakeSignatureService(), resolver, new FakeProEntitlementQuery(), NullLogger<GenerateLiqPayCheckoutHandler>.Instance);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-demo", 10000, "Class", "https://cb", "https://ret"), CancellationToken.None));

        Assert.Equal("payment.liqpay_demo_credential", ex.Message);
    }

    // Same reason #3408 gave for the empty-key refusal: a refusal must leave nothing for the next attempt
    // to trip on. A demo tenant is walked repeatedly by whoever is testing, so a stranded Pending row here
    // would block that tenant's provider rotation on every pass.
    [Fact]
    public async Task GenerateCheckout_PlaceholderCredential_StrandsNoPaymentRow()
    {
        var repo = new FakePaymentRepository();
        var handler = new GenerateLiqPayCheckoutHandler(
            repo, Fakes.Orders(), new FakeSignatureService(),
            new FakePaymentProviderCredentialResolver { PublicKey = LiqPayCredential.Placeholder("demo_stand").PublicKey },
            new FakeProEntitlementQuery(), NullLogger<GenerateLiqPayCheckoutHandler>.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-demo-stranded", 10000, "Class", "https://cb", "https://ret"), CancellationToken.None));

        Assert.Null(await repo.FindByProviderOrderRefAsync(Tenant, "order-demo-stranded", CancellationToken.None));
        Assert.Equal(0, await repo.CountByTenantAsync(Tenant, PaymentStatus.Pending, CancellationToken.None));
    }

    // The control that keeps the rule from swallowing real money: a REAL LiqPay sandbox key looks nothing
    // like a placeholder to this check, and a studio running in sandbox mode still gets its checkout. A
    // shape-based rule (`sandbox_`, or a format guess) would have failed exactly here.
    [Fact]
    public async Task GenerateCheckout_ARealSandboxKey_IsNotMistakenForAPlaceholder()
    {
        var repo = new FakePaymentRepository();
        var handler = new GenerateLiqPayCheckoutHandler(
            repo, Fakes.Orders(), new FakeSignatureService(),
            new FakePaymentProviderCredentialResolver { PublicKey = "sandbox_i00000000" },
            new FakeProEntitlementQuery(), NullLogger<GenerateLiqPayCheckoutHandler>.Instance);

        var result = await handler.HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-real-sandbox", 10000, "Class", "https://cb", "https://ret"),
            CancellationToken.None);

        Assert.NotEqual(Guid.Empty, result.PaymentId);
    }

    // The control: a checkout that SUCCEEDS must still leave its Pending row behind, or the reordering
    // above would have "fixed" the strand by never recording the payment at all.
    [Fact]
    public async Task GenerateCheckout_WhenItSucceeds_StillRecordsThePendingPayment()
    {
        var repo = new FakePaymentRepository();
        await new GenerateLiqPayCheckoutHandler(repo, Fakes.Orders(), new FakeSignatureService(), new FakePaymentProviderCredentialResolver(), new FakeProEntitlementQuery(), NullLogger<GenerateLiqPayCheckoutHandler>.Instance)
            .HandleAsync(new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-recorded", 10000, "Membership", "https://cb", "https://ret"), CancellationToken.None);

        var payment = await repo.FindByProviderOrderRefAsync(Tenant, "order-recorded", CancellationToken.None);
        Assert.NotNull(payment);
        Assert.Equal(PaymentStatus.Pending, payment.Status);
    }

    // #3443 — the rescheduled-booking shape, which the duplicate-reference guard cannot see: the order is
    // settled, but every row on it is keyed to the booking this one replaced, so `order-new` is free and
    // `payment.order_id_exists` never fires. Before this guard the only thing standing between that and a
    // second full charge was a Web-layer decision about whether to draw the key — and #3414 was that
    // decision being wrong. A promise not to charge a student twice cannot live in an affordance.
    [Fact]
    public async Task GenerateCheckout_OrderAlreadySettledUnderAnotherReference_Refuses()
    {
        var payments = new FakePaymentRepository();
        var orders = new FakeOrderRepository();

        var order = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-old", 10000, "Membership", DateTimeOffset.UtcNow);
        await orders.AddAsync(order, CancellationToken.None);
        var settled = Payment.Create(Tenant, order.Id, Client, "order-old", 10000, "Membership");
        settled.MarkCompleted("{}", DateTimeOffset.UtcNow);
        await payments.AddAsync(settled, CancellationToken.None);
        order.RepointSubject("order-new", 10000, "Membership", DateTimeOffset.UtcNow);

        var handler = new GenerateLiqPayCheckoutHandler(
            payments, new OrderProvisioner(orders), new FakeSignatureService(), new FakePaymentProviderCredentialResolver(), new FakeProEntitlementQuery(), NullLogger<GenerateLiqPayCheckoutHandler>.Instance);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-new", 10000, "Membership", "https://cb", "https://ret"),
            CancellationToken.None));

        Assert.Equal("payment.order_already_settled", ex.Message);
        Assert.Null(await payments.FindByProviderOrderRefAsync(Tenant, "order-new", CancellationToken.None));
    }

    // #5880 — FlowOS prod: a discounted-trial order owed 30000 and the checkout asked for 50000. Both rails
    // must refuse a charge above the balance, before a row or an invoice exists.
    [Fact]
    public async Task GenerateCheckout_AmountAboveWhatTheOrderOwes_Refuses()
    {
        var payments = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        await orders.AddAsync(Order.Create(Tenant, ConnectionOwner.Studio(Tenant), Client, "booking-trial", 30000, "Trial class (discounted)", DateTimeOffset.UtcNow), CancellationToken.None);
        var handler = new GenerateLiqPayCheckoutHandler(
            payments, new OrderProvisioner(orders), new FakeSignatureService(), new FakePaymentProviderCredentialResolver(), new FakeProEntitlementQuery(), NullLogger<GenerateLiqPayCheckoutHandler>.Instance);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "booking-trial", 50000, "Class", "https://cb", "https://ret"),
            CancellationToken.None));

        Assert.Equal("payment.amount_exceeds_outstanding", ex.Message);
        Assert.Null(await payments.FindByProviderOrderRefAsync(Tenant, "booking-trial", CancellationToken.None));
    }

    [Fact]
    public async Task GenerateCheckout_AmountEqualToWhatTheOrderOwes_Proceeds()
    {
        var payments = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        await orders.AddAsync(Order.Create(Tenant, ConnectionOwner.Studio(Tenant), Client, "booking-trial-ok", 30000, "Trial class (discounted)", DateTimeOffset.UtcNow), CancellationToken.None);
        var handler = new GenerateLiqPayCheckoutHandler(
            payments, new OrderProvisioner(orders), new FakeSignatureService(), new FakePaymentProviderCredentialResolver(), new FakeProEntitlementQuery(), NullLogger<GenerateLiqPayCheckoutHandler>.Instance);

        await handler.HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "booking-trial-ok", 30000, "Class", "https://cb", "https://ret"),
            CancellationToken.None);

        Assert.NotNull(await payments.FindByProviderOrderRefAsync(Tenant, "booking-trial-ok", CancellationToken.None));
    }

    // #5891 — Monobank counterpart. Only LiqPay had this pinned; a regression on the amount-equals-owed
    // path (Order.EnsureChargeable) would go green on the rail Синтез actually takes payments through.
    [Fact]
    public async Task CreateMonobankInvoice_AmountEqualToWhatTheOrderOwes_Proceeds()
    {
        var payments = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        await orders.AddAsync(Order.Create(Tenant, ConnectionOwner.Studio(Tenant), Client, "mono-trial-ok", 30000, "Trial class (discounted)", DateTimeOffset.UtcNow), CancellationToken.None);
        var handler = new CreateMonobankInvoiceHandler(
            payments, Fakes.Orders(orders), new FakeMonobankApiClient(), new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery());

        await handler.HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "mono-trial-ok", 30000, "Class", "https://wh", "https://ret"),
            CancellationToken.None);

        Assert.NotNull(await payments.FindByProviderOrderRefAsync(Tenant, "mono-trial-ok", CancellationToken.None));
    }

    [Fact]
    public async Task CreateMonobankInvoice_AmountAboveWhatTheOrderOwes_RefusesBeforeMintingAnInvoice()
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        await orders.AddAsync(Order.Create(Tenant, ConnectionOwner.Studio(Tenant), Client, "mono-trial", 30000, "Trial class (discounted)", DateTimeOffset.UtcNow), CancellationToken.None);
        var api = new FakeMonobankApiClient();
        var handler = new CreateMonobankInvoiceHandler(repo, new OrderProvisioner(orders), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "mono-trial", 50000, "Class", "https://wh", "https://ret"),
            CancellationToken.None));

        Assert.Equal("payment.amount_exceeds_outstanding", ex.Message);
        Assert.Null(await repo.FindByProviderOrderRefAsync(Tenant, "mono-trial", CancellationToken.None));
    }

    [Fact]
    public async Task CreateMonobankInvoice_OrderAlreadySettled_Refuses()
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var order = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), Client, "mono-paid-old", 30000, "Class", DateTimeOffset.UtcNow);
        await orders.AddAsync(order, CancellationToken.None);
        var settled = Payment.Create(Tenant, order.Id, Client, "mono-paid-old", 30000, "Class");
        settled.MarkCompleted("{}", DateTimeOffset.UtcNow);
        await repo.AddAsync(settled, CancellationToken.None);
        order.RepointSubject("mono-paid-new", 30000, "Class", DateTimeOffset.UtcNow);
        var handler = new CreateMonobankInvoiceHandler(repo, new OrderProvisioner(orders), new FakeMonobankApiClient(), new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "mono-paid-new", 30000, "Class", "https://wh", "https://ret"),
            CancellationToken.None));

        Assert.Equal("payment.order_already_settled", ex.Message);
    }

    // #3655 — a checkout abandoned past PaymentExpiryWorker's 24h TTL used to be unpayable forever: the
    // Expired row's ProviderOrderRef WAS the booking's subject ref, so every later attempt hit
    // `payment.order_id_exists` regardless of that row's status. Only a still-Pending most-recent attempt
    // refuses now — an Expired one falls through to a fresh attempt.
    [Fact]
    public async Task GenerateCheckout_MostRecentAttemptExpired_MintsAFreshAttemptInstead()
    {
        var payments = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var handler = new GenerateLiqPayCheckoutHandler(
            payments, new OrderProvisioner(orders), new FakeSignatureService(), new FakePaymentProviderCredentialResolver(), new FakeProEntitlementQuery(), NullLogger<GenerateLiqPayCheckoutHandler>.Instance);

        var first = await handler.HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-retry", 10000, "Membership", "https://cb", "https://ret"),
            CancellationToken.None);
        var firstAttempt = await payments.FindByProviderOrderRefAsync(Tenant, "order-retry", CancellationToken.None);
        firstAttempt!.Expire(DateTimeOffset.UtcNow);

        var second = await handler.HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-retry", 10000, "Membership", "https://cb", "https://ret"),
            CancellationToken.None);

        Assert.NotEqual(first.PaymentId, second.PaymentId);
    }

    // Regression guard: the refusal this fix narrowed must still fire for the case it was always meant for
    // — a LIVE checkout the student simply hasn't finished yet.
    [Fact]
    public async Task GenerateCheckout_MostRecentAttemptPending_StillRefusesWithOrderIdExists()
    {
        var payments = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var handler = new GenerateLiqPayCheckoutHandler(
            payments, new OrderProvisioner(orders), new FakeSignatureService(), new FakePaymentProviderCredentialResolver(), new FakeProEntitlementQuery(), NullLogger<GenerateLiqPayCheckoutHandler>.Instance);

        await handler.HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-pending", 10000, "Membership", "https://cb", "https://ret"),
            CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-pending", 10000, "Membership", "https://cb", "https://ret"),
            CancellationToken.None));
        Assert.Equal("payment.order_id_exists", ex.Message);
    }

    // The single sharpest risk in this design: it is easy to create the right ROW and still hand LiqPay the
    // wrong order_id. LiqPay echoes this value back verbatim on its callback, and the callback handler
    // resolves the Payment row by matching on it — so a retried checkout whose payload still carried the
    // subject ref would have its callback resolve to nothing (or to the stale first attempt).
    [Fact]
    public async Task GenerateCheckout_RetriedAttempt_PayloadCarriesTheNewProviderRef_NotTheSubjectRef()
    {
        var payments = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var handler = new GenerateLiqPayCheckoutHandler(
            payments, new OrderProvisioner(orders), new FakeSignatureService(), new FakePaymentProviderCredentialResolver(), new FakeProEntitlementQuery(), NullLogger<GenerateLiqPayCheckoutHandler>.Instance);

        await handler.HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-payload-ref", 10000, "Membership", "https://cb", "https://ret"),
            CancellationToken.None);
        var firstAttempt = await payments.FindByProviderOrderRefAsync(Tenant, "order-payload-ref", CancellationToken.None);
        firstAttempt!.Expire(DateTimeOffset.UtcNow);

        var second = await handler.HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-payload-ref", 10000, "Membership", "https://cb", "https://ret"),
            CancellationToken.None);

        var secondAttempt = await payments.FindAsync(new PaymentId(second.PaymentId), Tenant, CancellationToken.None);
        var json = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(second.Data));
        Assert.Contains($"\"order_id\":\"{secondAttempt!.ProviderOrderRef}\"", json);
        Assert.DoesNotContain("\"order_id\":\"order-payload-ref\"", json);
        Assert.NotEqual("order-payload-ref", secondAttempt.ProviderOrderRef);
    }

    // #3656 — the domain-level half of the fix. OrderOnBookingConfirmedHandler now provisions a zero-debt
    // "tombstone" order for a membership-drawn booking instead of leaving no row at all (see
    // OrderOnBookingConfirmedHandlerTests.MembershipCoveredBooking_GetsAZeroDebtOrder_NotNoOrderAtAll). This
    // is the other end of that fix: once that tombstone exists, GenerateLiqPayCheckoutHandler — called
    // directly, with no Web-layer affordance in front of it — must refuse on its own via
    // Order.IsSettled (0 due, 0 settled), the same guard #3443 already relies on for a repointed order.
    // Payments never has to see MembershipId; it only has to see the order that already exists.
    [Fact]
    public async Task GenerateCheckout_OnAMembershipTombstoneOrder_RefusesAtTheDomainLevel_NotOnlyInTheUI()
    {
        var payments = new FakePaymentRepository();
        var orders = new FakeOrderRepository();

        var tombstone = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), Client, "booking-membership-1", amountDueKopecks: 0, "Booking", DateTimeOffset.UtcNow);
        await orders.AddAsync(tombstone, CancellationToken.None);

        var handler = new GenerateLiqPayCheckoutHandler(
            payments, new OrderProvisioner(orders), new FakeSignatureService(), new FakePaymentProviderCredentialResolver(), new FakeProEntitlementQuery(), NullLogger<GenerateLiqPayCheckoutHandler>.Instance);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "booking-membership-1", 25000, "Ранкова практика", "https://cb", "https://ret"),
            CancellationToken.None));

        Assert.Equal("payment.order_already_settled", ex.Message);
        Assert.Null(await payments.FindByProviderOrderRefAsync(Tenant, "booking-membership-1", CancellationToken.None));
    }

    // #5891 — Monobank counterpart. Order.EnsureChargeable is the same domain-level guard on both rails;
    // this pins it against a Monobank regression specifically.
    [Fact]
    public async Task CreateMonobankInvoice_OnAMembershipTombstoneOrder_RefusesAtTheDomainLevel_NotOnlyInTheUI()
    {
        var payments = new FakePaymentRepository();
        var orders = new FakeOrderRepository();

        var tombstone = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), Client, "mono-booking-membership-1", amountDueKopecks: 0, "Booking", DateTimeOffset.UtcNow);
        await orders.AddAsync(tombstone, CancellationToken.None);

        var handler = new CreateMonobankInvoiceHandler(
            payments, Fakes.Orders(orders), new FakeMonobankApiClient(), new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "mono-booking-membership-1", 25000, "Ранкова практика", "https://wh", "https://ret"),
            CancellationToken.None));

        Assert.Equal("payment.order_already_settled", ex.Message);
        Assert.Null(await payments.FindByProviderOrderRefAsync(Tenant, "mono-booking-membership-1", CancellationToken.None));
    }

    // The control the refusal above is worthless without: the same repointed order, still OWING, must
    // charge normally under its new reference. A guard that refused both would read as "safe" and would
    // have left a student unable to pay for the class they moved to.
    [Fact]
    public async Task GenerateCheckout_OrderRepointedButStillUnpaid_ChargesUnderTheNewReference()
    {
        var payments = new FakePaymentRepository();
        var orders = new FakeOrderRepository();

        var order = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-old", 10000, "Membership", DateTimeOffset.UtcNow);
        await orders.AddAsync(order, CancellationToken.None);
        // An abandoned checkout on the original booking: Pending settles nothing.
        await payments.AddAsync(Payment.Create(Tenant, order.Id, Client, "order-old", 10000, "Membership"), CancellationToken.None);
        order.RepointSubject("order-new", 10000, "Membership", DateTimeOffset.UtcNow);

        var result = await new GenerateLiqPayCheckoutHandler(
                payments, new OrderProvisioner(orders), new FakeSignatureService(), new FakePaymentProviderCredentialResolver(), new FakeProEntitlementQuery(), NullLogger<GenerateLiqPayCheckoutHandler>.Instance)
            .HandleAsync(
                new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-new", 10000, "Membership", "https://cb", "https://ret"),
                CancellationToken.None);

        Assert.NotNull(result);
        Assert.NotNull(await payments.FindByProviderOrderRefAsync(Tenant, "order-new", CancellationToken.None));
    }

    // #5891 — Monobank counterpart of the repoint-still-unpaid control above.
    [Fact]
    public async Task CreateMonobankInvoice_OrderRepointedButStillUnpaid_ChargesUnderTheNewReference()
    {
        var payments = new FakePaymentRepository();
        var orders = new FakeOrderRepository();

        var order = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), Client, "mono-order-old", 10000, "Membership", DateTimeOffset.UtcNow);
        await orders.AddAsync(order, CancellationToken.None);
        // An abandoned checkout on the original booking: Pending settles nothing.
        await payments.AddAsync(Payment.Create(Tenant, order.Id, Client, "mono-order-old", 10000, "Membership", provider: PaymentProvider.Monobank), CancellationToken.None);
        order.RepointSubject("mono-order-new", 10000, "Membership", DateTimeOffset.UtcNow);

        var result = await new CreateMonobankInvoiceHandler(
                payments, Fakes.Orders(orders), new FakeMonobankApiClient(), new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery())
            .HandleAsync(
                new CreateMonobankInvoiceCommand(Tenant, Client, "mono-order-new", 10000, "Membership", "https://wh", "https://ret"),
                CancellationToken.None);

        Assert.NotNull(result);
        Assert.NotNull(await payments.FindByProviderOrderRefAsync(Tenant, "mono-order-new", CancellationToken.None));
    }

    [Fact]
    public async Task GenerateCheckout_DuplicateOrderId_Throws()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        var handler = new GenerateLiqPayCheckoutHandler(repo, Fakes.Orders(), sig, new FakePaymentProviderCredentialResolver(), new FakeProEntitlementQuery(), NullLogger<GenerateLiqPayCheckoutHandler>.Instance);
        await handler.HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-dup", 10000, "Plan", "https://cb", "https://ret"),
            CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-dup", 10000, "Plan", "https://cb", "https://ret"),
                CancellationToken.None));
    }

    // #4564 — DEC-094 rule 3/7, owner ruling 2026-08-27 (DEC-099): Pro prices EARNING online, not merely
    // holding a connection. A lapsed payee opening a BRAND-NEW obligation is refused with the connect
    // gate's own vocabulary (#4337's `platform.pro_required`), read off the ORDER PAYEE (rule 7) rather
    // than the tenant — a practitioner-owned connection (DEC-095) has no tenant to read.
    [Fact]
    public async Task GenerateCheckout_LapsedPayee_NewOrder_RefusesWithProRequired()
    {
        var handler = new GenerateLiqPayCheckoutHandler(
            new FakePaymentRepository(), Fakes.Orders(), new FakeSignatureService(),
            new FakePaymentProviderCredentialResolver(), new FakeProEntitlementQuery(isPro: false),
            NullLogger<GenerateLiqPayCheckoutHandler>.Instance);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-lapsed-new", 10000, "Class", "https://cb", "https://ret"),
                CancellationToken.None));
        Assert.Equal("platform.pro_required", ex.Message);
    }

    // Owner ruling (в): new checkouts refuse, but a booking whose order was already provisioned before the
    // lapse can still be paid — the client, not the lapsed subject, would otherwise be stranded. "Already
    // provisioned" is read off the ORDER's existence under this reference (OrderProvisioner.EnsureAsync is
    // idempotent by subject ref), not off a lapse timestamp: it is observable from the order alone and
    // needs no calendar lookup, matching the recommendation flowos-devops recorded on the issue.
    [Fact]
    public async Task GenerateCheckout_LapsedPayee_ExistingOrder_StillPayable()
    {
        var payments = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var order = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-lapsed-existing", 10000, "Class", DateTimeOffset.UtcNow);
        await orders.AddAsync(order, CancellationToken.None);

        var handler = new GenerateLiqPayCheckoutHandler(
            payments, new OrderProvisioner(orders), new FakeSignatureService(),
            new FakePaymentProviderCredentialResolver(), new FakeProEntitlementQuery(isPro: false),
            NullLogger<GenerateLiqPayCheckoutHandler>.Instance);

        var result = await handler.HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-lapsed-existing", 10000, "Class", "https://cb", "https://ret"),
            CancellationToken.None);

        Assert.NotEqual(Guid.Empty, result.PaymentId);
    }

    // The control: a real Pro payee opening a brand-new order is untouched by the gate — the refusal above
    // is about entitlement, not about order-existence, and this pins the two apart.
    [Fact]
    public async Task GenerateCheckout_ProPayee_NewOrder_Succeeds()
    {
        var handler = new GenerateLiqPayCheckoutHandler(
            new FakePaymentRepository(), Fakes.Orders(), new FakeSignatureService(),
            new FakePaymentProviderCredentialResolver(), new FakeProEntitlementQuery(isPro: true),
            NullLogger<GenerateLiqPayCheckoutHandler>.Instance);

        var result = await handler.HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-pro-new", 10000, "Class", "https://cb", "https://ret"),
            CancellationToken.None);

        Assert.NotEqual(Guid.Empty, result.PaymentId);
    }

    // ── ProcessLiqPayCallbackHandler ──────────────────────────────────────

    [Fact]
    public async Task ProcessCallback_ValidSignature_Success_CompletesPayment()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();

        var checkout = await new GenerateLiqPayCheckoutHandler(repo, Fakes.Orders(), sig, new FakePaymentProviderCredentialResolver(), new FakeProEntitlementQuery(), NullLogger<GenerateLiqPayCheckoutHandler>.Instance).HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-ok", 10000, "Plan", "https://cb", "https://ret"),
            CancellationToken.None);

        var dto = await new ProcessLiqPayCallbackHandler(repo, new FakeOrderRepository(), sig, new FakePaymentProviderCredentialResolver(), new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher()), Connections(), NullLogger<ProcessLiqPayCallbackHandler>.Instance).HandleAsync(
            new ProcessLiqPayCallbackCommand(Tenant, "data", "sig", "order-ok", "success", null),
            CancellationToken.None);

        Assert.Equal("Completed", dto.Status);
    }

    // #11072 — LiqPay's mask reaches the row on a settled charge: the two digits it discloses, nothing for a callback without one.
    [Theory]
    [InlineData("473118*50", "50")]
    [InlineData(null, null)]
    public async Task ProcessCallback_Success_KeepsTheDisclosedCardDigits_OnTheRow(string? mask, string? expected)
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        await new GenerateLiqPayCheckoutHandler(repo, Fakes.Orders(), sig, new FakePaymentProviderCredentialResolver(), new FakeProEntitlementQuery(), NullLogger<GenerateLiqPayCheckoutHandler>.Instance).HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-digits", 10000, "Plan", "https://cb", "https://ret"),
            CancellationToken.None);

        await new ProcessLiqPayCallbackHandler(repo, new FakeOrderRepository(), sig, new FakePaymentProviderCredentialResolver(), new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher()), Connections(), NullLogger<ProcessLiqPayCallbackHandler>.Instance).HandleAsync(
            new ProcessLiqPayCallbackCommand(Tenant, "data", "sig", "order-digits", "success", null, CardMask: mask),
            CancellationToken.None);

        var payment = await repo.FindByProviderOrderRefAsync(Tenant, "order-digits", CancellationToken.None);
        Assert.Equal(PaymentStatus.Completed, payment!.Status);
        Assert.Equal(expected, payment.CardLastDigits);
    }

    // #10937 B11 — `sandbox` is «a test payment, no money moved»: it settles nothing in production, and only where the environment allows it in a non-production one.
    [Theory]
    [InlineData(false, "Pending")]
    [InlineData(true, "Completed")]
    public async Task ProcessCallback_SandboxStatus_SettlesOnlyWhereThePolicyAllowsIt(bool allowSandbox, string expectedStatus)
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        await new GenerateLiqPayCheckoutHandler(repo, Fakes.Orders(), sig, new FakePaymentProviderCredentialResolver(), new FakeProEntitlementQuery(), NullLogger<GenerateLiqPayCheckoutHandler>.Instance).HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-sandbox", 10000, "Plan", "https://cb", "https://ret"),
            CancellationToken.None);

        var dto = await new ProcessLiqPayCallbackHandler(repo, new FakeOrderRepository(), sig, new FakePaymentProviderCredentialResolver(), new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher()),
            Connections(), NullLogger<ProcessLiqPayCallbackHandler>.Instance, new LiqPayCallbackPolicy(allowSandbox)).HandleAsync(
            new ProcessLiqPayCallbackCommand(Tenant, "data", "sig", "order-sandbox", "sandbox", null),
            CancellationToken.None);

        Assert.Equal(expectedStatus, dto.Status);
    }

    [Fact]
    public async Task ProcessCallback_InvalidSignature_Throws()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService { NextVerifyResult = false };

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ProcessLiqPayCallbackHandler(repo, new FakeOrderRepository(), sig, new FakePaymentProviderCredentialResolver(), new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher()), Connections(), NullLogger<ProcessLiqPayCallbackHandler>.Instance).HandleAsync(
                new ProcessLiqPayCallbackCommand(Tenant, "data", "bad_sig", "order-x", "success", null),
                CancellationToken.None));
    }

    [Fact]
    public async Task ProcessCallback_FailureStatus_MarksPaymentFailed()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        await new GenerateLiqPayCheckoutHandler(repo, Fakes.Orders(), sig, new FakePaymentProviderCredentialResolver(), new FakeProEntitlementQuery(), NullLogger<GenerateLiqPayCheckoutHandler>.Instance).HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-fail", 10000, "Plan", "https://cb", "https://ret"),
            CancellationToken.None);

        var dto = await new ProcessLiqPayCallbackHandler(repo, new FakeOrderRepository(), sig, new FakePaymentProviderCredentialResolver(), new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher()), Connections(), NullLogger<ProcessLiqPayCallbackHandler>.Instance).HandleAsync(
            new ProcessLiqPayCallbackCommand(Tenant, "data", "sig", "order-fail", "error", "3ds_verify"),
            CancellationToken.None);

        Assert.Equal("Failed", dto.Status);
    }

    [Fact]
    public async Task ProcessCallback_Duplicate_IsIdempotent()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        await new GenerateLiqPayCheckoutHandler(repo, Fakes.Orders(), sig, new FakePaymentProviderCredentialResolver(), new FakeProEntitlementQuery(), NullLogger<GenerateLiqPayCheckoutHandler>.Instance).HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-idem", 10000, "Plan", "https://cb", "https://ret"),
            CancellationToken.None);

        var handler = new ProcessLiqPayCallbackHandler(repo, new FakeOrderRepository(), sig, new FakePaymentProviderCredentialResolver(), new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher()), Connections(), NullLogger<ProcessLiqPayCallbackHandler>.Instance);
        var first = await handler.HandleAsync(
            new ProcessLiqPayCallbackCommand(Tenant, "data", "sig", "order-idem", "success", null), CancellationToken.None);
        var second = await handler.HandleAsync(
            new ProcessLiqPayCallbackCommand(Tenant, "data", "sig", "order-idem", "success", null), CancellationToken.None);

        Assert.Equal("Completed", first.Status);
        Assert.Equal("Completed", second.Status);
    }

    // #3699 — the booking was cancelled (and its Order voided) before the LiqPay callback for a Pending
    // checkout landed. The callback still proves money moved at the bank, so the payment must complete —
    // but against a closed order that money is owed back, the same bookkeeping a normal
    // cancellation-after-payment gets from PaymentRefundOwedOnBookingCancellationHandler.
    [Fact]
    public async Task ProcessCallback_OrderAlreadyVoided_CompletesThenMarksRefundOwed()
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var sig = new FakeSignatureService();
        await APendingLiqPayPaymentAsync(repo, sig, "order-voided-race", orders);

        var order = await orders.FindBySubjectRefAsync(Tenant, "order-voided-race", CancellationToken.None);
        var settlements = await repo.GetByOrderAsync(order!.Id, Tenant, CancellationToken.None);
        order.Void(settlements.Select(SettlementLine.From), "booking.cancelled", DateTimeOffset.UtcNow);
        await orders.SaveChangesAsync(CancellationToken.None);

        var dto = await LiqPayCallback(repo, sig, Connections(), orders).HandleAsync(
            new ProcessLiqPayCallbackCommand(Tenant, "data", "sig", "order-voided-race", "success", null),
            CancellationToken.None);

        Assert.Equal(nameof(PaymentStatus.RefundOwed), dto.Status);
    }

    // #5886 — the LiqPay mirror of ProcessMonobankCallback_SuccessAfterFailure_MovesPaymentToRefundOwedInsteadOfSwallowingIt.
    // Before this fix, ProcessLiqPayCallbackHandler's IsSettleable guard silently discarded this callback —
    // no event, no status change, no log line — the "mirror gap" the bug names.
    [Fact]
    public async Task ProcessCallback_SuccessAfterTheGraceLapsed_MovesPaymentToRefundOwedInsteadOfSwallowingIt()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        await ARefusedLiqPayPaymentAsync(repo, "order-liqpay-race");

        var afterFailure = await repo.FindByProviderOrderRefAsync(Tenant, "order-liqpay-race", CancellationToken.None);
        Assert.Equal(PaymentStatus.Failed, afterFailure!.Status);
        afterFailure.LapseAfterFailure(new DateTimeOffset(2026, 11, 19, 12, 0, 0, TimeSpan.Zero));

        // The genuine, fresher settlement arrives second.
        var dto = await LiqPayCallback(repo, sig, Connections()).HandleAsync(
            new ProcessLiqPayCallbackCommand(Tenant, "data", "sig", "order-liqpay-race", "success", null),
            CancellationToken.None);

        Assert.Equal(nameof(PaymentStatus.RefundOwed), dto.Status);

        var payment = await repo.FindByProviderOrderRefAsync(Tenant, "order-liqpay-race", CancellationToken.None);
        Assert.Equal(PaymentStatus.RefundOwed, payment!.Status);
        Assert.Equal(RefundOwedReason.LateSettlementAfterFailure, payment.RefundReason);
        Assert.NotNull(payment.CompletedAt); // the charge genuinely completed — kept, not discarded
        Assert.NotNull(payment.RefundOwedAt);
        Assert.Single(payment.DomainEvents.OfType<LiqPayPaymentSettledAfterFailure>());
    }

    // #10908 — a success inside the failure grace window completes the payment and runs the ordinary tail (here: no voided order).
    [Fact]
    public async Task ProcessCallback_SuccessInsideTheGrace_CompletesThePayment()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        await ARefusedLiqPayPaymentAsync(repo, "order-liqpay-grace");

        var dto = await LiqPayCallback(repo, sig, Connections()).HandleAsync(
            new ProcessLiqPayCallbackCommand(Tenant, "data", "sig", "order-liqpay-grace", "success", null),
            CancellationToken.None);

        Assert.Equal(nameof(PaymentStatus.Completed), dto.Status);
        var payment = await repo.FindByProviderOrderRefAsync(Tenant, "order-liqpay-grace", CancellationToken.None);
        Assert.Equal(PaymentStatus.Completed, payment!.Status);
        Assert.Empty(payment.DomainEvents.OfType<LiqPayPaymentSettledAfterFailure>());
    }

    // #10908 — the in-grace success runs the ORDINARY tail, so the guards of the ordinary path still apply to it: an order voided in between ends RefundOwed with its own reason,
    // and a reported amount that differs from the row is flagged.
    [Fact]
    public async Task ProcessCallback_SuccessInsideTheGrace_OnAVoidedOrder_EndsRefundOwed()
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var sig = new FakeSignatureService();
        await APendingLiqPayPaymentAsync(repo, sig, "order-grace-voided", orders);
        await LiqPayCallback(repo, sig, Connections(), orders).HandleAsync(
            new ProcessLiqPayCallbackCommand(Tenant, "{}", "sig", "order-grace-voided", "failure", "card_declined"), CancellationToken.None);

        var order = await orders.FindBySubjectRefAsync(Tenant, "order-grace-voided", CancellationToken.None);
        var settlements = await repo.GetByOrderAsync(order!.Id, Tenant, CancellationToken.None);
        order.Void(settlements.Select(SettlementLine.From), "booking.cancelled", new DateTimeOffset(2026, 11, 19, 12, 0, 0, TimeSpan.Zero));
        await orders.SaveChangesAsync(CancellationToken.None);

        await LiqPayCallback(repo, sig, Connections(), orders).HandleAsync(
            new ProcessLiqPayCallbackCommand(Tenant, "data", "sig", "order-grace-voided", "success", null), CancellationToken.None);

        var payment = await repo.FindByProviderOrderRefAsync(Tenant, "order-grace-voided", CancellationToken.None);
        Assert.Equal(PaymentStatus.RefundOwed, payment!.Status);
        Assert.Equal(RefundOwedReason.SettledAfterOrderVoided, payment.RefundReason);
        Assert.Single(payment.DomainEvents.OfType<PaymentCompleted>());
    }

    [Fact]
    public async Task ProcessCallback_SuccessInsideTheGrace_WithADifferentReportedAmount_IsFlagged()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        await ARefusedLiqPayPaymentAsync(repo, "order-grace-amount");

        await LiqPayCallback(repo, sig, Connections()).HandleAsync(
            new ProcessLiqPayCallbackCommand(Tenant, "data", "sig", "order-grace-amount", "success", null, ReportedAmountKopecks: 9000L), CancellationToken.None);

        var payment = await repo.FindByProviderOrderRefAsync(Tenant, "order-grace-amount", CancellationToken.None);
        Assert.Equal(PaymentStatus.RefundOwed, payment!.Status);
        Assert.Equal(RefundOwedReason.AmountMismatch, payment.RefundReason);
    }

    [Fact]
    public async Task ProcessCallback_SuccessInsideTheGrace_DeliveredTwice_CompletesOnce()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        await ARefusedLiqPayPaymentAsync(repo, "order-grace-twice");
        var handler = LiqPayCallback(repo, sig, Connections());
        var success = new ProcessLiqPayCallbackCommand(Tenant, "data", "sig", "order-grace-twice", "success", null);

        await handler.HandleAsync(success, CancellationToken.None);
        await handler.HandleAsync(success, CancellationToken.None);

        var payment = await repo.FindByProviderOrderRefAsync(Tenant, "order-grace-twice", CancellationToken.None);
        Assert.Equal(PaymentStatus.Completed, payment!.Status);
        Assert.Single(payment.DomainEvents.OfType<PaymentCompleted>());
    }

    // #5890 — `reversed` after Completed used to hit the IsSettleable guard and vanish.
    [Fact]
    public async Task ProcessCallback_ReversedAfterCompleted_RecordsRefunded()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        await APendingLiqPayPaymentAsync(repo, sig, "order-liqpay-rev");
        var handler = LiqPayCallback(repo, sig, Connections());
        await handler.HandleAsync(new ProcessLiqPayCallbackCommand(Tenant, "{}", "sig", "order-liqpay-rev", "success", null), CancellationToken.None);

        var dto = await handler.HandleAsync(new ProcessLiqPayCallbackCommand(Tenant, "{}", "sig", "order-liqpay-rev", "reversed", null), CancellationToken.None);

        Assert.Equal(nameof(PaymentStatus.Refunded), dto.Status);
        var payment = await repo.FindByProviderOrderRefAsync(Tenant, "order-liqpay-rev", CancellationToken.None);
        Assert.Equal(RefundSource.ReportedByProvider, payment!.RefundSourceKind);
    }

    [Fact]
    public async Task ProcessMonobankCallback_ReversedAfterCompleted_RecordsRefunded()
    {
        var repo = new FakePaymentRepository();
        var api = new FakeMonobankApiClient { InvoiceId = "inv_revd" };
        var orderRepo = new FakeOrderRepository();
        await new CreateMonobankInvoiceHandler(repo, Fakes.Orders(orderRepo), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "cb-revd", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);

        var sig = new FakeMonobankSignatureService();
        var saveStoredPaymentMethod = new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher());
        var handler = new ProcessMonobankCallbackHandler(repo, orderRepo, new FakePaymentProviderCredentialResolver(), sig, saveStoredPaymentMethod, new FakeQueuedMonobankCallbackRepository(), new FakeCredentialEncryptionService(), NullLogger<ProcessMonobankCallbackHandler>.Instance);
        await handler.HandleAsync(new ProcessMonobankCallbackCommand("inv_revd", "success", null, "{}", "sig"), CancellationToken.None);
        await handler.HandleAsync(new ProcessMonobankCallbackCommand("inv_revd", "reversed", null, "{}", "sig"), CancellationToken.None);

        var payment = await repo.FindByMonobankInvoiceIdAsync(new MonobankInvoiceId("inv_revd"), CancellationToken.None);
        Assert.Equal(PaymentStatus.Refunded, payment!.Status);
        Assert.Equal(RefundSource.ReportedByProvider, payment.RefundSourceKind);
    }

    // #12367 — `reversed` that carries a part of the charge as its returned sum is not the whole charge leaving.
    [Theory]
    [InlineData(true, PaymentStatus.Completed)]
    [InlineData(false, PaymentStatus.Refunded)]
    public async Task ProcessCallback_ReversedWithARefundAmount_IsRefundedOnlyWhenTheWholeChargeWentBack(bool part, PaymentStatus expected)
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        await APendingLiqPayPaymentAsync(repo, sig, "order-liqpay-part");
        var handler = LiqPayCallback(repo, sig, Connections());
        await handler.HandleAsync(new ProcessLiqPayCallbackCommand(Tenant, "{}", "sig", "order-liqpay-part", "success", null), CancellationToken.None);
        var charged = (await repo.FindByProviderOrderRefAsync(Tenant, "order-liqpay-part", CancellationToken.None))!.AmountKopecks;
        var returned = part ? charged / 2 : charged;
        var json = $$"""{"order_id":"order-liqpay-part","status":"reversed","refund_amount":{{(returned / 100m).ToString(System.Globalization.CultureInfo.InvariantCulture)}}}""";
        var data = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(json));

        await handler.HandleAsync(new ProcessLiqPayCallbackCommand(Tenant, data, "sig", "order-liqpay-part", "reversed", null), CancellationToken.None);

        var payment = await repo.FindByProviderOrderRefAsync(Tenant, "order-liqpay-part", CancellationToken.None);
        Assert.Equal(expected, payment!.Status);
    }

    [Theory]
    [InlineData("""{"cancelList":[{"status":"success","amount":4000}]}""", PaymentStatus.Completed)]
    [InlineData("""{"cancelList":[{"status":"success","amount":4000},{"status":"success","amount":6000}]}""", PaymentStatus.Refunded)]
    [InlineData("""{"cancelList":[{"status":"processing","amount":4000}]}""", PaymentStatus.Refunded)]
    [InlineData("{}", PaymentStatus.Refunded)]
    public async Task ProcessMonobankCallback_Reversed_IsRefundedOnlyWhenTheCancelListReturnsTheWholeCharge(string reversedBody, PaymentStatus expected)
    {
        var repo = new FakePaymentRepository();
        var api = new FakeMonobankApiClient { InvoiceId = "inv_part" };
        var orderRepo = new FakeOrderRepository();
        await new CreateMonobankInvoiceHandler(repo, Fakes.Orders(orderRepo), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "cb-part", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);
        var sig = new FakeMonobankSignatureService();
        var saveStoredPaymentMethod = new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher());
        var handler = new ProcessMonobankCallbackHandler(repo, orderRepo, new FakePaymentProviderCredentialResolver(), sig, saveStoredPaymentMethod, new FakeQueuedMonobankCallbackRepository(), new FakeCredentialEncryptionService(), NullLogger<ProcessMonobankCallbackHandler>.Instance);
        await handler.HandleAsync(new ProcessMonobankCallbackCommand("inv_part", "success", null, "{}", "sig"), CancellationToken.None);

        await handler.HandleAsync(new ProcessMonobankCallbackCommand("inv_part", "reversed", null, reversedBody, "sig"), CancellationToken.None);

        var payment = await repo.FindByMonobankInvoiceIdAsync(new MonobankInvoiceId("inv_part"), CancellationToken.None);
        Assert.Equal(expected, payment!.Status);
    }

    // #12365 — the provider took the money on top of the cash the host accepted: the online sum is owed back on its own row, the cash receipt on another.
    [Fact]
    public async Task ProcessCallback_SuccessAfterTheHostAcceptedByHand_RecordsBothSums_Once()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        await APendingLiqPayPaymentAsync(repo, sig, "order-liqpay-twice");
        var payment = await repo.FindByProviderOrderRefAsync(Tenant, "order-liqpay-twice", CancellationToken.None);
        payment!.Accept("cash", DateTimeOffset.UnixEpoch);
        var handler = LiqPayCallback(repo, sig, Connections());
        var success = new ProcessLiqPayCallbackCommand(Tenant, "{}", "sig", "order-liqpay-twice", "success", null);

        await handler.HandleAsync(success, CancellationToken.None);
        await handler.HandleAsync(success, CancellationToken.None);

        var rows = await repo.GetByOrderAsync(payment.OrderId, Tenant, CancellationToken.None);
        Assert.Equal(2, rows.Count);
        Assert.Equal((PaymentStatus.RefundOwed, RefundOwedReason.PaidTwice), (payment.Status, payment.RefundReason));
        var cash = Assert.Single(rows, r => r.Kind is SettlementKind.Cash);
        Assert.Equal((PaymentStatus.Accepted, "cash", payment.AmountKopecks), (cash.Status, cash.AcceptedMethod, cash.AmountKopecks));
        // Every consumer reads the subject from the reference: a returned cash row must still be recognised as this booking, gift or order.
        Assert.Equal("order-liqpay-twice", LiqPayAttemptReference.SubjectRefOf(cash.ProviderOrderRef));
    }

    // #12365 — `reversed` returns the online sum, never the cash receipt.
    [Theory]
    [InlineData("reversed")]
    public async Task ProcessCallback_AfterTheHostAcceptedByHand_LeavesTheReceiptAlone(string status)
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        await APendingLiqPayPaymentAsync(repo, sig, "order-liqpay-hand");
        var payment = await repo.FindByProviderOrderRefAsync(Tenant, "order-liqpay-hand", CancellationToken.None);
        payment!.Accept("cash", DateTimeOffset.UnixEpoch);

        var dto = await LiqPayCallback(repo, sig, Connections()).HandleAsync(
            new ProcessLiqPayCallbackCommand(Tenant, "{}", "sig", "order-liqpay-hand", status, null), CancellationToken.None);

        Assert.Equal(nameof(PaymentStatus.Accepted), dto.Status);
        Assert.Null(payment.RefundedAt);
    }

    [Theory]
    [InlineData("success", PaymentStatus.RefundOwed, 2)]
    [InlineData("reversed", PaymentStatus.Accepted, 1)]
    public async Task ProcessMonobankCallback_AfterTheHostAcceptedByHand_KeepsTheReceipt(string status, PaymentStatus online, int expectedRows)
    {
        var repo = new FakePaymentRepository();
        var api = new FakeMonobankApiClient { InvoiceId = "inv_hand" };
        var orderRepo = new FakeOrderRepository();
        await new CreateMonobankInvoiceHandler(repo, Fakes.Orders(orderRepo), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "cb-hand", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);
        var payment = await repo.FindByMonobankInvoiceIdAsync(new MonobankInvoiceId("inv_hand"), CancellationToken.None);
        payment!.Accept("pos", DateTimeOffset.UnixEpoch);

        var saveStoredPaymentMethod = new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher());
        await new ProcessMonobankCallbackHandler(repo, orderRepo, new FakePaymentProviderCredentialResolver(), new FakeMonobankSignatureService(), saveStoredPaymentMethod, new FakeQueuedMonobankCallbackRepository(), new FakeCredentialEncryptionService(), NullLogger<ProcessMonobankCallbackHandler>.Instance)
            .HandleAsync(new ProcessMonobankCallbackCommand("inv_hand", status, null, "{}", "sig"), CancellationToken.None);

        var rows = await repo.GetByOrderAsync(payment.OrderId, Tenant, CancellationToken.None);
        Assert.Equal(expectedRows, rows.Count);
        Assert.Equal(online, payment.Status);
        Assert.Single(rows, r => r.Status is PaymentStatus.Accepted && r.AcceptedMethod == "pos");
    }

    // #5901 — the anonymous callback must not 500 when the payee's credential cannot be resolved; the
    // callback is ignored and the payment reported as it stands.
    [Fact]
    public async Task ProcessCallback_PayeeCredentialUnresolvable_IsIgnoredNotThrown()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        await APendingLiqPayPaymentAsync(repo, sig, "order-disconnected");
        var resolver = new FakePaymentProviderCredentialResolver { Refusal = new InvalidOperationException("payment.provider_not_connected") };

        var dto = await new ProcessLiqPayCallbackHandler(repo, new FakeOrderRepository(), sig, resolver,
            new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher()),
            Connections(), NullLogger<ProcessLiqPayCallbackHandler>.Instance).HandleAsync(
            new ProcessLiqPayCallbackCommand(Tenant, "data", "sig", "order-disconnected", "success", null),
            CancellationToken.None);

        Assert.Equal(nameof(PaymentStatus.Pending), dto.Status);
        var payment = await repo.FindByProviderOrderRefAsync(Tenant, "order-disconnected", CancellationToken.None);
        Assert.Equal(PaymentStatus.Pending, payment!.Status);
    }

    // #10937 B6 — the callback that cannot be verified NOW is held, not forgotten: a real success used to be lost and the row expired after 24 h with the money taken.
    [Fact]
    public async Task ProcessCallback_PayeeCredentialUnresolvable_IsQueuedOnceAndEncrypted()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        await APendingLiqPayPaymentAsync(repo, sig, "order-queued");
        var queue = new FakeQueuedLiqPayCallbackRepository();
        var handler = QueueingLiqPayCallback(repo, sig, new FakePaymentProviderCredentialResolver { Refusal = new InvalidOperationException("payment.provider_not_connected") }, queue);
        var data = LiqPayData("order-queued", "success");

        var first = await handler.HandleAsync(new ProcessLiqPayCallbackCommand(Tenant, data, "sig", "order-queued", "success", null), CancellationToken.None);
        await handler.HandleAsync(new ProcessLiqPayCallbackCommand(Tenant, data, "sig", "order-queued", "success", null), CancellationToken.None);

        Assert.Equal(nameof(PaymentStatus.Pending), first.Status);
        var held = Assert.Single(queue.All);
        Assert.Equal("order-queued", held.ProviderOrderRef);
        Assert.Equal(QueuedCallbackStatus.Pending, held.Status);
        Assert.StartsWith("enc:", held.DataCipherText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProcessCallback_PayeeCredentialUnresolvable_HoldsAtMostTheCapOfDistinctBodies()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        await APendingLiqPayPaymentAsync(repo, sig, "order-flood");
        var queue = new FakeQueuedLiqPayCallbackRepository();
        var handler = QueueingLiqPayCallback(repo, sig, new FakePaymentProviderCredentialResolver { Refusal = new InvalidOperationException("payment.provider_not_connected") }, queue);

        for (var i = 0; i < QueuedLiqPayCallback.MaxPerOrderRef + 3; i++)
            await handler.HandleAsync(
                new ProcessLiqPayCallbackCommand(Tenant, LiqPayData("order-flood", "processing") + new string('A', i * 4), "sig", "order-flood", "processing", null),
                CancellationToken.None);

        Assert.Equal(QueuedLiqPayCallback.MaxPerOrderRef, queue.All.Count);
    }

    [Fact]
    public async Task ReplayQueuedLiqPayCallbacks_AfterTheCredentialResolves_AppliesTheSettlementAndDiscardsTheBody()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        await APendingLiqPayPaymentAsync(repo, sig, "order-replay");
        var queue = new FakeQueuedLiqPayCallbackRepository();
        var resolver = new FakePaymentProviderCredentialResolver { Refusal = new InvalidOperationException("payment.provider_not_connected") };
        var live = QueueingLiqPayCallback(repo, sig, resolver, queue);
        await live.HandleAsync(new ProcessLiqPayCallbackCommand(Tenant, LiqPayData("order-replay", "success"), "sig", "order-replay", "success", null), CancellationToken.None);
        var replay = ReplayHandler(repo, sig, resolver, queue, live);
        var now = QueueAnchor.AddMinutes(15);

        Assert.Equal(0, await replay.HandleAsync(new ReplayQueuedLiqPayCallbacksCommand(now, TimeSpan.FromHours(25)), CancellationToken.None));
        Assert.Equal(QueuedCallbackStatus.Pending, Assert.Single(queue.All).Status);

        resolver.Refusal = null;
        var replayed = await replay.HandleAsync(new ReplayQueuedLiqPayCallbacksCommand(now, TimeSpan.FromHours(25)), CancellationToken.None);

        Assert.Equal(1, replayed);
        var payment = await repo.FindByProviderOrderRefAsync(Tenant, "order-replay", CancellationToken.None);
        Assert.Equal(PaymentStatus.Completed, payment!.Status);
        var row = Assert.Single(queue.All);
        Assert.Equal(QueuedCallbackStatus.Replayed, row.Status);
        Assert.Equal(string.Empty, row.DataCipherText);
        Assert.Equal(string.Empty, row.Signature);
    }

    // #12366 — a word that lost every save is the only copy there is: the live path queues it, the replay keeps it until the ledger holds it.
    [Fact]
    public async Task ProcessCallback_ThatLosesTheRaceTwice_IsQueued_AndTheReplayKeepsItUntilItApplies()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        await APendingLiqPayPaymentAsync(repo, sig, "order-lost-twice");
        var queue = new FakeQueuedLiqPayCallbackRepository();
        var resolver = new FakePaymentProviderCredentialResolver();
        var live = QueueingLiqPayCallback(repo, sig, resolver, queue);
        repo.AlwaysLoseTheConcurrencyRace = true;

        await live.HandleAsync(
            new ProcessLiqPayCallbackCommand(Tenant, LiqPayData("order-lost-twice", "success"), "sig", "order-lost-twice", "success", null), CancellationToken.None);

        Assert.Equal(QueuedCallbackStatus.Pending, Assert.Single(queue.All).Status);
    }

    [Fact]
    public async Task ReplayQueuedLiqPayCallbacks_ThatCannotSave_LeavesTheEntryPending()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        await APendingLiqPayPaymentAsync(repo, sig, "order-replay-lost");
        var queue = new FakeQueuedLiqPayCallbackRepository();
        var resolver = new FakePaymentProviderCredentialResolver { Refusal = new InvalidOperationException("payment.provider_not_connected") };
        var live = QueueingLiqPayCallback(repo, sig, resolver, queue);
        await live.HandleAsync(
            new ProcessLiqPayCallbackCommand(Tenant, LiqPayData("order-replay-lost", "success"), "sig", "order-replay-lost", "success", null), CancellationToken.None);
        resolver.Refusal = null;
        repo.AlwaysLoseTheConcurrencyRace = true;

        var replayed = await ReplayHandler(repo, sig, resolver, queue, live)
            .HandleAsync(new ReplayQueuedLiqPayCallbacksCommand(QueueAnchor.AddMinutes(15), TimeSpan.FromHours(25)), CancellationToken.None);

        Assert.Equal(0, replayed);
        Assert.Equal(QueuedCallbackStatus.Pending, Assert.Single(queue.All).Status);
    }

    [Fact]
    public async Task ReplayQueuedLiqPayCallbacks_ASignatureThatNoLongerVerifies_IsDiscardedNotApplied()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        await APendingLiqPayPaymentAsync(repo, sig, "order-tampered");
        var queue = new FakeQueuedLiqPayCallbackRepository();
        var resolver = new FakePaymentProviderCredentialResolver { Refusal = new InvalidOperationException("payment.provider_not_connected") };
        var live = QueueingLiqPayCallback(repo, sig, resolver, queue);
        await live.HandleAsync(new ProcessLiqPayCallbackCommand(Tenant, LiqPayData("order-tampered", "success"), "sig", "order-tampered", "success", null), CancellationToken.None);
        resolver.Refusal = null;
        sig.NextVerifyResult = false;

        var replayed = await ReplayHandler(repo, sig, resolver, queue, live)
            .HandleAsync(new ReplayQueuedLiqPayCallbacksCommand(QueueAnchor.AddMinutes(15), TimeSpan.FromHours(25)), CancellationToken.None);

        Assert.Equal(0, replayed);
        Assert.Equal(QueuedCallbackStatus.VerificationFailed, Assert.Single(queue.All).Status);
        var payment = await repo.FindByProviderOrderRefAsync(Tenant, "order-tampered", CancellationToken.None);
        Assert.Equal(PaymentStatus.Pending, payment!.Status);
    }

    [Fact]
    public async Task ReplayQueuedLiqPayCallbacks_PastMaxAgeWithTheCredentialStillGone_ExpiresTheEntry()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        await APendingLiqPayPaymentAsync(repo, sig, "order-departed");
        var queue = new FakeQueuedLiqPayCallbackRepository();
        var resolver = new FakePaymentProviderCredentialResolver { Refusal = new InvalidOperationException("payment.provider_not_connected") };
        var live = QueueingLiqPayCallback(repo, sig, resolver, queue);
        await live.HandleAsync(new ProcessLiqPayCallbackCommand(Tenant, LiqPayData("order-departed", "success"), "sig", "order-departed", "success", null), CancellationToken.None);

        var replayed = await ReplayHandler(repo, sig, resolver, queue, live)
            .HandleAsync(new ReplayQueuedLiqPayCallbacksCommand(QueueAnchor.AddHours(26), TimeSpan.FromHours(25)), CancellationToken.None);

        Assert.Equal(0, replayed);
        Assert.Equal(QueuedCallbackStatus.Expired, Assert.Single(queue.All).Status);
    }

    private static async Task<(IPaymentRepository Repo, Payment Charge, Payment Attempt)> AnUnconfirmedLiqPayRefundAsync(long attemptKopecks = 10000)
    {
        var repo = new FakePaymentRepository();
        var order = await AStudioOrderAsync();
        var charge = Payment.Create(Tenant, order, PaymentClientId.ForCrmClient(Guid.NewGuid()), $"order-{Guid.NewGuid():N}", 10000, "Class", provider: PaymentProvider.LiqPay);
        charge.MarkCompleted("callback", QueueAnchor);
        charge.MarkRefundOwed(RefundOwedReason.BookingCancelled, QueueAnchor);
        var attempt = Payment.CreateRefundAttempt(Tenant, order, charge, attemptKopecks, $"{charge.ProviderOrderRef}:refund:{Guid.NewGuid():N}", "host_settled", QueueAnchor);
        attempt.MarkRefundUnconfirmed(QueueAnchor.AddHours(25));
        await repo.AddAsync(charge, CancellationToken.None);
        await repo.AddAsync(attempt, CancellationToken.None);
        return (repo, charge, attempt);
    }

    // #12064 — the handler reads the attempt's order to check the payee (INV-PAY-040); these attempts hang on a studio order of Tenant.
    private static readonly IOrderRepository ResolveOrders = new FakeOrderRepository();

    private static async Task<OrderId> AStudioOrderAsync()
    {
        var order = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), PaymentClientId.ForCrmClient(Guid.NewGuid()), $"booking-{Guid.NewGuid():N}", 10000, "Class", QueueAnchor);
        await ResolveOrders.AddAsync(order, CancellationToken.None);
        return order.Id;
    }

    private static ResolveUnconfirmedRefundHandler ResolveUnconfirmed(IPaymentRepository repo) =>
        new(repo, ResolveOrders, new FixedClock(QueueAnchor.AddHours(30)), NullLogger<ResolveUnconfirmedRefundHandler>.Instance);

    // #10937 layer 7 — «Повернення пройшло»: the attempt is recorded as made by this person and the fully refunded charge becomes Refunded.
    [Fact]
    public async Task ResolveUnconfirmedRefund_RefundMade_CompletesTheAttempt_AndRefundsTheCharge()
    {
        var (repo, charge, attempt) = await AnUnconfirmedLiqPayRefundAsync();

        await ResolveUnconfirmed(repo).HandleAsync(new ResolveUnconfirmedRefundCommand(Tenant, ConnectionOwner.Studio(Tenant), attempt.Id, RefundMade: true, "actor-1"), CancellationToken.None);

        Assert.Equal(PaymentStatus.Completed, attempt.Status);
        Assert.Equal("actor-1", attempt.RefundActorId);
        Assert.Equal(PaymentStatus.Refunded, charge.Status);
    }

    // #12415 (D52-X72) — «Повернення пройшло» records what the bank returned: less leaves the rest owed, all of it or more settles the charge.
    [Theory]
    [InlineData(10000L, 8000L, false)]
    [InlineData(4000L, 10000L, true)]
    [InlineData(10000L, 10500L, true)]
    public async Task ResolveUnconfirmedRefund_WhereTheBankNamedAnotherAmount_RecordsTheBanks(long asked, long reported, bool refunded)
    {
        var (repo, charge, attempt) = await AnUnconfirmedLiqPayRefundAsync(attemptKopecks: asked);
        attempt.RecordReportedRefundAmount(reported, DateTimeOffset.UnixEpoch);

        Assert.Equal(Math.Max(0, 10000 - reported), RefundLedger.LeftAfterRecording(charge, [charge, attempt], reported));
        await ResolveUnconfirmed(repo).HandleAsync(new ResolveUnconfirmedRefundCommand(Tenant, ConnectionOwner.Studio(Tenant), attempt.Id, RefundMade: true, "actor-1"), CancellationToken.None);

        Assert.Equal(reported, attempt.AmountKopecks);
        Assert.Equal(asked, attempt.AskedRefundKopecks);
        Assert.Equal(refunded ? PaymentStatus.Refunded : PaymentStatus.RefundOwed, charge.Status);
    }

    [Fact]
    public async Task ResolveUnconfirmedRefund_RefundNotMade_KeepsTheAskedAmount_ThoughTheBankNamedAnother()
    {
        var (repo, _, attempt) = await AnUnconfirmedLiqPayRefundAsync();
        attempt.RecordReportedRefundAmount(8000, DateTimeOffset.UnixEpoch);

        await ResolveUnconfirmed(repo).HandleAsync(new ResolveUnconfirmedRefundCommand(Tenant, ConnectionOwner.Studio(Tenant), attempt.Id, RefundMade: false, "actor-1"), CancellationToken.None);

        Assert.Equal(10000, attempt.AmountKopecks);
        Assert.Null(attempt.AskedRefundKopecks);
    }

    [Fact]
    public async Task ResolveUnconfirmedRefund_RefundMadeForPartOfTheCharge_LeavesTheChargeOwed()
    {
        var (repo, charge, attempt) = await AnUnconfirmedLiqPayRefundAsync(attemptKopecks: 4000);

        await ResolveUnconfirmed(repo).HandleAsync(new ResolveUnconfirmedRefundCommand(Tenant, ConnectionOwner.Studio(Tenant), attempt.Id, RefundMade: true, "actor-1"), CancellationToken.None);

        Assert.Equal(PaymentStatus.Completed, attempt.Status);
        Assert.Equal(PaymentStatus.RefundOwed, charge.Status);
    }

    // «Не пройшло»: the attempt fails, the charge stays owed and the usual «Повернути» is available again (its pending-refund slot is free).
    [Fact]
    public async Task ResolveUnconfirmedRefund_RefundNotMade_FailsTheAttempt_AndKeepsTheChargeOwed()
    {
        var (repo, charge, attempt) = await AnUnconfirmedLiqPayRefundAsync();

        await ResolveUnconfirmed(repo).HandleAsync(new ResolveUnconfirmedRefundCommand(Tenant, ConnectionOwner.Studio(Tenant), attempt.Id, RefundMade: false, "actor-1"), CancellationToken.None);

        Assert.Equal(PaymentStatus.RefundFailed, attempt.Status);
        Assert.Equal(Payment.HostReportedNotMadeCode, attempt.FailureCode);
        Assert.Equal("actor-1", attempt.RefundActorId);
        Assert.Equal(PaymentStatus.RefundOwed, charge.Status);
    }

    [Fact]
    public async Task ResolveUnconfirmedRefund_ForAnAttemptNotFlaggedUnconfirmed_IsRefused_AndChangesNothing()
    {
        var repo = new FakePaymentRepository();
        var order = await AStudioOrderAsync();
        var charge = Payment.Create(Tenant, order, PaymentClientId.ForCrmClient(Guid.NewGuid()), $"order-{Guid.NewGuid():N}", 10000, "Class", provider: PaymentProvider.LiqPay);
        charge.MarkCompleted("callback", QueueAnchor);
        charge.MarkRefundOwed(RefundOwedReason.BookingCancelled, QueueAnchor);
        var attempt = Payment.CreateRefundAttempt(Tenant, order, charge, 10000, $"{charge.ProviderOrderRef}:refund:a", "host_settled", QueueAnchor);
        await repo.AddAsync(charge, CancellationToken.None);
        await repo.AddAsync(attempt, CancellationToken.None);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => ResolveUnconfirmed(repo)
            .HandleAsync(new ResolveUnconfirmedRefundCommand(Tenant, ConnectionOwner.Studio(Tenant), attempt.Id, RefundMade: true, "actor-1"), CancellationToken.None));

        Assert.Equal("payment.invalid_transition", error.Message);
        Assert.Equal(PaymentStatus.Pending, attempt.Status);
        Assert.Equal(PaymentStatus.RefundOwed, charge.Status);
    }

    // #10905 (audit B7) — LiqPay sends `err_code: ""` for some failures; `??` let the blank through and MarkFailed threw on an anonymous endpoint, so LiqPay retried the 500 forever.
    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task ProcessCallback_FailureWithABlankErrCode_MarksFailedWithTheGenericCode(string errCode)
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        await APendingLiqPayPaymentAsync(repo, sig, "order-blank-err");

        var dto = await LiqPayCallback(repo, sig, Connections()).HandleAsync(
            new ProcessLiqPayCallbackCommand(Tenant, "data", "sig", "order-blank-err", "failure", errCode),
            CancellationToken.None);

        Assert.Equal(nameof(PaymentStatus.Failed), dto.Status);
        var payment = await repo.FindByProviderOrderRefAsync(Tenant, "order-blank-err", CancellationToken.None);
        Assert.Equal("payment.provider_failed", payment!.FailureCode);
    }

    // #10905 (audit B8) — an unknown order reference with an unresolvable credential escaped as the resolver's own exception, a 500 on the anonymous endpoint; it is refused like an unsigned callback.
    [Fact]
    public async Task ProcessCallback_UnknownPaymentAndUnresolvableCredential_IsRefusedAsUnverifiable()
    {
        var repo = new FakePaymentRepository();
        var resolver = new FakePaymentProviderCredentialResolver { Refusal = new InvalidOperationException("payment.provider_not_connected") };

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => new ProcessLiqPayCallbackHandler(repo, new FakeOrderRepository(), new FakeSignatureService(), resolver,
            new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher()),
            Connections(), NullLogger<ProcessLiqPayCallbackHandler>.Instance).HandleAsync(
            new ProcessLiqPayCallbackCommand(Tenant, "data", "sig", "order-nobody-knows", "success", null),
            CancellationToken.None));

        Assert.Equal("payment.invalid_signature", error.Message);
    }

    // #5889 — a callback that reports a different amount than the row was minted for is not recorded as a
    // clean completion, on either rail; a callback that reports the same amount, or none, is unaffected.
    [Theory]
    [InlineData(9000L, true)]
    [InlineData(11000L, true)]
    [InlineData(10000L, false)]
    [InlineData(null, false)]
    public async Task ProcessCallback_ReportedAmountDiffersFromRow_FlagsAmountMismatch(long? reported, bool flagged)
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        await APendingLiqPayPaymentAsync(repo, sig, "order-amount");

        await LiqPayCallback(repo, sig, Connections()).HandleAsync(
            new ProcessLiqPayCallbackCommand(Tenant, "data", "sig", "order-amount", "success", null, ReportedAmountKopecks: reported),
            CancellationToken.None);

        var payment = await repo.FindByProviderOrderRefAsync(Tenant, "order-amount", CancellationToken.None);
        Assert.Equal(flagged ? PaymentStatus.RefundOwed : PaymentStatus.Completed, payment!.Status);
        Assert.Equal(flagged ? RefundOwedReason.AmountMismatch : null, payment.RefundReason);
        Assert.NotNull(payment.CompletedAt);
    }

    [Theory]
    [InlineData(9000L, true)]
    [InlineData(10000L, false)]
    [InlineData(null, false)]
    public async Task ProcessMonobankCallback_ReportedAmountDiffersFromRow_FlagsAmountMismatch(long? reported, bool flagged)
    {
        var repo = new FakePaymentRepository();
        var api = new FakeMonobankApiClient { InvoiceId = "inv_amt" };
        var orderRepo = new FakeOrderRepository();
        await new CreateMonobankInvoiceHandler(repo, Fakes.Orders(orderRepo), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "cb-amt", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);

        var handler = new ProcessMonobankCallbackHandler(repo, orderRepo, new FakePaymentProviderCredentialResolver(), new FakeMonobankSignatureService(),
            new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher()),
            new FakeQueuedMonobankCallbackRepository(), new FakeCredentialEncryptionService(), NullLogger<ProcessMonobankCallbackHandler>.Instance);
        var body = reported is { } amount ? $"{{\"invoiceId\":\"inv_amt\",\"status\":\"success\",\"amount\":{amount}}}" : "{}";
        await handler.HandleAsync(new ProcessMonobankCallbackCommand("inv_amt", "success", null, body, "sig"), CancellationToken.None);

        var payment = await repo.FindByMonobankInvoiceIdAsync(new MonobankInvoiceId("inv_amt"), CancellationToken.None);
        Assert.Equal(flagged ? PaymentStatus.RefundOwed : PaymentStatus.Completed, payment!.Status);
        Assert.Equal(flagged ? RefundOwedReason.AmountMismatch : null, payment.RefundReason);
    }

    [Fact]
    public async Task GenerateCheckout_SaveCard_UsesActionPayWithRecurringByToken_NeverSubscribe()
    {
        // #2296 correction — a card-on-file save must stay a one-off action:pay charge that also
        // requests a token (recurringbytoken:1); action:subscribe is LiqPay's scheduled recurring-
        // billing product and would silently enroll the payer in auto-charges they never agreed to.
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        var result = await new GenerateLiqPayCheckoutHandler(repo, Fakes.Orders(), sig, new FakePaymentProviderCredentialResolver(), new FakeProEntitlementQuery(), NullLogger<GenerateLiqPayCheckoutHandler>.Instance).HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-savecard", 10000, "Plan", "https://cb", "https://ret", SaveCard: true),
            CancellationToken.None);

        var decoded = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(result.Data));
        using var doc = System.Text.Json.JsonDocument.Parse(decoded);
        Assert.Equal("pay", doc.RootElement.GetProperty("action").GetString());
        Assert.Equal(1, doc.RootElement.GetProperty("recurringbytoken").GetInt32());
    }

    [Fact]
    public async Task GenerateCheckout_WithoutSaveCard_OmitsRecurringByToken()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        var result = await new GenerateLiqPayCheckoutHandler(repo, Fakes.Orders(), sig, new FakePaymentProviderCredentialResolver(), new FakeProEntitlementQuery(), NullLogger<GenerateLiqPayCheckoutHandler>.Instance).HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-nosave", 10000, "Plan", "https://cb", "https://ret"),
            CancellationToken.None);

        var decoded = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(result.Data));
        using var doc = System.Text.Json.JsonDocument.Parse(decoded);
        Assert.Equal("pay", doc.RootElement.GetProperty("action").GetString());
        Assert.False(doc.RootElement.TryGetProperty("recurringbytoken", out _));
    }

    [Fact]
    public async Task ProcessCallback_RecurringByTokenWithCardToken_SavesStoredPaymentMethod()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        await new GenerateLiqPayCheckoutHandler(repo, Fakes.Orders(), sig, new FakePaymentProviderCredentialResolver(), new FakeProEntitlementQuery(), NullLogger<GenerateLiqPayCheckoutHandler>.Instance).HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-savecard-cb", 10000, "Plan", "https://cb", "https://ret", SaveCard: true),
            CancellationToken.None);

        var storedMethods = new FakeStoredPaymentMethodRepository();
        var handler = new ProcessLiqPayCallbackHandler(
            repo, new FakeOrderRepository(), sig, new FakePaymentProviderCredentialResolver(), new SaveStoredPaymentMethodHandler(storedMethods, new FakeCredentialEncryptionService(), new FakeProviderTokenHasher()), Connections(), NullLogger<ProcessLiqPayCallbackHandler>.Instance);
        await handler.HandleAsync(
            new ProcessLiqPayCallbackCommand(
                Tenant, "data", "sig", "order-savecard-cb", "success", null,
                CardToken: "liqpay-token-1", CardMask: "473118*50", CardBrand: "visa"),
            CancellationToken.None);

        Assert.Single(storedMethods.Store);
        var saved = storedMethods.Store[0];
        Assert.Equal(Client, saved.ClientId);
        Assert.Equal("Visa", saved.Display.Brand);
        Assert.Equal("50", saved.Display.Last4);
        Assert.Null(saved.Display.ExpiryMonth);
    }

    [Fact]
    public async Task ProcessCallback_RecurringByTokenWithNoCardMask_SavesAnEmptyLast4()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        await new GenerateLiqPayCheckoutHandler(repo, Fakes.Orders(), sig, new FakePaymentProviderCredentialResolver(), new FakeProEntitlementQuery(), NullLogger<GenerateLiqPayCheckoutHandler>.Instance).HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-savecard-nomask", 10000, "Plan", "https://cb", "https://ret", SaveCard: true),
            CancellationToken.None);

        var storedMethods = new FakeStoredPaymentMethodRepository();
        var handler = new ProcessLiqPayCallbackHandler(
            repo, new FakeOrderRepository(), sig, new FakePaymentProviderCredentialResolver(), new SaveStoredPaymentMethodHandler(storedMethods, new FakeCredentialEncryptionService(), new FakeProviderTokenHasher()), Connections(), NullLogger<ProcessLiqPayCallbackHandler>.Instance);
        await handler.HandleAsync(
            new ProcessLiqPayCallbackCommand(
                Tenant, "data", "sig", "order-savecard-nomask", "success", null,
                CardToken: "liqpay-token-1", CardMask: null, CardBrand: "visa"),
            CancellationToken.None);

        Assert.Single(storedMethods.Store);
        var saved = storedMethods.Store[0];
        Assert.Equal(Client, saved.ClientId);
        Assert.Equal("Visa", saved.Display.Brand);
        Assert.Equal(string.Empty, saved.Display.Last4);
        Assert.Null(saved.Display.ExpiryMonth);
    }

    // #9009 — a payment whose client was erased has no person to own a card: the token that arrives for it later is dropped.
    [Fact]
    public async Task ProcessCallback_ForAnErasedPayment_StoresNoCard()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        await new GenerateLiqPayCheckoutHandler(repo, Fakes.Orders(), sig, new FakePaymentProviderCredentialResolver(), new FakeProEntitlementQuery(), NullLogger<GenerateLiqPayCheckoutHandler>.Instance).HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "order-erased-cb", 10000, "Plan", "https://cb", "https://ret", SaveCard: true),
            CancellationToken.None);
        var payment = await repo.FindByProviderOrderRefAsync(Tenant, "order-erased-cb", CancellationToken.None);
        payment!.Erase(new DateTimeOffset(2026, 10, 29, 12, 0, 0, TimeSpan.Zero));

        var storedMethods = new FakeStoredPaymentMethodRepository();
        var handler = new ProcessLiqPayCallbackHandler(
            repo, new FakeOrderRepository(), sig, new FakePaymentProviderCredentialResolver(), new SaveStoredPaymentMethodHandler(storedMethods, new FakeCredentialEncryptionService(), new FakeProviderTokenHasher()), Connections(), NullLogger<ProcessLiqPayCallbackHandler>.Instance);
        await handler.HandleAsync(
            new ProcessLiqPayCallbackCommand(
                Tenant, "data", "sig", "order-erased-cb", "success", null,
                CardToken: "liqpay-token-erased", CardMask: "473118*50", CardBrand: "visa"),
            CancellationToken.None);

        Assert.Empty(storedMethods.Store);
    }

    // ── CreateMonobankInvoiceHandler ──────────────────────────────────────

    [Fact]
    public async Task CreateMonobankInvoice_ValidInput_ReturnsPageUrl()
    {
        var repo = new FakePaymentRepository();
        var api = new FakeMonobankApiClient();
        var result = await new CreateMonobankInvoiceHandler(repo, Fakes.Orders(), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "mono-order-1", 10000, "Membership", "https://wh", "https://ret"),
            CancellationToken.None);

        Assert.Equal("https://pay.monobank.ua/inv_fake", result.PageUrl);
        Assert.Equal("inv_fake", result.InvoiceId);
        Assert.NotEqual(Guid.Empty, result.PaymentId);
    }

    // #4612 — the same race on the LiqPay rail, which is the one that actually carries client prepay: two
    // concurrent FIRST attempts both find no prior attempt, both keep provider ref == subject ref, and the
    // loser is refused at the commit. A retry cannot reach this — it mints its own reference.
    [Fact]
    public async Task GenerateLiqPayCheckout_LosingTheRaceAtTheCommit_ThrowsOrderIdExists()
    {
        var repo = new FakePaymentRepository { NextSaveLosesTheOrderIdRace = true };
        var handler = new GenerateLiqPayCheckoutHandler(
            repo, Fakes.Orders(), new FakeSignatureService(), new FakePaymentProviderCredentialResolver(),
            new FakeProEntitlementQuery(), NullLogger<GenerateLiqPayCheckoutHandler>.Instance);

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new GenerateLiqPayCheckoutCommand(
                    Tenant, ConnectionOwner.Studio(Tenant), Client, "liqpay-race", 10000, "Plan", "https://cb", "https://ret"),
                CancellationToken.None));

        Assert.Equal(DomainErrorCodes.Payment.OrderIdExists, refusal.Message);
    }

    // #4612 — the CONCURRENT duplicate, which the test below it cannot reach: there, the existence check
    // catches the second caller. Here both callers passed that check (it is a read) and both minted an
    // invoice, so the refusal comes from the commit — and the caller must be told the same thing the
    // sequential case tells them, not handed a database exception the endpoint has no answer for.
    [Fact]
    public async Task CreateMonobankInvoice_LosingTheRaceAtTheCommit_ThrowsOrderIdExists()
    {
        var repo = new FakePaymentRepository { NextSaveLosesTheOrderIdRace = true };
        var handler = new CreateMonobankInvoiceHandler(
            repo, Fakes.Orders(), new FakeMonobankApiClient(), new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery());

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new CreateMonobankInvoiceCommand(Tenant, Client, "mono-race", 10000, "Plan", "https://wh", "https://ret"),
                CancellationToken.None));

        // The exact code, not merely "it threw": the endpoint maps this string to a 4xx the client can act
        // on, and any other InvalidOperationException reaching here is still a 500 wearing a handled look.
        Assert.Equal(DomainErrorCodes.Payment.OrderIdExists, refusal.Message);
    }

    // #4671 — the same race on the three HOST-INITIATED rails, which #4612 did not reach. Their existence
    // check is the same read, and their commit had no answer for losing: a DbUpdateException escaped as an
    // unhandled 500 with a stack trace, for what a double-tapped «Записати» produces in the ordinary
    // course. The refusal is the one the sequential case gives — order_already_recorded, not monobank's
    // order_id_exists — because the loser of the race IS the sequential case one moment later, and the two
    // orderings must not be distinguishable to the caller.
    //
    // RecordComp is the third path, and it is NOT in #4671's text: the issue named two after LiqPay was
    // corrected out of it. It was found by enumerating every handler that pairs FindByProviderOrderRefAsync
    // with a commit rather than by reading the issue, and it carries the identical shape — a Payment minted
    // with the caller's OrderId, against uq_payments_tenant_order_id.
    [Fact]
    public async Task RecordOfflinePayment_LosingTheRaceAtTheCommit_ThrowsOrderAlreadyRecorded()
    {
        var repo = new FakePaymentRepository { NextSaveLosesTheOrderIdRace = true };
        var handler = new RecordOfflinePaymentHandler(repo, Fakes.Orders());

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new RecordOfflinePaymentCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "cash-race", 10000, "Class", "cash"),
                CancellationToken.None));

        Assert.Equal(DomainErrorCodes.Payment.OrderAlreadyRecorded, refusal.Message);
    }

    // DEC-150 (#6396) — the rest of an order taken at the desk after the bare subject ref is already held (DeskFixture).
    private const string DeskSubject = DeskFixture.Subject;

    [Fact]
    public async Task RecordOfflinePayment_AfterAFailedOnlineAttempt_TakesTheRestUnderADeskRef()
    {
        var (handler, payments, order) = await DeskFixture.AnOrderOwing(Tenant, Client, 50000);
        (await DeskFixture.AnOnlineAttempt(Tenant, Client, payments, order, 50000)).MarkFailed("declined", "{}", DateTimeOffset.UtcNow);

        var id = await DeskFixture.Cash(Tenant, Client, handler, 50000);

        var cash = await payments.FindAsync(id, Tenant, CancellationToken.None);
        Assert.Equal($"{DeskSubject}:desk:1", cash!.ProviderOrderRef);
        Assert.Equal((SettlementKind.Cash, PaymentStatus.Accepted), (cash.Kind, cash.Status));
        Assert.Equal(order.Id, cash.OrderId);
        Assert.Equal(0, await DeskFixture.Outstanding(Tenant, payments, order));
    }

    // After a partial online payment and after a partial cash one alike: each further desk settlement takes the next n.
    // The first keeps the bare subject ref — unchanged for every order that never needed a second.
    [Fact]
    public async Task RecordOfflinePayment_EachFurtherDeskSettlement_TakesTheNextDeskRef()
    {
        var (handler, payments, order) = await DeskFixture.AnOrderOwing(Tenant, Client, 50000);

        var refs = new List<string>();
        foreach (var kopecks in new long[] { 20000, 15000, 15000 })
            refs.Add((await payments.FindAsync(await DeskFixture.Cash(Tenant, Client, handler, kopecks), Tenant, CancellationToken.None))!.ProviderOrderRef);

        Assert.Equal([DeskSubject, $"{DeskSubject}:desk:1", $"{DeskSubject}:desk:2"], refs);
        Assert.Equal(0, await DeskFixture.Outstanding(Tenant, payments, order));
    }

    [Fact]
    public async Task RecordOfflinePayment_AfterAPartialOnlinePayment_TakesTheRest()
    {
        var (handler, payments, order) = await DeskFixture.AnOrderOwing(Tenant, Client, 50000);
        (await DeskFixture.AnOnlineAttempt(Tenant, Client, payments, order, 20000)).MarkCompleted("{}", DateTimeOffset.UtcNow);

        await DeskFixture.Cash(Tenant, Client, handler, 30000);

        Assert.Equal(0, await DeskFixture.Outstanding(Tenant, payments, order));
    }

    // Cash beside an attempt that can still settle would over-settle the order (DEC-150 rule 3). The control is the
    // same attempt once it has failed, which the test above takes cash beside.
    [Fact]
    public async Task RecordOfflinePayment_WhileAnOnlineAttemptIsPending_Refuses_AndRecordsNothing()
    {
        var (handler, payments, order) = await DeskFixture.AnOrderOwing(Tenant, Client, 50000);
        await DeskFixture.AnOnlineAttempt(Tenant, Client, payments, order, 50000);

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => DeskFixture.Cash(Tenant, Client, handler, 50000));

        Assert.Equal(DomainErrorCodes.Payment.CheckoutStillOpen, refusal.Message);
        Assert.Single(await payments.GetByOrderAsync(order.Id, Tenant, CancellationToken.None));
    }

    // The second tap of a full payment, one moment late: the answer #4671 gives the concurrent one.
    [Fact]
    public async Task RecordOfflinePayment_OnASettledOrder_AnswersAsTheDoubleTapDoes()
    {
        var (handler, payments, order) = await DeskFixture.AnOrderOwing(Tenant, Client, 50000);
        await DeskFixture.Cash(Tenant, Client, handler, 50000);

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => DeskFixture.Cash(Tenant, Client, handler, 50000));

        Assert.Equal(DomainErrorCodes.Payment.OrderAlreadyRecorded, refusal.Message);
        Assert.Single(await payments.GetByOrderAsync(order.Id, Tenant, CancellationToken.None));
    }

    [Fact]
    public async Task RecordOfflinePayment_AboveWhatIsStillOwed_Refuses()
    {
        var (handler, _, _) = await DeskFixture.AnOrderOwing(Tenant, Client, 50000);
        await DeskFixture.Cash(Tenant, Client, handler, 20000);

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => DeskFixture.Cash(Tenant, Client, handler, 30001));

        Assert.Equal(DomainErrorCodes.Payment.AmountExceedsOutstanding, refusal.Message);
    }

    // #4671 on the desk ref: two taps derive the same :desk:<n>, and the loser of the index gets the sequential answer.
    // That the index refuses the derived ref is PostgreSQL's half, proved in DuplicateOrderIdRaceTests.
    [Fact]
    public async Task RecordOfflinePayment_LosingTheRaceOnADeskRef_ThrowsOrderAlreadyRecorded()
    {
        var (handler, payments, _) = await DeskFixture.AnOrderOwing(Tenant, Client, 50000);
        await DeskFixture.Cash(Tenant, Client, handler, 20000);
        payments.NextSaveLosesTheOrderIdRace = true;

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => DeskFixture.Cash(Tenant, Client, handler, 30000));

        Assert.Equal(DomainErrorCodes.Payment.OrderAlreadyRecorded, refusal.Message);
    }

    // A desk ref maps back to its subject for every settlement consumer, and is never read as an online attempt —
    // resume, retry and monobank reconciliation must keep seeing the checkout, not the cash beside it.
    [Fact]
    public void ADeskRef_BelongsToItsSubjectForConsumers_ButIsNotAnOnlineAttempt()
    {
        var desk = LiqPayAttemptReference.DeskRef(DeskSubject, 0);

        Assert.Equal(DeskSubject, LiqPayAttemptReference.SubjectRefOf(desk));
        Assert.False(LiqPayAttemptReference.BelongsTo(desk, DeskSubject));
        Assert.True(LiqPayAttemptReference.IsDeskRefUnder(desk, DeskSubject));
        Assert.False(LiqPayAttemptReference.IsDeskRefUnder(LiqPayAttemptReference.NewRetryRef(DeskSubject), DeskSubject));
        Assert.False(LiqPayAttemptReference.IsDeskRefUnder(LiqPayAttemptReference.DeskRef(DeskSubject + "0", 0), DeskSubject));
    }

    [Fact]
    public async Task RecordComp_LosingTheRaceAtTheCommit_ThrowsOrderAlreadyRecorded()
    {
        var repo = new FakePaymentRepository { NextSaveLosesTheOrderIdRace = true };
        var handler = new RecordCompHandler(repo, Fakes.Orders());

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new RecordCompCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "comp-race", 10000, "Class"),
                CancellationToken.None));

        Assert.Equal(DomainErrorCodes.Payment.OrderAlreadyRecorded, refusal.Message);
    }

    [Fact]
    public async Task InitiatePosCharge_LosingTheRaceAtTheCommit_ThrowsOrderAlreadyRecorded()
    {
        var repo = new FakePaymentRepository { NextSaveLosesTheOrderIdRace = true };
        var handler = new InitiatePosChargeHandler(
            repo, Fakes.Orders(), new FakeProviderConnectionRepository(ConnectedTerminal()));

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new InitiatePosChargeCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, "pos-race", 85000, "Mat", PosToken),
                CancellationToken.None));

        Assert.Equal(DomainErrorCodes.Payment.OrderAlreadyRecorded, refusal.Message);
    }

    [Fact]
    public async Task CreateMonobankInvoice_DuplicateOrderId_Throws()
    {
        var repo = new FakePaymentRepository();
        var api = new FakeMonobankApiClient();
        var handler = new CreateMonobankInvoiceHandler(repo, Fakes.Orders(), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery());
        await handler.HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "mono-dup", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new CreateMonobankInvoiceCommand(Tenant, Client, "mono-dup", 10000, "Plan", "https://wh", "https://ret"),
                CancellationToken.None));
    }

    // #5582 — a Monobank checkout window closed without paying used to be unpayable forever: the guard
    // blocked on ANY prior row for this OrderId regardless of status, so once PaymentExpiryWorker's 24h
    // reaper flipped the abandoned row to Expired, every later attempt still found it and threw
    // order_id_exists — with no code path that ever cleared it. Mirrors
    // GenerateCheckout_MostRecentAttemptExpired_MintsAFreshAttemptInstead (#3655) for the Monobank rail.
    [Fact]
    public async Task CreateMonobankInvoice_MostRecentAttemptExpired_MintsAFreshAttemptInstead()
    {
        var repo = new FakePaymentRepository();
        var api = new FakeMonobankApiClient();
        var handler = new CreateMonobankInvoiceHandler(repo, Fakes.Orders(), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery());

        var first = await handler.HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "mono-retry", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);
        var firstAttempt = await repo.FindByProviderOrderRefAsync(Tenant, "mono-retry", CancellationToken.None);
        firstAttempt!.Expire(DateTimeOffset.UtcNow);

        var second = await handler.HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "mono-retry", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);

        Assert.NotEqual(first.PaymentId, second.PaymentId);
    }

    // Regression guard: the refusal this fix narrowed must still fire for the case it was always meant for
    // — a LIVE checkout the client simply hasn't finished yet.
    [Fact]
    public async Task CreateMonobankInvoice_MostRecentAttemptPending_StillRefusesWithOrderIdExists()
    {
        var repo = new FakePaymentRepository();
        var api = new FakeMonobankApiClient();
        var handler = new CreateMonobankInvoiceHandler(repo, Fakes.Orders(), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery());

        await handler.HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "mono-pending", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new CreateMonobankInvoiceCommand(Tenant, Client, "mono-pending", 10000, "Plan", "https://wh", "https://ret"),
                CancellationToken.None));

        Assert.Equal(DomainErrorCodes.Payment.OrderIdExists, refusal.Message);
    }

    // #4605 / INV-PAY-012 — the invoice is minted before the row is written, so a call that never comes
    // back leaves NOTHING behind. Before this, the row was saved first: a lost response (or a refusal)
    // stranded a Pending row with no invoice id on a credential monobank had not proven, which since
    // #4601 satisfies neither half of the blocking predicate — the host could rotate or disconnect while
    // a live invoice was outstanding at the provider, and the callback would then resolve a credential
    // that had been replaced.
    [Fact]
    public async Task CreateMonobankInvoice_ProviderCallFails_WritesNoPaymentRow()
    {
        var repo = new FakePaymentRepository();
        var api = new FakeMonobankApiClient { Throws = new TimeoutException("response lost") };

        await Assert.ThrowsAsync<TimeoutException>(() =>
            new CreateMonobankInvoiceHandler(repo, Fakes.Orders(), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery()).HandleAsync(
                new CreateMonobankInvoiceCommand(Tenant, Client, "mono-lost", 10000, "Plan", "https://wh", "https://ret"),
                CancellationToken.None));

        Assert.Equal(1, api.Calls);
        Assert.Equal(0, await repo.CountByTenantAsync(Tenant, null, CancellationToken.None));
        Assert.Equal(0, repo.SaveCount);
    }

    // #5885 — LiqPay's Pro gate (#4564, DEC-099), which the Monobank rail never had: a lapsed payee opening a
    // BRAND-NEW obligation is refused before any invoice is minted or row written.
    [Fact]
    public async Task CreateMonobankInvoice_LapsedPayee_NewOrder_RefusesWithProRequired()
    {
        var repo = new FakePaymentRepository();
        var api = new FakeMonobankApiClient();
        var handler = new CreateMonobankInvoiceHandler(repo, Fakes.Orders(), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery(isPro: false));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new CreateMonobankInvoiceCommand(Tenant, Client, "mono-lapsed-new", 10000, "Plan", "https://wh", "https://ret"),
                CancellationToken.None));

        Assert.Equal("platform.pro_required", ex.Message);
        Assert.Equal(0, api.Calls);
        Assert.Equal(0, await repo.CountByTenantAsync(Tenant, null, CancellationToken.None));
    }

    // An order provisioned before the lapse stays payable — the client, not the lapsed subject, would otherwise
    // be stranded (the same owner ruling the LiqPay twin pins).
    [Fact]
    public async Task CreateMonobankInvoice_LapsedPayee_ExistingOrder_StillPayable()
    {
        var orders = new FakeOrderRepository();
        await orders.AddAsync(
            Order.Create(Tenant, ConnectionOwner.Studio(Tenant), Client, "mono-lapsed-existing", 10000, "Plan", DateTimeOffset.UtcNow),
            CancellationToken.None);
        var handler = new CreateMonobankInvoiceHandler(
            new FakePaymentRepository(), new OrderProvisioner(orders), new FakeMonobankApiClient(),
            new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery(isPro: false));

        var result = await handler.HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "mono-lapsed-existing", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);

        Assert.NotEqual(Guid.Empty, result.PaymentId);
    }

    // The control: a Pro payee opening a new order is untouched, so the refusal above is about entitlement
    // and not about order existence.
    [Fact]
    public async Task CreateMonobankInvoice_ProPayee_NewOrder_Succeeds()
    {
        var handler = new CreateMonobankInvoiceHandler(
            new FakePaymentRepository(), Fakes.Orders(), new FakeMonobankApiClient(),
            new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery(isPro: true));

        var result = await handler.HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "mono-pro-new", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);

        Assert.NotEqual(Guid.Empty, result.PaymentId);
    }

    // The other half of the same ordering: on success the row is written WITH its invoice id already
    // attached, in one commit. Two saves would mean a window in which the row exists without the marker —
    // the very state the test above proves is never reached by a failure.
    [Fact]
    public async Task CreateMonobankInvoice_CommitsTheRowWithItsInvoiceIdInOneSave()
    {
        var repo = new FakePaymentRepository();
        var api = new FakeMonobankApiClient();
        var result = await new CreateMonobankInvoiceHandler(repo, Fakes.Orders(), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "mono-one-save", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);

        Assert.Equal(1, repo.SaveCount);
        var saved = await repo.FindAsync(new PaymentId(result.PaymentId), Tenant, CancellationToken.None);
        Assert.Equal(new MonobankInvoiceId("inv_fake"), saved!.MonobankInvoiceId);
        // The row an unproven credential's guard can see (#4601): it carries the marker from the moment
        // it exists, so rotation is blocked for as long as the invoice is outstanding.
        Assert.Equal(1, await repo.CountBlockingPendingForPayeeAsync(
            ConnectionOwner.Studio(Tenant), PaymentProvider.Monobank, credentialProven: false, CancellationToken.None));
    }

    // #4605 — the mint is irreversible, so nothing after it may honour the REQUEST's cancellation token.
    // `ct` here is the caller's token, and a client dropping on a mobile network mid-checkout is ordinary. Abandoning the write would leave an invoice live at
    // monobank with no local row at all — invisible to INV-PAY-012 and silently ignored by
    // ProcessMonobankCallbackHandler, which returns on an invoice id it cannot find. Only reachable
    // because the mint now comes first, so the reorder owns it.
    [Fact]
    public async Task CreateMonobankInvoice_ClientAbortsAfterTheMint_StillCommitsTheRow()
    {
        var repo = new FakePaymentRepository();
        using var aborted = new CancellationTokenSource();
        var api = new FakeMonobankApiClient { CancelWhenCalled = aborted };

        var result = await new CreateMonobankInvoiceHandler(repo, Fakes.Orders(), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "mono-aborted", 10000, "Plan", "https://wh", "https://ret"),
            aborted.Token);

        Assert.True(aborted.IsCancellationRequested);
        Assert.Equal(1, repo.SaveCount);
        var saved = await repo.FindAsync(new PaymentId(result.PaymentId), Tenant, CancellationToken.None);
        Assert.Equal(new MonobankInvoiceId("inv_fake"), saved!.MonobankInvoiceId);
    }

    // ── ProcessMonobankCallbackHandler ────────────────────────────────────

    [Fact]
    public async Task ProcessMonobankCallback_ValidSignature_Success_CompletesPayment()
    {
        var repo = new FakePaymentRepository();
        var api = new FakeMonobankApiClient();
        var orderRepo = new FakeOrderRepository();
        await new CreateMonobankInvoiceHandler(repo, Fakes.Orders(orderRepo), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "cb-ok", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);

        var sig = new FakeMonobankSignatureService();
        var saveStoredPaymentMethod = new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher());
        await new ProcessMonobankCallbackHandler(repo, orderRepo, new FakePaymentProviderCredentialResolver(), sig, saveStoredPaymentMethod, new FakeQueuedMonobankCallbackRepository(), new FakeCredentialEncryptionService(), NullLogger<ProcessMonobankCallbackHandler>.Instance).HandleAsync(
            new ProcessMonobankCallbackCommand("inv_fake", "success", null, "{}", "sig"),
            CancellationToken.None);

        var payment = await repo.FindByMonobankInvoiceIdAsync(new MonobankInvoiceId("inv_fake"), CancellationToken.None);
        Assert.Equal(PaymentStatus.Completed, payment!.Status);
    }

    // #5051 changed WHEN the signature is checked: the payment is looked up first, because the key that
    // validates the signature is fetched with the payee's merchant token. So this test has to mint a real
    // invoice — against an unknown invoiceId the handler now returns before it ever reaches the gate, and
    // a version of this test that skipped the setup would pass for the wrong reason on a build where the
    // gate had been deleted entirely.
    [Fact]
    public async Task ProcessMonobankCallback_InvalidSignature_Throws()
    {
        var repo = new FakePaymentRepository();
        var orderRepo = new FakeOrderRepository();
        var api = new FakeMonobankApiClient { InvoiceId = "inv_bad" };
        await new CreateMonobankInvoiceHandler(repo, Fakes.Orders(orderRepo), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "cb-bad", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);

        var sig = new FakeMonobankSignatureService { NextVerifyResult = false };
        var saveStoredPaymentMethod = new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher());

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ProcessMonobankCallbackHandler(repo, orderRepo, new FakePaymentProviderCredentialResolver(), sig, saveStoredPaymentMethod, new FakeQueuedMonobankCallbackRepository(), new FakeCredentialEncryptionService(), NullLogger<ProcessMonobankCallbackHandler>.Instance).HandleAsync(
                new ProcessMonobankCallbackCommand("inv_bad", "success", null, "{}", "bad"),
                CancellationToken.None));

        Assert.Equal(DomainErrorCodes.Payment.MonobankInvalidSignature, error.Message);

        // The refusal must leave the payment alone — a rejected callback is not a failed charge.
        var payment = await repo.FindByMonobankInvoiceIdAsync(new MonobankInvoiceId("inv_bad"), CancellationToken.None);
        Assert.Equal(PaymentStatus.Pending, payment!.Status);
    }

    // #5051 — the key is fetched with the PAYEE's merchant token (DEC-094 rule 1: the connection that
    // minted the invoice is the one that validates its callback), not with a process-wide credential.
    // Asserted on the token that actually reached the verifier, because "we resolve a credential" and "we
    // resolve the RIGHT credential" are different claims and only the second one matters.
    [Fact]
    public async Task ProcessMonobankCallback_VerifiesAgainstThePayeesMerchantToken()
    {
        var repo = new FakePaymentRepository();
        var orderRepo = new FakeOrderRepository();
        var api = new FakeMonobankApiClient { InvoiceId = "inv_token" };
        await new CreateMonobankInvoiceHandler(repo, Fakes.Orders(orderRepo), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "cb-token", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);

        var sig = new FakeMonobankSignatureService();
        var credentials = new FakePaymentProviderCredentialResolver { Credential = "payee-merchant-token" };
        var saveStoredPaymentMethod = new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher());

        await new ProcessMonobankCallbackHandler(repo, orderRepo, credentials, sig, saveStoredPaymentMethod, new FakeQueuedMonobankCallbackRepository(), new FakeCredentialEncryptionService(), NullLogger<ProcessMonobankCallbackHandler>.Instance).HandleAsync(
            new ProcessMonobankCallbackCommand("inv_token", "success", null, "{}", "sig"),
            CancellationToken.None);

        Assert.Equal("payee-merchant-token", sig.LastMerchantToken);

        // The half that actually discriminates: WHICH owner the credential was resolved for. The token
        // assertion above passes even if the handler asks about the tenant, because a resolver answers
        // the same string either way — so without this line the test would be pinning nothing.
        var order = await orderRepo.FindBySubjectRefAsync(Tenant, "cb-token", CancellationToken.None);
        Assert.Equal(order!.Payee, credentials.LastOwner);
    }

    // #5887 (was #5050 review) — a studio may legally disconnect its provider once nothing is
    // blocking-pending, and monobank can still redeliver (or send the separate walletData webhook)
    // afterwards. The credential then cannot be resolved, so the callback is UNVERIFIABLE. It must
    // still answer 200, never throw — this endpoint is unauthenticated pre-signature, so a throw
    // would let an unauthenticated caller who merely knows this invoiceId 500 it at will, unbounded
    // by monobank's own 3-attempt policy (ADR-0009's IP-ban caveat: the risk is that vector, not
    // monobank's own redelivery, which IS bounded to 3). But unlike the #5050-era behaviour, the
    // callback is no longer simply dropped: it is QUEUED, so a later credential resolution (a
    // reconnect, or the sweep replaying it) can still apply it instead of losing it for good.
    [Fact]
    public async Task ProcessMonobankCallback_WhenThePayeesProviderIsDisconnected_IsQueuedForReplay_NotThrown()
    {
        var repo = new FakePaymentRepository();
        var orderRepo = new FakeOrderRepository();
        var api = new FakeMonobankApiClient { InvoiceId = "inv_gone" };
        await new CreateMonobankInvoiceHandler(repo, Fakes.Orders(orderRepo), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "cb-gone", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);

        var sig = new FakeMonobankSignatureService();
        var credentials = new FakePaymentProviderCredentialResolver
        {
            Refusal = new InvalidOperationException("payment.provider_not_connected"),
        };
        var saveStoredPaymentMethod = new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher());
        var logger = new CapturingLogger<ProcessMonobankCallbackHandler>();
        var queuedCallbacks = new FakeQueuedMonobankCallbackRepository();

        await new ProcessMonobankCallbackHandler(repo, orderRepo, credentials, sig, saveStoredPaymentMethod, queuedCallbacks, new FakeCredentialEncryptionService(), logger).HandleAsync(
            new ProcessMonobankCallbackCommand("inv_gone", "success", null, "{\"invoiceId\":\"inv_gone\",\"status\":\"success\"}", "sig"),
            CancellationToken.None);

        // Not applied yet: an unverifiable callback must not settle a payment either.
        var payment = await repo.FindByMonobankInvoiceIdAsync(new MonobankInvoiceId("inv_gone"), CancellationToken.None);
        Assert.Equal(PaymentStatus.Pending, payment!.Status);
        Assert.Null(sig.LastMerchantToken); // never reached the signature check
        Assert.Contains(logger.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Error);

        // But not dropped either — queued for a later replay.
        var queued = await queuedCallbacks.FindAsync(Tenant, new MonobankInvoiceId("inv_gone"), isWalletCallback: false, CancellationToken.None);
        Assert.NotNull(queued);
        Assert.Equal(QueuedCallbackStatus.Pending, queued!.Status);
        Assert.Equal(payment.Id, queued.PaymentId);
    }

    // #5887 review — a redelivery while a row is still Pending must be a pure no-op: not "latest
    // wins". Two hazards this locks in: (1) this endpoint is unauthenticated pre-signature, so an
    // attacker who merely knows the invoiceId could otherwise re-POST it forever, each hit resetting
    // ReceivedAt and holding MaxAge's expiry open indefinitely; (2) monobank's delivery carries no
    // ordering guarantee, so a stale redelivery could otherwise silently overwrite an
    // already-queued, more valuable fact with an older or contradicting one.
    [Fact]
    public async Task ProcessMonobankCallback_RedeliveredWhileStillQueued_DoesNotResetReceivedAtOrOverwritePayload()
    {
        var repo = new FakePaymentRepository();
        var orderRepo = new FakeOrderRepository();
        var api = new FakeMonobankApiClient { InvoiceId = "inv_redelivered" };
        await new CreateMonobankInvoiceHandler(repo, Fakes.Orders(orderRepo), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "cb-redelivered", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);

        var credentials = new FakePaymentProviderCredentialResolver
        {
            Refusal = new InvalidOperationException("payment.provider_not_connected"),
        };
        var saveStoredPaymentMethod = new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher());
        var queuedCallbacks = new FakeQueuedMonobankCallbackRepository();
        var handler = new ProcessMonobankCallbackHandler(
            repo, orderRepo, credentials, new FakeMonobankSignatureService(), saveStoredPaymentMethod, queuedCallbacks, new FakeCredentialEncryptionService(),
            NullLogger<ProcessMonobankCallbackHandler>.Instance);

        await handler.HandleAsync(
            new ProcessMonobankCallbackCommand("inv_redelivered", "success", null, "{\"invoiceId\":\"inv_redelivered\",\"status\":\"success\"}", "sig"),
            CancellationToken.None);

        var firstCapture = await queuedCallbacks.FindAsync(Tenant, new MonobankInvoiceId("inv_redelivered"), isWalletCallback: false, CancellationToken.None);
        Assert.NotNull(firstCapture);
        var receivedAt = firstCapture!.ReceivedAt;
        var storedBody = firstCapture.RawBodyCipherText;

        // A "redelivery" carrying a DIFFERENT (stale/contradicting) status for the same invoice.
        await handler.HandleAsync(
            new ProcessMonobankCallbackCommand("inv_redelivered", "failure", "declined", "{\"invoiceId\":\"inv_redelivered\",\"status\":\"failure\",\"errCode\":\"declined\"}", "sig"),
            CancellationToken.None);

        var afterRedelivery = await queuedCallbacks.FindAsync(Tenant, new MonobankInvoiceId("inv_redelivered"), isWalletCallback: false, CancellationToken.None);
        Assert.Equal(receivedAt, afterRedelivery!.ReceivedAt); // the expiry clock never reset
        Assert.Equal(storedBody, afterRedelivery.RawBodyCipherText); // the original fact was never clobbered
        Assert.Equal(QueuedCallbackStatus.Pending, afterRedelivery.Status);
    }

    // #5887 — the other half of the story above: once the payee's credential resolves again, the
    // replay sweep must recover BOTH halves the live callback would have applied — the payment
    // status AND the wallet token — since the wallet token exists nowhere else (the status-query API
    // ReconcileMonobankInvoicesHandler's sibling status sweep uses carries no wallet fields at all).
    [Fact]
    public async Task ReconcileMonobankInvoicesHandler_ReplaysQueuedCallback_AppliesStatusAndWalletToken_OnceCredentialResolvesAgain()
    {
        var repo = new FakePaymentRepository();
        var orderRepo = new FakeOrderRepository();
        var api = new FakeMonobankApiClient { InvoiceId = "inv_replay" };
        await new CreateMonobankInvoiceHandler(repo, Fakes.Orders(orderRepo), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "cb-replay", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);

        var credentials = new FakePaymentProviderCredentialResolver
        {
            Refusal = new InvalidOperationException("payment.provider_not_connected"),
        };
        var storedMethods = new FakeStoredPaymentMethodRepository();
        var saveStoredPaymentMethod = new SaveStoredPaymentMethodHandler(storedMethods, new FakeCredentialEncryptionService(), new FakeProviderTokenHasher());
        var queuedCallbacks = new FakeQueuedMonobankCallbackRepository();
        var sig = new FakeMonobankSignatureService();
        var rawBody = "{\"invoiceId\":\"inv_replay\",\"status\":\"success\",\"walletData\":{\"cardToken\":\"card-token-1\",\"walletId\":\"w1\",\"status\":\"created\",\"maskedPan\":\"444403******1902\"}}";

        // Capture: the payee's credential is unresolvable at delivery time.
        await new ProcessMonobankCallbackHandler(
                repo, orderRepo, credentials, sig, saveStoredPaymentMethod, queuedCallbacks, new FakeCredentialEncryptionService(),
                NullLogger<ProcessMonobankCallbackHandler>.Instance)
            .HandleAsync(
                new ProcessMonobankCallbackCommand("inv_replay", "success", null, rawBody, "sig",
                    "card-token-1", "w1", "created", "444403******1902"),
                CancellationToken.None);

        var pending = await repo.FindByMonobankInvoiceIdAsync(new MonobankInvoiceId("inv_replay"), CancellationToken.None);
        Assert.Equal(PaymentStatus.Pending, pending!.Status); // not applied yet
        Assert.Empty(storedMethods.Store); // wallet token not saved yet either

        // The payee reconnects.
        credentials.Refusal = null;

        var reconcile = new ReconcileMonobankInvoicesHandler(
            repo, orderRepo, api, credentials, queuedCallbacks, new FakeCredentialEncryptionService(), sig,
            saveStoredPaymentMethod, NullLogger<ReconcileMonobankInvoicesHandler>.Instance);

        var replayed = await reconcile.HandleReplayAsync(
            new ReplayQueuedMonobankCallbacksCommand(DateTimeOffset.UtcNow, TimeSpan.FromHours(24)), CancellationToken.None);

        Assert.Equal(1, replayed);

        var settled = await repo.FindByMonobankInvoiceIdAsync(new MonobankInvoiceId("inv_replay"), CancellationToken.None);
        Assert.Equal(PaymentStatus.Completed, settled!.Status);
        Assert.Single(storedMethods.Store); // the wallet token survived the queue-and-replay round trip

        var queued = await queuedCallbacks.FindAsync(Tenant, new MonobankInvoiceId("inv_replay"), isWalletCallback: true, CancellationToken.None);
        Assert.Equal(QueuedCallbackStatus.Replayed, queued!.Status);
        Assert.NotNull(queued.ResolvedAt);
    }

    // #10905 (audit B1) — the queue kept only the FIRST delivery per invoice, so a `success` arriving behind a queued `failure` was dropped, the replay applied the
    // failure alone, and the Pending-only sweep never asked Monobank again. Every distinct body is queued now (up to the cap), a verbatim redelivery is not, and the
    // replay applies them in arrival order exactly as the live path would have: a success after a failure is a late settlement, owed back — recorded, not lost.
    private static async Task<(IPaymentRepository Repo, IOrderRepository Orders, IPaymentProviderCredentialResolver Credentials, IQueuedMonobankCallbackRepository Queue, ProcessMonobankCallbackHandler Live)>
        AnUnresolvableMonobankInvoiceAsync(string invoice)
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var api = new FakeMonobankApiClient { InvoiceId = invoice };
        await new CreateMonobankInvoiceHandler(repo, Fakes.Orders(orders), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, $"cb-{invoice}", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);

        var credentials = new FakePaymentProviderCredentialResolver { Refusal = new InvalidOperationException("payment.provider_not_connected") };
        var queue = new FakeQueuedMonobankCallbackRepository();
        var live = new ProcessMonobankCallbackHandler(
            repo, orders, credentials, new FakeMonobankSignatureService(),
            new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher()),
            queue, new FakeCredentialEncryptionService(), NullLogger<ProcessMonobankCallbackHandler>.Instance);
        return (repo, orders, credentials, queue, live);
    }

    private static Task DeliverAsync(ProcessMonobankCallbackHandler live, string invoice, string status, string body)
        => live.HandleAsync(new ProcessMonobankCallbackCommand(invoice, status, status == "failure" ? "63" : null, body, "sig"), CancellationToken.None);

    [Fact]
    public async Task AQueuedFailure_DoesNotShutOutTheSuccessThatFollowsIt_AndReplayCompletesThePaymentInsideTheGrace()
    {
        var (repo, orders, credentials, queue, live) = await AnUnresolvableMonobankInvoiceAsync("inv_b1");
        await DeliverAsync(live, "inv_b1", "failure", "{\"invoiceId\":\"inv_b1\",\"status\":\"failure\",\"errCode\":\"63\"}");
        await DeliverAsync(live, "inv_b1", "success", "{\"invoiceId\":\"inv_b1\",\"status\":\"success\"}");

        Assert.Equal(2, ((FakeQueuedMonobankCallbackRepository)queue).All.Count);

        ((FakePaymentProviderCredentialResolver)credentials).Refusal = null;
        var replayed = await new ReconcileMonobankInvoicesHandler(
                repo, orders, new FakeMonobankApiClient(), credentials, queue, new FakeCredentialEncryptionService(), new FakeMonobankSignatureService(),
                new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher()),
                NullLogger<ReconcileMonobankInvoicesHandler>.Instance)
            .HandleReplayAsync(new ReplayQueuedMonobankCallbacksCommand(new DateTimeOffset(2099, 1, 1, 0, 0, 0, TimeSpan.Zero), TimeSpan.FromDays(36_500)), CancellationToken.None);

        Assert.Equal(2, replayed);
        var payment = await repo.FindByMonobankInvoiceIdAsync(new MonobankInvoiceId("inv_b1"), CancellationToken.None);
        Assert.Equal(PaymentStatus.Completed, payment!.Status); // #10908 — the failure's grace had not lapsed, so the success is an ordinary one
        Assert.All(((FakeQueuedMonobankCallbackRepository)queue).All, q => Assert.Equal(QueuedCallbackStatus.Replayed, q.Status));
    }

    [Fact]
    public async Task AVerbatimRedelivery_IsNotQueuedAgain()
    {
        var (_, _, _, queue, live) = await AnUnresolvableMonobankInvoiceAsync("inv_b1_dup");
        var body = "{\"invoiceId\":\"inv_b1_dup\",\"status\":\"failure\",\"errCode\":\"63\"}";

        await DeliverAsync(live, "inv_b1_dup", "failure", body);
        await DeliverAsync(live, "inv_b1_dup", "failure", body);

        Assert.Single(((FakeQueuedMonobankCallbackRepository)queue).All);
    }

    // The bound the old one-row rule gave: a caller who merely knows an invoice id cannot grow the table without limit.
    [Fact]
    public async Task DistinctDeliveries_AreQueuedOnlyUpToTheCap()
    {
        var (_, _, _, queue, live) = await AnUnresolvableMonobankInvoiceAsync("inv_b1_cap");

        for (var i = 0; i < QueuedMonobankCallback.MaxPerInvoiceKind + 3; i++)
            await DeliverAsync(live, "inv_b1_cap", "processing", $"{{\"invoiceId\":\"inv_b1_cap\",\"status\":\"processing\",\"n\":{i}}}");

        Assert.Equal(QueuedMonobankCallback.MaxPerInvoiceKind, ((FakeQueuedMonobankCallbackRepository)queue).All.Count);
    }

    // #5887 review — a queued row must never be marked Replayed unless the payment write actually
    // committed. Losing the concurrency race TWICE (the bounded retry's own limit) must leave the
    // row Pending for the next sweep tick, not silently record a false "replayed successfully" over
    // a write that never landed — unlike the live handler's equivalent branch, this callback IS the
    // only place the fact is held, so there is no other backstop if it is marked used up here.
    [Fact]
    public async Task ReconcileMonobankInvoicesHandler_Replay_LeavesQueuedCallbackPending_WhenPaymentWriteLosesTheConcurrencyRaceTwice()
    {
        var repo = new FakePaymentRepository();
        var orderRepo = new FakeOrderRepository();
        var api = new FakeMonobankApiClient { InvoiceId = "inv_race" };
        await new CreateMonobankInvoiceHandler(repo, Fakes.Orders(orderRepo), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "cb-race", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);

        var credentials = new FakePaymentProviderCredentialResolver
        {
            Refusal = new InvalidOperationException("payment.provider_not_connected"),
        };
        var saveStoredPaymentMethod = new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher());
        var queuedCallbacks = new FakeQueuedMonobankCallbackRepository();

        await new ProcessMonobankCallbackHandler(
                repo, orderRepo, credentials, new FakeMonobankSignatureService(), saveStoredPaymentMethod, queuedCallbacks, new FakeCredentialEncryptionService(),
                NullLogger<ProcessMonobankCallbackHandler>.Instance)
            .HandleAsync(
                new ProcessMonobankCallbackCommand("inv_race", "success", null, "{\"invoiceId\":\"inv_race\",\"status\":\"success\"}", "sig"),
                CancellationToken.None);

        credentials.Refusal = null;
        repo.AlwaysLoseTheConcurrencyRace = true; // every TrySaveConcurrentlyAsync call fails, including the retry.
        var logger = new CapturingLogger<ReconcileMonobankInvoicesHandler>();

        var reconcile = new ReconcileMonobankInvoicesHandler(
            repo, orderRepo, api, credentials, queuedCallbacks, new FakeCredentialEncryptionService(), new FakeMonobankSignatureService(),
            saveStoredPaymentMethod, logger);

        var replayed = await reconcile.HandleReplayAsync(
            new ReplayQueuedMonobankCallbacksCommand(DateTimeOffset.UtcNow, TimeSpan.FromHours(24)), CancellationToken.None);

        Assert.Equal(0, replayed);

        // Not the payment's own Status here (per FakePaymentRepository's #5064 comment: this fake
        // shares the same in-memory instance across a simulated failed save, so its Status reflects
        // the last ApplyPaymentStatus call regardless of whether TrySaveConcurrentlyAsync "succeeded"
        // — asserting on it would test the fake's fidelity gap, not this handler). What actually
        // proves the fix: the queued row was NOT marked used up over a write that never committed.
        var queued = await queuedCallbacks.FindAsync(Tenant, new MonobankInvoiceId("inv_race"), isWalletCallback: false, CancellationToken.None);
        Assert.Equal(QueuedCallbackStatus.Pending, queued!.Status); // left for the next sweep tick, not falsely marked Replayed
        Assert.Contains(logger.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Warning);
    }

    // #5887 — the queue defers verification, it never weakens it: a queued payload whose signature no
    // longer checks out against the now-resolved credential (tampered in storage, or genuinely stale)
    // must never be applied, on trust or otherwise.
    [Fact]
    public async Task ReconcileMonobankInvoicesHandler_Replay_DiscardsQueuedCallback_WhenSignatureNoLongerVerifies()
    {
        var repo = new FakePaymentRepository();
        var orderRepo = new FakeOrderRepository();
        var api = new FakeMonobankApiClient { InvoiceId = "inv_tampered" };
        await new CreateMonobankInvoiceHandler(repo, Fakes.Orders(orderRepo), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "cb-tampered", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);

        var credentials = new FakePaymentProviderCredentialResolver
        {
            Refusal = new InvalidOperationException("payment.provider_not_connected"),
        };
        var saveStoredPaymentMethod = new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher());
        var queuedCallbacks = new FakeQueuedMonobankCallbackRepository();

        await new ProcessMonobankCallbackHandler(
                repo, orderRepo, credentials, new FakeMonobankSignatureService(), saveStoredPaymentMethod, queuedCallbacks, new FakeCredentialEncryptionService(),
                NullLogger<ProcessMonobankCallbackHandler>.Instance)
            .HandleAsync(
                new ProcessMonobankCallbackCommand("inv_tampered", "success", null, "{\"invoiceId\":\"inv_tampered\",\"status\":\"success\"}", "sig"),
                CancellationToken.None);

        credentials.Refusal = null;
        var replaySig = new FakeMonobankSignatureService { NextVerifyResult = false };
        var logger = new CapturingLogger<ReconcileMonobankInvoicesHandler>();

        var reconcile = new ReconcileMonobankInvoicesHandler(
            repo, orderRepo, api, credentials, queuedCallbacks, new FakeCredentialEncryptionService(), replaySig,
            saveStoredPaymentMethod, logger);

        var replayed = await reconcile.HandleReplayAsync(
            new ReplayQueuedMonobankCallbacksCommand(DateTimeOffset.UtcNow, TimeSpan.FromHours(24)), CancellationToken.None);

        Assert.Equal(0, replayed);

        var payment = await repo.FindByMonobankInvoiceIdAsync(new MonobankInvoiceId("inv_tampered"), CancellationToken.None);
        Assert.Equal(PaymentStatus.Pending, payment!.Status); // never applied

        var queued = await queuedCallbacks.FindAsync(Tenant, new MonobankInvoiceId("inv_tampered"), isWalletCallback: false, CancellationToken.None);
        Assert.Equal(QueuedCallbackStatus.VerificationFailed, queued!.Status);
        Assert.Contains(logger.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Warning);
    }

    // #5887 — the other edge of the same window: a payee that never reconnects must not be retried
    // forever. Past MaxAge the row is dropped as Expired rather than occupying the batch's head tick
    // after tick (#5073's reasoning, reused here for the same shape of poison row).
    [Fact]
    public async Task ReconcileMonobankInvoicesHandler_Replay_ExpiresQueuedCallback_PastMaxAge()
    {
        var repo = new FakePaymentRepository();
        var orderRepo = new FakeOrderRepository();
        var api = new FakeMonobankApiClient { InvoiceId = "inv_stale" };
        await new CreateMonobankInvoiceHandler(repo, Fakes.Orders(orderRepo), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "cb-stale", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);

        var credentials = new FakePaymentProviderCredentialResolver
        {
            Refusal = new InvalidOperationException("payment.provider_not_connected"),
        };
        var saveStoredPaymentMethod = new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher());
        var queuedCallbacks = new FakeQueuedMonobankCallbackRepository();

        await new ProcessMonobankCallbackHandler(
                repo, orderRepo, credentials, new FakeMonobankSignatureService(), saveStoredPaymentMethod, queuedCallbacks, new FakeCredentialEncryptionService(),
                NullLogger<ProcessMonobankCallbackHandler>.Instance)
            .HandleAsync(
                new ProcessMonobankCallbackCommand("inv_stale", "success", null, "{\"invoiceId\":\"inv_stale\",\"status\":\"success\"}", "sig"),
                CancellationToken.None);

        // Never reconnects — credentials.Refusal stays set for the whole test; expiry must fire on
        // age alone, before any credential resolution is even attempted.
        var reconcile = new ReconcileMonobankInvoicesHandler(
            repo, orderRepo, api, credentials, queuedCallbacks, new FakeCredentialEncryptionService(), new FakeMonobankSignatureService(),
            saveStoredPaymentMethod, NullLogger<ReconcileMonobankInvoicesHandler>.Instance);

        var maxAge = TimeSpan.FromHours(24);
        var replayed = await reconcile.HandleReplayAsync(
            new ReplayQueuedMonobankCallbacksCommand(DateTimeOffset.UtcNow + maxAge + TimeSpan.FromMinutes(1), maxAge), CancellationToken.None);

        Assert.Equal(0, replayed);

        var queued = await queuedCallbacks.FindAsync(Tenant, new MonobankInvoiceId("inv_stale"), isWalletCallback: false, CancellationToken.None);
        Assert.Equal(QueuedCallbackStatus.Expired, queued!.Status);
    }

    [Fact]
    public async Task ProcessMonobankCallback_FailureStatus_MarksPaymentFailed()
    {
        var repo = new FakePaymentRepository();
        var api = new FakeMonobankApiClient { InvoiceId = "inv_fail" };
        var orderRepo = new FakeOrderRepository();
        await new CreateMonobankInvoiceHandler(repo, Fakes.Orders(orderRepo), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "cb-fail", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);

        var sig = new FakeMonobankSignatureService();
        var saveStoredPaymentMethod = new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher());
        await new ProcessMonobankCallbackHandler(repo, orderRepo, new FakePaymentProviderCredentialResolver(), sig, saveStoredPaymentMethod, new FakeQueuedMonobankCallbackRepository(), new FakeCredentialEncryptionService(), NullLogger<ProcessMonobankCallbackHandler>.Instance).HandleAsync(
            new ProcessMonobankCallbackCommand("inv_fail", "failure", "decline", "{}", "sig"),
            CancellationToken.None);

        var payment = await repo.FindByMonobankInvoiceIdAsync(new MonobankInvoiceId("inv_fail"), CancellationToken.None);
        Assert.Equal(PaymentStatus.Failed, payment!.Status);
    }

    // #5060 — monobank's webhook delivery is unordered, so a stale `failure` can arrive before the fresher
    // `success` for the same invoice. Before this fix, the second callback was silently swallowed
    // (MarkCompletedByMonobank no-ops once the row is already terminal) and the client was charged with
    // nothing to show. The fix does not flip the row back to Completed either — the Failed callback's own
    // consequences (seat release, membership cancellation) already fired and are not reversed here — it
    // moves straight to RefundOwed so the money is tracked as owed back.
    [Fact]
    public async Task ProcessMonobankCallback_SuccessAfterTheGraceLapsed_MovesPaymentToRefundOwedInsteadOfSwallowingIt()
    {
        var repo = new FakePaymentRepository();
        var api = new FakeMonobankApiClient { InvoiceId = "inv_race" };
        var orderRepo = new FakeOrderRepository();
        await new CreateMonobankInvoiceHandler(repo, Fakes.Orders(orderRepo), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "cb-race", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);

        var sig = new FakeMonobankSignatureService();
        var saveStoredPaymentMethod = new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher());
        var handler = new ProcessMonobankCallbackHandler(repo, orderRepo, new FakePaymentProviderCredentialResolver(), sig, saveStoredPaymentMethod, new FakeQueuedMonobankCallbackRepository(), new FakeCredentialEncryptionService(), NullLogger<ProcessMonobankCallbackHandler>.Instance);

        // The stale callback arrives first (delivery order, not modifiedDate order).
        await handler.HandleAsync(
            new ProcessMonobankCallbackCommand("inv_race", "failure", "decline", "{}", "sig"),
            CancellationToken.None);

        var afterFailure = await repo.FindByMonobankInvoiceIdAsync(new MonobankInvoiceId("inv_race"), CancellationToken.None);
        Assert.Equal(PaymentStatus.Failed, afterFailure!.Status);
        afterFailure.LapseAfterFailure(new DateTimeOffset(2026, 11, 19, 12, 0, 0, TimeSpan.Zero));

        // The genuine, fresher settlement arrives second.
        await handler.HandleAsync(
            new ProcessMonobankCallbackCommand("inv_race", "success", null, "{}", "sig"),
            CancellationToken.None);

        var payment = await repo.FindByMonobankInvoiceIdAsync(new MonobankInvoiceId("inv_race"), CancellationToken.None);
        Assert.Equal(PaymentStatus.RefundOwed, payment!.Status);
        Assert.Equal(RefundOwedReason.LateSettlementAfterFailure, payment.RefundReason);
        Assert.NotNull(payment.CompletedAt); // the charge genuinely completed — kept, not discarded
        Assert.NotNull(payment.RefundOwedAt);
    }

    // #10908 — a success inside the failure grace window completes the payment instead of owing it back.
    [Fact]
    public async Task ProcessMonobankCallback_SuccessInsideTheGrace_CompletesThePayment()
    {
        var repo = new FakePaymentRepository();
        var api = new FakeMonobankApiClient { InvoiceId = "inv_grace" };
        var orderRepo = new FakeOrderRepository();
        await new CreateMonobankInvoiceHandler(repo, Fakes.Orders(orderRepo), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "cb-grace", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);

        var sig = new FakeMonobankSignatureService();
        var saveStoredPaymentMethod = new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher());
        var handler = new ProcessMonobankCallbackHandler(repo, orderRepo, new FakePaymentProviderCredentialResolver(), sig, saveStoredPaymentMethod, new FakeQueuedMonobankCallbackRepository(), new FakeCredentialEncryptionService(), NullLogger<ProcessMonobankCallbackHandler>.Instance);

        await handler.HandleAsync(new ProcessMonobankCallbackCommand("inv_grace", "failure", "63", "{}", "sig"), CancellationToken.None);
        await handler.HandleAsync(new ProcessMonobankCallbackCommand("inv_grace", "success", null, "{}", "sig"), CancellationToken.None);

        var payment = await repo.FindByMonobankInvoiceIdAsync(new MonobankInvoiceId("inv_grace"), CancellationToken.None);
        Assert.Equal(PaymentStatus.Completed, payment!.Status);
        Assert.Null(payment.RefundReason);
        Assert.Empty(payment.DomainEvents.OfType<MonobankPaymentSettledAfterFailure>());
    }

    // #5064 — whether the xmin token itself rejects a concurrent writer is proved against a real database
    // elsewhere (PaymentConcurrencyRaceTests). What this covers is the ONLY thing a fake can prove: that
    // losing the race does not throw or silently drop the settlement — the handler reloads and reapplies
    // the same transition, and the payment ends up Completed rather than stuck on whatever the loser saw.
    [Fact]
    public async Task ProcessMonobankCallback_LosesConcurrencyRaceOnce_RetriesAndStillCompletes()
    {
        var repo = new FakePaymentRepository();
        var api = new FakeMonobankApiClient { InvoiceId = "inv_retry" };
        var orderRepo = new FakeOrderRepository();
        await new CreateMonobankInvoiceHandler(repo, Fakes.Orders(orderRepo), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "cb-retry", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);

        repo.NextSaveLosesTheConcurrencyRace = true;
        var findsBefore = repo.FindByMonobankInvoiceIdCallCount;

        var sig = new FakeMonobankSignatureService();
        var saveStoredPaymentMethod = new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher());
        await new ProcessMonobankCallbackHandler(repo, orderRepo, new FakePaymentProviderCredentialResolver(), sig, saveStoredPaymentMethod, new FakeQueuedMonobankCallbackRepository(), new FakeCredentialEncryptionService(), NullLogger<ProcessMonobankCallbackHandler>.Instance).HandleAsync(
            new ProcessMonobankCallbackCommand("inv_retry", "success", null, "{}", "sig"),
            CancellationToken.None);

        // #5064 — a mutation test proved the final-status assertion alone is vacuous (the fake's
        // FindByMonobankInvoiceIdAsync returns the SAME instance the first attempt already mutated). The
        // call-count delta is what actually proves the reload+reapply ran: that call site lives INSIDE the
        // retry block, so deleting the block drops this from 2 to 1.
        Assert.Equal(2, repo.FindByMonobankInvoiceIdCallCount - findsBefore);

        var payment = await repo.FindByMonobankInvoiceIdAsync(new MonobankInvoiceId("inv_retry"), CancellationToken.None);
        Assert.Equal(PaymentStatus.Completed, payment!.Status);
    }

    // #3830 — an INTERMEDIATE status is not a refusal. Monobank's webhook fires on every status change,
    // and the failure branch used to be a bare else, so a hold placed on a live invoice marked the payment
    // Failed. That was invisible while nothing consumed MonobankPaymentFailed; once a subscriber cancels
    // the membership purchase and voids its order on that event, the genuine "success" that follows is
    // swallowed by MarkCompletedByMonobank's IsSettleable guard and the client is charged for nothing.
    //
    // #5052 renamed this from "UnrecognisedStatus": hold and created are now classified explicitly as
    // known non-terminal states rather than falling through to the unknown-word branch. The behaviour
    // asserted here is the same for both branches — the payment is left alone — which is what the name
    // now says.
    [Theory]
    [InlineData("hold")]
    [InlineData("created")]
    [InlineData("some_status_monobank_added_later")]
    public async Task ProcessMonobankCallback_NonSettlingStatus_LeavesThePaymentPending(string status)
    {
        var repo = new FakePaymentRepository();
        var api = new FakeMonobankApiClient { InvoiceId = "inv_hold" };
        var orderRepo = new FakeOrderRepository();
        await new CreateMonobankInvoiceHandler(repo, Fakes.Orders(orderRepo), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "cb-hold", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);

        var sig = new FakeMonobankSignatureService();
        var saveStoredPaymentMethod = new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher());
        await new ProcessMonobankCallbackHandler(repo, orderRepo, new FakePaymentProviderCredentialResolver(), sig, saveStoredPaymentMethod, new FakeQueuedMonobankCallbackRepository(), new FakeCredentialEncryptionService(), NullLogger<ProcessMonobankCallbackHandler>.Instance).HandleAsync(
            new ProcessMonobankCallbackCommand("inv_hold", status, null, "{}", "sig"),
            CancellationToken.None);

        var payment = await repo.FindByMonobankInvoiceIdAsync(new MonobankInvoiceId("inv_hold"), CancellationToken.None);
        Assert.Equal(PaymentStatus.Pending, payment!.Status);

        // And the invoice is still settleable afterwards — the point of leaving it alone. A payment marked
        // Failed here would swallow the real settlement silently, which is the defect, not the status.
        payment.MarkCompletedByMonobank("{}", DateTimeOffset.UtcNow);
        Assert.Equal(PaymentStatus.Completed, payment.Status);
    }

    // #5052 — `processing` used to sit in the SUCCESS branch, so an in-flight invoice settled the payment
    // before the money was confirmed. The status assertion alone would not catch a regression that merely
    // stopped raising the event, so the discriminating assertion is the EVENT: MonobankPaymentCompleted is
    // what grants the membership and confirms the seat, and it must not exist for a non-terminal status.
    [Fact]
    public async Task ProcessMonobankCallback_ProcessingStatus_DoesNotSettleThePayment()
    {
        var repo = new FakePaymentRepository();
        var api = new FakeMonobankApiClient { InvoiceId = "inv_proc" };
        var orderRepo = new FakeOrderRepository();
        await new CreateMonobankInvoiceHandler(repo, Fakes.Orders(orderRepo), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "cb-proc", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);

        var sig = new FakeMonobankSignatureService();
        var saveStoredPaymentMethod = new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher());
        await new ProcessMonobankCallbackHandler(repo, orderRepo, new FakePaymentProviderCredentialResolver(), sig, saveStoredPaymentMethod, new FakeQueuedMonobankCallbackRepository(), new FakeCredentialEncryptionService(), NullLogger<ProcessMonobankCallbackHandler>.Instance).HandleAsync(
            new ProcessMonobankCallbackCommand("inv_proc", "processing", null, "{}", "sig"),
            CancellationToken.None);

        var payment = await repo.FindByMonobankInvoiceIdAsync(new MonobankInvoiceId("inv_proc"), CancellationToken.None);
        Assert.Equal(PaymentStatus.Pending, payment!.Status);
        Assert.DoesNotContain(
            payment.DomainEvents,
            e => e is FlowOS.Modules.Payments.Domain.Events.MonobankPaymentCompleted);
    }

    // The control for the test above: leaving `processing` alone must not have cost us the settlement that
    // follows it. Without this, "never settles on processing" would be satisfied by a handler that never
    // settles at all — monobank's docs allow success to arrive either side of processing, so both orders
    // are asserted rather than the one that reads as natural.
    [Theory]
    [InlineData("processing", "success")]
    [InlineData("success", "processing")]
    public async Task ProcessMonobankCallback_ProcessingAroundSuccess_StillCompletesExactlyOnce(string first, string second)
    {
        var repo = new FakePaymentRepository();
        var api = new FakeMonobankApiClient { InvoiceId = "inv_seq" };
        var orderRepo = new FakeOrderRepository();
        await new CreateMonobankInvoiceHandler(repo, Fakes.Orders(orderRepo), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "cb-seq", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);

        var sig = new FakeMonobankSignatureService();
        var saveStoredPaymentMethod = new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher());
        var handler = new ProcessMonobankCallbackHandler(repo, orderRepo, new FakePaymentProviderCredentialResolver(), sig, saveStoredPaymentMethod, new FakeQueuedMonobankCallbackRepository(), new FakeCredentialEncryptionService(), NullLogger<ProcessMonobankCallbackHandler>.Instance);

        foreach (var status in new[] { first, second })
        {
            await handler.HandleAsync(
                new ProcessMonobankCallbackCommand("inv_seq", status, null, "{}", "sig"),
                CancellationToken.None);
        }

        var payment = await repo.FindByMonobankInvoiceIdAsync(new MonobankInvoiceId("inv_seq"), CancellationToken.None);
        Assert.Equal(PaymentStatus.Completed, payment!.Status);

        // Exactly one, whichever order they arrived in: the membership must not be granted twice.
        Assert.Single(
            payment.DomainEvents,
            e => e is FlowOS.Modules.Payments.Domain.Events.MonobankPaymentCompleted);
    }

    // The other half of the whitelist: a genuine terminal refusal must still fail the payment, or the
    // guard above would have been "stop failing anything" rather than "stop guessing".
    //
    // `expired` LEFT this theory in #5053 and now has its own test below. It was here because the branch
    // grouped it with the refusals, and that grouping was invisible while the branch was unreachable —
    // monobank's webhook never delivers `expired` (Acquiring doc), so this case only ever passed on a
    // synthetic callback. Making it reachable made the classification real, and an expiry is not a
    // decline: owner ruling on #5053.
    [Theory]
    [InlineData("failure")]
    [InlineData("reversed")]
    public async Task ProcessMonobankCallback_TerminalRefusalStatus_MarksPaymentFailed(string status)
    {
        var repo = new FakePaymentRepository();
        var api = new FakeMonobankApiClient { InvoiceId = "inv_term" };
        var orderRepo = new FakeOrderRepository();
        await new CreateMonobankInvoiceHandler(repo, Fakes.Orders(orderRepo), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "cb-term", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);

        var sig = new FakeMonobankSignatureService();
        var saveStoredPaymentMethod = new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher());
        await new ProcessMonobankCallbackHandler(repo, orderRepo, new FakePaymentProviderCredentialResolver(), sig, saveStoredPaymentMethod, new FakeQueuedMonobankCallbackRepository(), new FakeCredentialEncryptionService(), NullLogger<ProcessMonobankCallbackHandler>.Instance).HandleAsync(
            new ProcessMonobankCallbackCommand("inv_term", status, "decline", "{}", "sig"),
            CancellationToken.None);

        var payment = await repo.FindByMonobankInvoiceIdAsync(new MonobankInvoiceId("inv_term"), CancellationToken.None);
        Assert.Equal(PaymentStatus.Failed, payment!.Status);
    }

    // #5053 — `expired` expires rather than fails, on BOTH paths. Kept as a callback test even though
    // monobank never sends this word by webhook: the whitelist is shared, so this is what pins the two
    // paths to one answer, and a synthetic callback is the cheapest way to ask the shared code the
    // question. The re-query test above is the one that covers the path this word actually arrives on.
    [Fact]
    public async Task ProcessMonobankCallback_ExpiredStatus_ExpiresRatherThanFails()
    {
        var repo = new FakePaymentRepository();
        var api = new FakeMonobankApiClient { InvoiceId = "inv_exp" };
        var orderRepo = new FakeOrderRepository();
        await new CreateMonobankInvoiceHandler(repo, Fakes.Orders(orderRepo), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "cb-exp", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);

        var saveStoredPaymentMethod = new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher());
        await new ProcessMonobankCallbackHandler(repo, orderRepo, new FakePaymentProviderCredentialResolver(), new FakeMonobankSignatureService(), saveStoredPaymentMethod, new FakeQueuedMonobankCallbackRepository(), new FakeCredentialEncryptionService(), NullLogger<ProcessMonobankCallbackHandler>.Instance).HandleAsync(
            new ProcessMonobankCallbackCommand("inv_exp", "expired", "decline", "{}", "sig"),
            CancellationToken.None);

        var payment = await repo.FindByMonobankInvoiceIdAsync(new MonobankInvoiceId("inv_exp"), CancellationToken.None);
        Assert.Equal(PaymentStatus.Expired, payment!.Status);
        // The FailureCode the callback carried is NOT adopted — nothing was refused.
        Assert.Null(payment.FailureCode);
        Assert.Contains(payment.DomainEvents, e => e is FlowOS.Modules.Payments.Domain.Events.PaymentExpired);
    }

    [Fact]
    public async Task ProcessMonobankCallback_UnknownInvoiceId_IsIgnored()
    {
        var repo = new FakePaymentRepository();
        var orderRepo = new FakeOrderRepository();
        var sig = new FakeMonobankSignatureService();
        var saveStoredPaymentMethod = new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher());

        // Must not throw — unknown invoiceId is silently ignored.
        await new ProcessMonobankCallbackHandler(repo, orderRepo, new FakePaymentProviderCredentialResolver(), sig, saveStoredPaymentMethod, new FakeQueuedMonobankCallbackRepository(), new FakeCredentialEncryptionService(), NullLogger<ProcessMonobankCallbackHandler>.Instance).HandleAsync(
            new ProcessMonobankCallbackCommand("inv_unknown", "success", null, "{}", "sig"),
            CancellationToken.None);
    }

    [Fact]
    public async Task ProcessMonobankCallback_WalletCreated_SavesStoredPaymentMethod()
    {
        var repo = new FakePaymentRepository();
        var api = new FakeMonobankApiClient { InvoiceId = "inv_wallet" };
        var orderRepo = new FakeOrderRepository();
        await new CreateMonobankInvoiceHandler(repo, Fakes.Orders(orderRepo), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "cb-wallet", 10000, "Plan", "https://wh", "https://ret", SaveCard: true),
            CancellationToken.None);

        var sig = new FakeMonobankSignatureService();
        var storedMethods = new FakeStoredPaymentMethodRepository();
        var saveStoredPaymentMethod = new SaveStoredPaymentMethodHandler(storedMethods, new FakeCredentialEncryptionService(), new FakeProviderTokenHasher());
        await new ProcessMonobankCallbackHandler(repo, orderRepo, new FakePaymentProviderCredentialResolver(), sig, saveStoredPaymentMethod, new FakeQueuedMonobankCallbackRepository(), new FakeCredentialEncryptionService(), NullLogger<ProcessMonobankCallbackHandler>.Instance).HandleAsync(
            new ProcessMonobankCallbackCommand(
                "inv_wallet", Status: "", FailureCode: null, RawBody: "{}", XSignBase64: "sig",
                WalletCardToken: "wallet-token-1", WalletId: "wallet-1", WalletStatus: "created", WalletMaskedPan: "444403******1902"),
            CancellationToken.None);

        Assert.Single(storedMethods.Store);
        var saved = storedMethods.Store[0];
        Assert.Equal(Client, saved.ClientId);
        Assert.Equal(Tenant, saved.TenantId);
        Assert.Equal("Visa", saved.Display.Brand);
        Assert.Equal("1902", saved.Display.Last4);
        Assert.Null(saved.Display.ExpiryMonth);

        // A wallet-only webhook (empty Status) must not have touched the payment's own state.
        var payment = await repo.FindByMonobankInvoiceIdAsync(new MonobankInvoiceId("inv_wallet"), CancellationToken.None);
        Assert.Equal(PaymentStatus.Pending, payment!.Status);
    }

    [Fact]
    public async Task ProcessMonobankCallback_WalletCreatedOnAnErasedPayment_StoresNoCard()
    {
        var repo = new FakePaymentRepository();
        var api = new FakeMonobankApiClient { InvoiceId = "inv_wallet_erased" };
        var orderRepo = new FakeOrderRepository();
        await new CreateMonobankInvoiceHandler(repo, Fakes.Orders(orderRepo), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "cb-wallet-erased", 10000, "Plan", "https://wh", "https://ret", SaveCard: true),
            CancellationToken.None);

        (await repo.FindByMonobankInvoiceIdAsync(new MonobankInvoiceId("inv_wallet_erased"), CancellationToken.None))!.Erase(new DateTimeOffset(2026, 10, 29, 12, 0, 0, TimeSpan.Zero));

        var sig = new FakeMonobankSignatureService();
        var storedMethods = new FakeStoredPaymentMethodRepository();
        var saveStoredPaymentMethod = new SaveStoredPaymentMethodHandler(storedMethods, new FakeCredentialEncryptionService(), new FakeProviderTokenHasher());
        await new ProcessMonobankCallbackHandler(repo, orderRepo, new FakePaymentProviderCredentialResolver(), sig, saveStoredPaymentMethod, new FakeQueuedMonobankCallbackRepository(), new FakeCredentialEncryptionService(), NullLogger<ProcessMonobankCallbackHandler>.Instance).HandleAsync(
            new ProcessMonobankCallbackCommand(
                "inv_wallet_erased", Status: "", FailureCode: null, RawBody: "{}", XSignBase64: "sig",
                WalletCardToken: "wallet-token-1", WalletId: "wallet-1", WalletStatus: "created", WalletMaskedPan: "444403******1902"),
            CancellationToken.None);

        Assert.Empty(storedMethods.Store);
    }

    [Theory]
    [InlineData("failure")]
    [InlineData("reversed")]
    [InlineData("expired")]
    public async Task ProcessMonobankCallback_WalletCreatedOnFailedPayment_StoresNoCard(string status)
    {
        var repo = new FakePaymentRepository();
        var api = new FakeMonobankApiClient { InvoiceId = "inv_wallet_failed" };
        var orderRepo = new FakeOrderRepository();
        await new CreateMonobankInvoiceHandler(repo, Fakes.Orders(orderRepo), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "cb-wallet-failed", 10000, "Plan", "https://wh", "https://ret", SaveCard: true),
            CancellationToken.None);

        var storedMethods = new FakeStoredPaymentMethodRepository();
        var saveStoredPaymentMethod = new SaveStoredPaymentMethodHandler(storedMethods, new FakeCredentialEncryptionService(), new FakeProviderTokenHasher());
        await new ProcessMonobankCallbackHandler(repo, orderRepo, new FakePaymentProviderCredentialResolver(), new FakeMonobankSignatureService(), saveStoredPaymentMethod, new FakeQueuedMonobankCallbackRepository(), new FakeCredentialEncryptionService(), NullLogger<ProcessMonobankCallbackHandler>.Instance).HandleAsync(
            new ProcessMonobankCallbackCommand(
                "inv_wallet_failed", Status: status, FailureCode: "err", RawBody: "{}", XSignBase64: "sig",
                WalletCardToken: "wallet-token-1", WalletId: "wallet-1", WalletStatus: "created", WalletMaskedPan: "444403******1902"),
            CancellationToken.None);

        Assert.Empty(storedMethods.Store);
    }

    // #2371 — an empty Status is legitimate only for a wallet-creation ping. A callback with neither a
    // payment status nor a wallet-created event is the genuinely-unexpected case; instead of silently
    // leaving the payment Pending it must be surfaced (logged), so a garbled/malformed webhook is visible.
    [Fact]
    public async Task ProcessMonobankCallback_EmptyStatusAndNoWallet_LogsWarning_AndLeavesPaymentPending()
    {
        var repo = new FakePaymentRepository();
        var api = new FakeMonobankApiClient { InvoiceId = "inv_unexpected" };
        var orderRepo = new FakeOrderRepository();
        await new CreateMonobankInvoiceHandler(repo, Fakes.Orders(orderRepo), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "cb-unexpected", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);

        var sig = new FakeMonobankSignatureService();
        var saveStoredPaymentMethod = new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher());
        var logger = new CapturingLogger<ProcessMonobankCallbackHandler>();
        await new ProcessMonobankCallbackHandler(repo, orderRepo, new FakePaymentProviderCredentialResolver(), sig, saveStoredPaymentMethod, new FakeQueuedMonobankCallbackRepository(), new FakeCredentialEncryptionService(), logger).HandleAsync(
            new ProcessMonobankCallbackCommand("inv_unexpected", Status: "", FailureCode: null, RawBody: "{}", XSignBase64: "sig"),
            CancellationToken.None);

        Assert.Contains(logger.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Warning);
        var payment = await repo.FindByMonobankInvoiceIdAsync(new MonobankInvoiceId("inv_unexpected"), CancellationToken.None);
        Assert.Equal(PaymentStatus.Pending, payment!.Status);
    }

    // ── LiqPaySignatureService unit tests ─────────────────────────────────

    [Fact]
    public void LiqPaySignature_ComputeAndVerify_RoundTrip()
    {
        var service = new FlowOS.Modules.Payments.Infrastructure.LiqPay.LiqPaySignatureService();
        var data = service.EncodeData(new { order_id = "1", amount = "100.00" });
        var sig = service.ComputeSignature(data, "test_key");
        Assert.True(service.VerifySignature(data, sig, "test_key"));
    }

    [Fact]
    public void LiqPaySignature_TamperedData_FailsVerification()
    {
        var service = new FlowOS.Modules.Payments.Infrastructure.LiqPay.LiqPaySignatureService();
        var data = service.EncodeData(new { order_id = "1" });
        var sig = service.ComputeSignature(data, "test_key");
        Assert.False(service.VerifySignature("tampered_data", sig, "test_key"));
    }

    // #794: an unconfigured key must not throw at the call site outside of signing (the payments area
    // resolves and renders); signing fails only when actually attempted, with a typed domain error (not a raw 500).
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void LiqPaySignature_UnconfiguredKey_FailsOnSignOnly(string key)
    {
        var service = new FlowOS.Modules.Payments.Infrastructure.LiqPay.LiqPaySignatureService();

        // EncodeData needs no key, so it still works.
        var data = service.EncodeData(new { order_id = "1" });

        var ex = Assert.Throws<InvalidOperationException>(() => service.ComputeSignature(data, key));
        Assert.Equal(
            FlowOS.BuildingBlocks.Application.Errors.DomainErrorCodes.Payment.LiqPayNotConfigured,
            ex.Message);
    }

    // ── Provider verification stamp (#3388) ───────────────────────────────
    //
    // LastVerifiedAt separates "configured" from "confirmed working", so it is stamped only where the
    // PROVIDER demonstrated it accepts the tenant's credential. The control cases are the point of the
    // field: a path that proves nothing must leave it null.

    // #4601 — a connection whose credential the provider has demonstrably accepted (LastVerifiedAt set).
    // The INV-PAY-012 guard speaks only for such a credential: while the provider has never taken
    // anything, a Pending row it never acknowledged is not money in flight and must not hold the lock.
    private static PaymentProviderConnection ProvenConnectionTo(PaymentProvider provider)
    {
        var connection = ConnectedTo(provider);
        connection.MarkVerified(DateTimeOffset.UtcNow);
        return connection;
    }

    // #10997 — the sandbox word is kept on the connection although it settles nothing, and a real success takes it back.
    [Fact]
    public async Task ProcessLiqPayCallback_SandboxMarksTheConnectionAsInTestMode_AndASuccessClearsIt()
    {
        var sig = new FakeSignatureService();
        var connection = ConnectedTo(PaymentProvider.LiqPay);
        var repo = new FakePaymentRepository();
        await APendingLiqPayPaymentAsync(repo, sig, "order-mode");
        var handler = LiqPayCallback(repo, sig, Connections(connection));

        var held = await handler.HandleAsync(
            new ProcessLiqPayCallbackCommand(Tenant, "data", "sig", "order-mode", "sandbox", null), CancellationToken.None);

        Assert.Equal(nameof(PaymentStatus.Pending), held.Status);
        Assert.NotNull(connection.TestModeSeenAt);

        await handler.HandleAsync(
            new ProcessLiqPayCallbackCommand(Tenant, "data", "sig", "order-mode", "success", null), CancellationToken.None);

        Assert.Null(connection.TestModeSeenAt);
    }

    [Fact]
    public async Task ExpireStalePayments_ASandboxStatusAnswer_MarksTheConnectionAsInTestMode()
    {
        var sig = new FakeSignatureService();
        var connection = ConnectedTo(PaymentProvider.LiqPay);
        var repo = new FakePaymentRepository();
        await APendingLiqPayPaymentAsync(repo, sig, "order-mode-check");
        var check = new CheckLiqPayChargeHandler(
            repo, new FakeOrderRepository(), new FakeLiqPayStatusClient { Answer = id => $"{{\"order_id\":\"{id}\",\"status\":\"sandbox\"}}" },
            LiqPayCallback(repo, sig, Connections(connection)), LiqPayCallbackPolicy.Default, NullLogger<CheckLiqPayChargeHandler>.Instance);

        await new ExpireStalePaymentsHandler(repo, check, NullLogger<ExpireStalePaymentsHandler>.Instance)
            .HandleAsync(SweepTwoDaysFromNow(), CancellationToken.None);

        Assert.NotNull(connection.TestModeSeenAt);
    }

    private static PaymentProviderConnection ConnectedTo(PaymentProvider provider) =>
        PaymentProviderConnection.Connect(
            ConnectionOwner.Studio(Tenant), provider, new ProviderCredential("ciphertext"), payoutDestination: null, Guid.NewGuid(), DateTimeOffset.UtcNow);

    private static ProcessLiqPayCallbackHandler LiqPayCallback(
        IPaymentRepository repo, ILiqPaySignatureService sig, IPaymentProviderConnectionRepository connections,
        IOrderRepository? orders = null) =>
        new(repo, orders ?? new FakeOrderRepository(), sig, new FakePaymentProviderCredentialResolver(),
            new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher()),
            connections, NullLogger<ProcessLiqPayCallbackHandler>.Instance);

    private static readonly DateTimeOffset QueueAnchor = new(2026, 11, 22, 9, 0, 0, TimeSpan.Zero);

    private static ProcessLiqPayCallbackHandler QueueingLiqPayCallback(
        IPaymentRepository repo, ILiqPaySignatureService sig, IPaymentProviderCredentialResolver resolver, IQueuedLiqPayCallbackRepository queue) =>
        new(repo, new FakeOrderRepository(), sig, resolver,
            new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher()),
            Connections(), NullLogger<ProcessLiqPayCallbackHandler>.Instance, null, queue, new FakeCredentialEncryptionService(), new FixedClock(QueueAnchor));

    private static ReplayQueuedLiqPayCallbacksHandler ReplayHandler(
        IPaymentRepository repo, ILiqPaySignatureService sig, IPaymentProviderCredentialResolver resolver, IQueuedLiqPayCallbackRepository queue,
        ProcessLiqPayCallbackHandler process) =>
        new(queue, repo, new FakeOrderRepository(), resolver, sig, new FakeCredentialEncryptionService(), process, NullLogger<ReplayQueuedLiqPayCallbacksHandler>.Instance);

    private static string LiqPayData(string orderId, string status) =>
        Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{{\"order_id\":\"{orderId}\",\"status\":\"{status}\"}}"));

    // A checkout that was answered with a refusal — the state the grace sweep is keyed on. Built through
    // the real callback handler rather than by calling MarkFailed directly, so a change to how a refusal is
    // recorded (its status, its FailedAt) breaks these tests before it breaks the sweep.
    private static async Task ARefusedLiqPayPaymentAsync(IPaymentRepository repo, string orderId)
    {
        var sig = new FakeSignatureService();
        await APendingLiqPayPaymentAsync(repo, sig, orderId);

        await LiqPayCallback(repo, sig, Connections()).HandleAsync(
            new ProcessLiqPayCallbackCommand(Tenant, "{}", "sig", orderId, "failure", "card_declined"),
            CancellationToken.None);
    }

    private static Task APendingLiqPayPaymentAsync(
        IPaymentRepository repo, ILiqPaySignatureService sig, string orderId, IOrderRepository? orders = null)
        => new GenerateLiqPayCheckoutHandler(repo, new OrderProvisioner(orders ?? new FakeOrderRepository()), sig, new FakePaymentProviderCredentialResolver(), new FakeProEntitlementQuery(), NullLogger<GenerateLiqPayCheckoutHandler>.Instance).HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, orderId, 10000, "Plan", "https://cb", "https://ret"),
            CancellationToken.None);

    [Fact]
    public async Task GenerateLiqPayCheckout_SignsLocally_SoItNeverStampsTheConnection()
    {
        var sig = new FakeSignatureService();
        var connection = ConnectedTo(PaymentProvider.LiqPay);

        await APendingLiqPayPaymentAsync(new FakePaymentRepository(), sig, "order-checkout-only");

        Assert.Null(connection.LastVerifiedAt);
    }

    [Fact]
    public async Task ProcessLiqPayCallback_ValidSignature_StampsTheConnectionAsVerified()
    {
        var sig = new FakeSignatureService();
        var connection = ConnectedTo(PaymentProvider.LiqPay);
        var repo = new FakePaymentRepository();
        await APendingLiqPayPaymentAsync(repo, sig, "order-verify");

        await LiqPayCallback(repo, sig, Connections(connection)).HandleAsync(
            new ProcessLiqPayCallbackCommand(Tenant, "data", "sig", "order-verify", "success", null),
            CancellationToken.None);

        Assert.NotNull(connection.LastVerifiedAt);
    }

    [Fact]
    public async Task ProcessLiqPayCallback_InvalidSignature_LeavesTheConnectionUnverified()
    {
        var sig = new FakeSignatureService { NextVerifyResult = false };
        var connection = ConnectedTo(PaymentProvider.LiqPay);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            LiqPayCallback(new FakePaymentRepository(), sig, Connections(connection)).HandleAsync(
                new ProcessLiqPayCallbackCommand(Tenant, "data", "bad_sig", "order-unverified", "success", null),
                CancellationToken.None));

        Assert.Null(connection.LastVerifiedAt);
    }

    // A repeat callback returns early without re-applying the transition, but it is still fresh proof the
    // credential works — so the stamp advances and, unlike before, that branch commits.
    [Fact]
    public async Task ProcessLiqPayCallback_OnRepeat_StillStampsTheConnection()
    {
        var sig = new FakeSignatureService();
        var connection = ConnectedTo(PaymentProvider.LiqPay);
        var repo = new FakePaymentRepository();
        await APendingLiqPayPaymentAsync(repo, sig, "order-repeat");

        var connections = new FakeProviderConnectionRepository(connection);
        var handler = LiqPayCallback(repo, sig, connections);
        var command = new ProcessLiqPayCallbackCommand(Tenant, "data", "sig", "order-repeat", "success", null);

        await handler.HandleAsync(command, CancellationToken.None);
        var first = connection.LastVerifiedAt;
        var connectionSavesAfterFirst = connections.SaveCount;
        await handler.HandleAsync(command, CancellationToken.None);

        Assert.NotNull(first);
        Assert.True(connection.LastVerifiedAt >= first);
        // The early-return branch must still commit, or the second callback's proof is thrown away.
        // #5064 moved the stamp-and-commit onto its OWN repository call (decoupled from the payment's
        // save cycle, so DomainEventOutboxInterceptor can't lose the event to a payment-side concurrency
        // retry) — the save that matters now is the connection repository's, not the payment repository's.
        Assert.Equal(connectionSavesAfterFirst + 1, connections.SaveCount);
    }

    // The tenant disconnected the provider between the checkout and the callback. Whatever LiqPay accepted
    // is no longer a live credential, and MarkVerified would refuse — so the callback must not call it.
    [Fact]
    public async Task ProcessLiqPayCallback_DisconnectedConnection_IsNotStampedAndDoesNotThrow()
    {
        var sig = new FakeSignatureService();
        var connection = ConnectedTo(PaymentProvider.LiqPay);
        connection.Disconnect(DateTimeOffset.UtcNow);
        var repo = new FakePaymentRepository();
        await APendingLiqPayPaymentAsync(repo, sig, "order-disconnected");

        var dto = await LiqPayCallback(repo, sig, Connections(connection)).HandleAsync(
            new ProcessLiqPayCallbackCommand(Tenant, "data", "sig", "order-disconnected", "success", null),
            CancellationToken.None);

        Assert.Equal(nameof(PaymentStatus.Completed), dto.Status);
        Assert.Null(connection.LastVerifiedAt);
    }

    [Fact]
    public async Task CreateMonobankInvoice_ProviderAcceptedTheToken_StampsTheConnectionAsVerified()
    {
        var connection = ConnectedTo(PaymentProvider.Monobank);

        await new CreateMonobankInvoiceHandler(
            new FakePaymentRepository(), Fakes.Orders(), new FakeMonobankApiClient(), new FakePaymentProviderCredentialResolver(), Connections(connection), new FakeProEntitlementQuery()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "mono-verify", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);

        Assert.NotNull(connection.LastVerifiedAt);
    }

    // No connection row means the credential came from the platform-wide dev/demo config (ADR-0009), which
    // belongs to no tenant. Nothing to stamp, and nothing must throw looking for it.
    [Fact]
    public async Task CreateMonobankInvoice_NoTenantConnection_StampsNothing()
    {
        var result = await new CreateMonobankInvoiceHandler(
            new FakePaymentRepository(), Fakes.Orders(), new FakeMonobankApiClient(), new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "mono-fallback", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);

        Assert.Equal("https://pay.monobank.ua/inv_fake", result.PageUrl);
    }

    // A monobank connection is not a LiqPay one — a callback for one provider must never stamp the other.
    [Fact]
    public async Task ProcessLiqPayCallback_StampsOnlyTheProviderThatProvedItself()
    {
        var sig = new FakeSignatureService();
        var monobank = ConnectedTo(PaymentProvider.Monobank);
        var repo = new FakePaymentRepository();
        await APendingLiqPayPaymentAsync(repo, sig, "order-wrong-provider");

        await LiqPayCallback(repo, sig, Connections(monobank)).HandleAsync(
            new ProcessLiqPayCallbackCommand(Tenant, "data", "sig", "order-wrong-provider", "success", null),
            CancellationToken.None);

        Assert.Null(monobank.LastVerifiedAt);
    }

    // ── Stale-payment expiry (#3417) ──────────────────────────────────────
    //
    // These close the #3408 deadlock end to end, so they are written as the DEADLOCK, not as three
    // unrelated unit assertions: a stranded Pending row blocked the credential rotation that was the only
    // thing that could ever have let that payment settle. Asserting only "Expire() sets Expired" would
    // pass while the studio stayed locked out — the state change is not the fix, the unblocking is.

    // The clock is moved by the COMMAND, not by backdating a row: Payment.Create stamps CreatedAt from
    // UtcNow and nothing may overwrite it, so a sweep run two days from now is how a fresh row becomes
    // stale in a test. That also keeps the test honest about what the TTL is measured against.
    private static ExpireStalePaymentsCommand SweepTwoDaysFromNow() =>
        new(DateTimeOffset.UtcNow.AddDays(2), TimeSpan.FromHours(24));

    private static CheckLiqPayChargeHandler LiqPayCheck(IPaymentRepository payments, ILiqPayStatusClient status) =>
        new(payments, new FakeOrderRepository(), status, LiqPayCallback(payments, new FakeSignatureService(), Connections()), LiqPayCallbackPolicy.Default,
            NullLogger<CheckLiqPayChargeHandler>.Instance);

    private static ExpireStalePaymentsHandler Expiry(IPaymentRepository payments, ILiqPayStatusClient? status = null) =>
        new(payments, LiqPayCheck(payments, status ?? new FakeLiqPayStatusClient()), NullLogger<ExpireStalePaymentsHandler>.Instance);

    private static RotatePaymentProviderCredentialHandler Rotate(
        IPaymentRepository payments, IPaymentProviderConnectionRepository connections) =>
        new(connections, new FakeCredentialEncryptionService(), payments);

    [Fact]
    public async Task StrandedPendingPayment_BlocksCredentialRotation_UntilItIsExpired()
    {
        var repo = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ProvenConnectionTo(PaymentProvider.LiqPay));
        await APendingLiqPayPaymentAsync(repo, new FakeSignatureService(), "order-stranded");

        // The deadlock as #3408 found it.
        var blocked = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Rotate(repo, connections).HandleAsync(
                new RotatePaymentProviderCredentialCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.LiqPay, "new-key"), CancellationToken.None));
        Assert.Equal("payment.provider_disconnect_blocked_pending_payments", blocked.Message);

        var expired = await Expiry(repo).HandleAsync(SweepTwoDaysFromNow(), CancellationToken.None);
        Assert.Equal(1, expired);

        // The guard is untouched — the row simply stopped being Pending, which is the whole shape of the
        // #3417 fix. (#4544 later scoped the count to the order's PAYEE and #4601 to the rows the provider
        // could actually be holding money on; neither changes what this test asserts, because this
        // credential is proven and this row is its own payee's.)
        await Rotate(repo, connections).HandleAsync(
            new RotatePaymentProviderCredentialCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.LiqPay, "new-key"), CancellationToken.None);
    }

    // #12366 — the callback of a paid checkout never came: the sweep asks before it gives up.
    [Fact]
    public async Task ExpireStalePayments_APaidCheckoutWhoseCallbackWasLost_IsCompletedNotExpired()
    {
        var repo = new FakePaymentRepository();
        await APendingLiqPayPaymentAsync(repo, new FakeSignatureService(), "order-lost-callback");
        var status = new FakeLiqPayStatusClient { Answer = id => $"{{\"order_id\":\"{id}\",\"status\":\"success\"}}" };

        var expired = await Expiry(repo, status).HandleAsync(SweepTwoDaysFromNow(), CancellationToken.None);

        Assert.Equal(0, expired);
        Assert.Equal(PaymentStatus.Completed, (await repo.FindByProviderOrderRefAsync(Tenant, "order-lost-callback", CancellationToken.None))!.Status);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{\"status\":\"processing\"}")]
    [InlineData("not json")]
    [InlineData("{\"order_id\":\"somebody-else\",\"status\":\"success\"}")]
    public async Task ExpireStalePayments_AnUnansweredCheckout_IsHeldUntilTheBound_ThenExpired(string? answer)
    {
        var repo = new FakePaymentRepository();
        await APendingLiqPayPaymentAsync(repo, new FakeSignatureService(), "order-unanswered");
        var status = new FakeLiqPayStatusClient { Answer = _ => answer };

        Assert.Equal(0, await Expiry(repo, status).HandleAsync(SweepTwoDaysFromNow(), CancellationToken.None));
        var created = (await repo.FindByProviderOrderRefAsync(Tenant, "order-unanswered", CancellationToken.None))!.CreatedAt;
        Assert.Equal(1, await Expiry(repo, status).HandleAsync(
            new ExpireStalePaymentsCommand(created.AddDays(4), TimeSpan.FromHours(24)), CancellationToken.None));
    }

    [Fact]
    public async Task ExpireStalePayments_AConfirmedChargeThatCannotBeSaved_IsNeverClosed_HoweverOld()
    {
        var repo = new FakePaymentRepository();
        await APendingLiqPayPaymentAsync(repo, new FakeSignatureService(), "order-paid-unsaved");
        var created = (await repo.FindByProviderOrderRefAsync(Tenant, "order-paid-unsaved", CancellationToken.None))!.CreatedAt;
        var status = new FakeLiqPayStatusClient { Answer = id => $"{{\"order_id\":\"{id}\",\"status\":\"success\"}}" };
        repo.AlwaysLoseTheConcurrencyRace = true;

        var expired = await Expiry(repo, status).HandleAsync(
            new ExpireStalePaymentsCommand(created.AddDays(10), TimeSpan.FromHours(24)), CancellationToken.None);

        Assert.Equal(0, expired);
    }

    // The order read fails while the success is being applied, after the row was already marked Completed.
    [Fact]
    public async Task ExpireStalePayments_ASettlementThatThrowsHalfWay_IsDiscardedBeforeTheNextRow()
    {
        var repo = new FakePaymentRepository();
        await APendingLiqPayPaymentAsync(repo, new FakeSignatureService(), "order-half-applied");
        var status = new FakeLiqPayStatusClient { Answer = id => $"{{\"order_id\":\"{id}\",\"status\":\"success\"}}" };
        var orders = Substitute.For<IOrderRepository>();
        orders.FindAsync(default, default, default).ReturnsForAnyArgs<Task<Order?>>(
            _ => throw new InvalidOperationException("transient failure"));
        var check = new CheckLiqPayChargeHandler(
            repo, new FakeOrderRepository(), status, LiqPayCallback(repo, new FakeSignatureService(), Connections(), orders), LiqPayCallbackPolicy.Default,
            NullLogger<CheckLiqPayChargeHandler>.Instance);
        var sweep = new ExpireStalePaymentsHandler(repo, check, NullLogger<ExpireStalePaymentsHandler>.Instance);

        Assert.Equal(0, await sweep.HandleAsync(SweepTwoDaysFromNow(), CancellationToken.None));
        Assert.Equal(1, repo.DiscardCount);
    }

    [Fact]
    public async Task ExpireStalePayments_ADatabaseFailureWhileAsking_DoesNotCountAsUnpaid()
    {
        var repo = new FakePaymentRepository();
        await APendingLiqPayPaymentAsync(repo, new FakeSignatureService(), "order-db-blip");
        var status = new FakeLiqPayStatusClient { Answer = _ => throw new InvalidOperationException("transient failure") };

        Assert.Equal(0, await Expiry(repo, status).HandleAsync(SweepTwoDaysFromNow(), CancellationToken.None));
    }

    [Fact]
    public async Task ExpireStalePayments_APayeeNobodyCanAsk_IsExpiredAsBefore()
    {
        var repo = new FakePaymentRepository();
        await APendingLiqPayPaymentAsync(repo, new FakeSignatureService(), "order-disconnected");
        var status = new FakeLiqPayStatusClient { Answer = _ => throw new InvalidOperationException("payment.provider_not_connected") };

        Assert.Equal(1, await Expiry(repo, status).HandleAsync(SweepTwoDaysFromNow(), CancellationToken.None));
    }

    [Fact]
    public async Task ExpireStalePayments_ARowTheProviderCallThrowsFor_DoesNotStopTheRest()
    {
        var repo = new FakePaymentRepository();
        await APendingLiqPayPaymentAsync(repo, new FakeSignatureService(), "order-throws");
        await APendingLiqPayPaymentAsync(repo, new FakeSignatureService(), "order-fine");
        var status = new FakeLiqPayStatusClient
        {
            Answer = id => id == "order-throws" ? throw new FormatException("boom") : "{\"status\":\"failure\"}",
        };

        Assert.Equal(1, await Expiry(repo, status).HandleAsync(SweepTwoDaysFromNow(), CancellationToken.None));
    }

    [Fact]
    public async Task LapseFailedPayments_ARetryPaidWithoutACallback_IsCompletedNotLapsed()
    {
        var repo = new FakePaymentRepository();
        await ARefusedLiqPayPaymentAsync(repo, "order-retried");
        var status = new FakeLiqPayStatusClient { Answer = id => $"{{\"order_id\":\"{id}\",\"status\":\"success\"}}" };
        var sweep = new LapseFailedPaymentsHandler(
            repo, Reconcile(repo, new FakeOrderRepository(), new FakeMonobankApiClient()), LiqPayCheck(repo, status),
            NullLogger<LapseFailedPaymentsHandler>.Instance);

        var failedAt = (await repo.FindByProviderOrderRefAsync(Tenant, "order-retried", CancellationToken.None))!.FailedAt!.Value;
        var lapsed = await sweep.HandleAsync(new LapseFailedPaymentsCommand(failedAt.AddHours(2), TimeSpan.FromMinutes(30)), CancellationToken.None);

        Assert.Equal(0, lapsed);
        Assert.Equal(PaymentStatus.Completed, (await repo.FindByProviderOrderRefAsync(Tenant, "order-retried", CancellationToken.None))!.Status);
    }

    // #5064 — a lost race against an authoritative writer (a webhook, the host's manual Accept) must be
    // skipped, not thrown, and must not stop the sweep from continuing with the REST of its batch. The
    // real xmin-token race is proved against a real database elsewhere (PaymentConcurrencyRaceTests);
    // this is the call-site behavior nothing else covers.
    [Fact]
    public async Task ExpireStalePayments_SkipsARowThatLostTheConcurrencyRace_AndStillExpiresTheRest()
    {
        var repo = new FakePaymentRepository();
        await APendingLiqPayPaymentAsync(repo, new FakeSignatureService(), "order-raced");
        await APendingLiqPayPaymentAsync(repo, new FakeSignatureService(), "order-not-raced");

        repo.NextSaveLosesTheConcurrencyRace = true;

        var expired = await Expiry(repo)
            .HandleAsync(SweepTwoDaysFromNow(), CancellationToken.None);

        // One row lost its race (not counted, not thrown); the sibling row in the same batch still
        // settles — a single conflict must not poison the rest of the sweep.
        Assert.Equal(1, expired);
    }

    // #10905 (audit B, H3) — a refund attempt still Pending after the TTL has an UNKNOWN outcome (money may already have left); expiring it freed the
    // pending-refund slot for a second refund and hid it from the reconcilers, which only select Pending. The sweep leaves it for them.
    [Fact]
    public async Task ExpireStalePayments_NeverExpiresAPendingRefundAttempt_ButStillExpiresChargesInTheSameBatch()
    {
        var repo = new FakePaymentRepository();
        await APendingLiqPayPaymentAsync(repo, new FakeSignatureService(), "order-abandoned-charge");

        var now = new DateTimeOffset(2026, 11, 19, 8, 30, 0, TimeSpan.Zero);
        var original = Payment.Create(Tenant, OrderId.New(), Client, "order-refunded", 10000, "Plan", provider: PaymentProvider.LiqPay);
        original.MarkCompleted("callback", now);
        original.MarkRefundOwed(RefundOwedReason.BookingCancelled, now);
        var attempt = Payment.CreateRefundAttempt(Tenant, original.OrderId, original, 10000, "order-refunded:refund:1", "host_settled", now);
        await repo.AddAsync(attempt, CancellationToken.None);

        var expired = await Expiry(repo)
            .HandleAsync(SweepTwoDaysFromNow(), CancellationToken.None);

        Assert.Equal(1, expired);
        Assert.Equal(PaymentStatus.Pending, attempt.Status);
    }

    // The control, and the one that would catch a TTL applied to the wrong field or a sweep that expires
    // everything it finds: a payment still inside its window must survive, and must still block.
    [Fact]
    public async Task PaymentInsideItsWindow_IsNotExpired_AndStillBlocksRotation()
    {
        var repo = new FakePaymentRepository();
        var connections = new FakeProviderConnectionRepository(ProvenConnectionTo(PaymentProvider.LiqPay));
        await APendingLiqPayPaymentAsync(repo, new FakeSignatureService(), "order-in-flight");

        var expired = await Expiry(repo).HandleAsync(
            new ExpireStalePaymentsCommand(DateTimeOffset.UtcNow, TimeSpan.FromHours(24)), CancellationToken.None);

        Assert.Equal(0, expired);
        Assert.Equal(1, await repo.CountByTenantAsync(Tenant, PaymentStatus.Pending, CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Rotate(repo, connections).HandleAsync(
                new RotatePaymentProviderCredentialCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.LiqPay, "new-key"), CancellationToken.None));
    }

    // #3832 / owner ruling on #3845 — the grace half. A refusal must NOT be swept the moment it happens:
    // the client is at the checkout reaching for a second card, and the sweep is what takes their seat.
    [Fact]
    public async Task ARefusalInsideItsGraceWindow_IsNotLapsed()
    {
        var repo = new FakePaymentRepository();
        await ARefusedLiqPayPaymentAsync(repo, "order-just-declined");

        var lapsed = await Lapse(repo, new FakeOrderRepository(), new FakeMonobankApiClient()).HandleAsync(
            new LapseFailedPaymentsCommand(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(30)), CancellationToken.None);

        Assert.Equal(0, lapsed);
    }

    // The other side of the same window, and the bug #3832 was filed for: without this sweep a refused row
    // is unreachable forever — Payment.Expire requires Pending, so the expiry sweep can never see it.
    [Fact]
    public async Task ARefusalPastItsGraceWindow_IsLapsedOnce()
    {
        var repo = new FakePaymentRepository();
        await ARefusedLiqPayPaymentAsync(repo, "order-declined-and-left");

        var sweep = new LapseFailedPaymentsCommand(DateTimeOffset.UtcNow.AddHours(2), TimeSpan.FromMinutes(30));

        Assert.Equal(1, await Lapse(repo, new FakeOrderRepository(), new FakeMonobankApiClient()).HandleAsync(sweep, CancellationToken.None));

        // At-least-once: the second sweep finds the same row and must not lapse it again.
        Assert.Equal(0, await Lapse(repo, new FakeOrderRepository(), new FakeMonobankApiClient()).HandleAsync(sweep, CancellationToken.None));
    }

    // #12363 — rows are ordered by FailedAt, so a row that throws is first on every tick: it must not stop the ones behind it.
    [Fact]
    public async Task LapseFailedPayments_ARowThatThrows_IsDiscarded_AndTheRestStillLapse()
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var broken = await ARefusedMonobankInvoiceAsync(repo, orders, "mono-broken");
        await ARefusedLiqPayPaymentAsync(repo, "order-behind-it");
        var api = new FakeMonobankApiClient { ThrowsOnFirstStatusCall = new System.Security.Cryptography.CryptographicException("key ring") };

        var lapsed = await Lapse(repo, orders, api).HandleAsync(LapseSweepLater(), CancellationToken.None);

        Assert.Equal(1, lapsed);
        Assert.Null(broken.FailureLapsedAt);
        Assert.Equal(1, repo.DiscardCount);
    }

    // #12363 — a revoked token answers nothing on every tick; past the bound the row is closed and said out loud.
    [Theory]
    [InlineData(23, 0)]
    [InlineData(25, 1)]
    public async Task LapseFailedPayments_AMonobankRowNothingAnswersFor_IsHeldOnlyForTheBound(int hoursPastGrace, int expected)
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var payment = await ARefusedMonobankInvoiceAsync(repo, orders, "mono-unanswered");
        var grace = TimeSpan.FromMinutes(30);

        var lapsed = await Lapse(repo, orders, new FakeMonobankApiClient()).HandleAsync(
            new LapseFailedPaymentsCommand(payment.FailedAt!.Value + grace + TimeSpan.FromHours(hoursPastGrace), grace), CancellationToken.None);

        Assert.Equal(expected, lapsed);
    }

    // #10908 — a refused Monobank invoice can still be paid on the same page until its validity ends; past the grace but inside the validity the row is held
    // (seat kept, no second invoice), and the provider is not even asked. Past the validity the ordinary lapse runs.
    [Theory]
    [InlineData(40, 0)]
    [InlineData(75, 1)]
    public async Task LapseFailedPayments_ARefusedMonobankInvoiceStillPayable_IsHeldUntilItsValidityEnds(int minutesAfterCreation, int expected)
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var payment = await APendingMonobankInvoiceAsync(repo, orders, "mono-declined-in-validity");
        payment.MarkFailedByMonobank("63", "{\"status\":\"failure\",\"errCode\":\"63\"}", payment.CreatedAt + TimeSpan.FromMinutes(5));
        var api = new FakeMonobankApiClient { StatusResult = new MonobankInvoiceStatusResult("failure", "63", "{\"status\":\"failure\",\"errCode\":\"63\"}") };

        var lapsed = await Lapse(repo, orders, api).HandleAsync(
            new LapseFailedPaymentsCommand(payment.CreatedAt + TimeSpan.FromMinutes(minutesAfterCreation), TimeSpan.FromMinutes(30)), CancellationToken.None);

        Assert.Equal(expected, lapsed);
        Assert.Equal(expected == 1, payment.FailureLapsedAt is not null);
        Assert.Equal(expected == 1, api.LastStatusInvoiceId is not null);
    }

    private static LapseFailedPaymentsHandler Lapse(IPaymentRepository payments, IOrderRepository orders, IMonobankApiClient api) =>
        new(payments, Reconcile(payments, orders, api), LiqPayCheck(payments, new FakeLiqPayStatusClient()), NullLogger<LapseFailedPaymentsHandler>.Instance);

    private static async Task<Payment> ARefusedMonobankInvoiceAsync(IPaymentRepository repo, IOrderRepository orders, string orderRef)
    {
        var payment = await APendingMonobankInvoiceAsync(repo, orders, orderRef);
        var refusal = new FakeMonobankApiClient { StatusResult = new MonobankInvoiceStatusResult("failure", "63", "{\"status\":\"failure\",\"errCode\":\"63\"}") };
        await Reconcile(repo, orders, refusal).HandleAsync(SweepPastValidity(), CancellationToken.None);
        Assert.Equal(PaymentStatus.Failed, payment.Status);
        return payment;
    }

    private static LapseFailedPaymentsCommand LapseSweepLater() => new(new DateTimeOffset(2099, 1, 1, 0, 0, 0, TimeSpan.Zero), TimeSpan.FromMinutes(30));

    // #10905 (audit B2) — a refused Monobank row used to be lapsed (seat released) without asking the provider; a payer who retried on the same invoice and whose
    // `success` webhook was lost was charged with nothing finding it. The lapse sweep now asks first, and a success is applied as a success after a failure.
    [Fact]
    public async Task ARefusedMonobankInvoice_ThatMonobankReportsPaid_IsNotLapsed_AndIsCompleted()
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var payment = await ARefusedMonobankInvoiceAsync(repo, orders, "mono-paid-on-retry");
        var api = new FakeMonobankApiClient { StatusResult = new MonobankInvoiceStatusResult("success", null, "{\"status\":\"success\"}") };

        var lapsed = await Lapse(repo, orders, api).HandleAsync(LapseSweepLater(), CancellationToken.None);

        Assert.Equal(0, lapsed);
        Assert.Equal(1, api.StatusCalls);
        Assert.Equal(PaymentStatus.Completed, payment.Status); // #10908 — not yet lapsed, so nothing was undone: an ordinary success
        Assert.Null(payment.FailureLapsedAt);
    }

    [Fact]
    public async Task ARefusedMonobankInvoice_ThatMonobankStillReportsRefused_IsLapsed()
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var payment = await ARefusedMonobankInvoiceAsync(repo, orders, "mono-still-refused");
        var api = new FakeMonobankApiClient { StatusResult = new MonobankInvoiceStatusResult("failure", "63", "{\"status\":\"failure\"}") };

        var lapsed = await Lapse(repo, orders, api).HandleAsync(LapseSweepLater(), CancellationToken.None);

        Assert.Equal(1, lapsed);
        Assert.Equal(1, api.StatusCalls);
        Assert.NotNull(payment.FailureLapsedAt);
    }

    // Tesseract's review of #10916 — a retry on the same invoice that is still in flight (created / processing / hold) must not be lapsed under: the seat would be released
    // beneath a payment that may be about to land. An unrecognised word is no claim either. Both defer the lapse a tick.
    [Theory]
    [InlineData("created")]
    [InlineData("processing")]
    [InlineData("hold")]
    [InlineData("some_new_status")]
    public async Task ARefusedMonobankInvoice_WithARetryStillInFlight_IsNotLapsedThisTick(string status)
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var payment = await ARefusedMonobankInvoiceAsync(repo, orders, $"mono-in-flight-{status}");
        var api = new FakeMonobankApiClient { StatusResult = new MonobankInvoiceStatusResult(status, null, "{}") };

        var lapsed = await Lapse(repo, orders, api).HandleAsync(LapseSweepLater(), CancellationToken.None);

        Assert.Equal(0, lapsed);
        Assert.Equal(PaymentStatus.Failed, payment.Status);
        Assert.Null(payment.FailureLapsedAt);
    }

    // Unknown is not a claim: a status query that reached nobody says nothing about the invoice, and lapsing on it is the answer that cannot be walked back.
    [Fact]
    public async Task ARefusedMonobankInvoice_WhenMonobankCannotBeReached_IsNotLapsedThisTick_ButIsOnTheNext()
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var payment = await ARefusedMonobankInvoiceAsync(repo, orders, "mono-unreachable");
        var api = new FakeMonobankApiClient { StatusResult = null };

        var withinTheBound = new LapseFailedPaymentsCommand(payment.FailedAt!.Value.AddHours(2), TimeSpan.FromMinutes(30));
        Assert.Equal(0, await Lapse(repo, orders, api).HandleAsync(withinTheBound, CancellationToken.None));
        Assert.Null(payment.FailureLapsedAt);
        Assert.Equal(PaymentStatus.Failed, payment.Status);

        api.StatusResult = new MonobankInvoiceStatusResult("failure", "63", "{\"status\":\"failure\"}");

        Assert.Equal(1, await Lapse(repo, orders, api).HandleAsync(LapseSweepLater(), CancellationToken.None));
        Assert.NotNull(payment.FailureLapsedAt);
    }

    [Fact]
    public async Task Sweep_WithNothingStale_SavesNothing()
    {
        var repo = new FakePaymentRepository();
        await APendingLiqPayPaymentAsync(repo, new FakeSignatureService(), "order-in-flight");
        var before = repo.SaveCount;

        await Expiry(repo).HandleAsync(
            new ExpireStalePaymentsCommand(DateTimeOffset.UtcNow, TimeSpan.FromHours(24)), CancellationToken.None);

        Assert.Equal(before, repo.SaveCount);
    }

    // A late callback still settles the row the sweep gave up on. The domain guard is covered in
    // PaymentExpiryTests; this asserts the CALLBACK HANDLER reaches it rather than refusing first — the
    // money moved at the bank, and FlowOS not recording it is the worst outcome in this whole issue.
    [Fact]
    public async Task LiqPayCallback_ArrivingAfterExpiry_StillCompletesThePayment()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        await APendingLiqPayPaymentAsync(repo, sig, "order-late-callback");
        await Expiry(repo).HandleAsync(SweepTwoDaysFromNow(), CancellationToken.None);

        await LiqPayCallback(repo, sig, new FakeProviderConnectionRepository(ConnectedTo(PaymentProvider.LiqPay)))
            .HandleAsync(
                new ProcessLiqPayCallbackCommand(Tenant, "data", "signature", "order-late-callback", "success", null),
                CancellationToken.None);

        var payment = await repo.FindByProviderOrderRefAsync(Tenant, "order-late-callback", CancellationToken.None);
        Assert.Equal(PaymentStatus.Completed, payment!.Status);
    }

    // #5891 — Monobank counterpart. Same claim, the other rail: the callback handler must still reach and
    // apply the transition on a row the expiry sweep already gave up on, not refuse because it is Expired.
    [Fact]
    public async Task MonobankCallback_ArrivingAfterExpiry_StillCompletesThePayment()
    {
        var repo = new FakePaymentRepository();
        var orderRepo = new FakeOrderRepository();
        var api = new FakeMonobankApiClient { InvoiceId = "inv_late" };
        await new CreateMonobankInvoiceHandler(repo, Fakes.Orders(orderRepo), api, new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "mono-order-late-callback", 10000, "Class", "https://wh", "https://ret"),
            CancellationToken.None);

        await Expiry(repo).HandleAsync(SweepTwoDaysFromNow(), CancellationToken.None);

        var sig = new FakeMonobankSignatureService();
        var saveStoredPaymentMethod = new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher());
        await new ProcessMonobankCallbackHandler(repo, orderRepo, new FakePaymentProviderCredentialResolver(), sig, saveStoredPaymentMethod, new FakeQueuedMonobankCallbackRepository(), new FakeCredentialEncryptionService(), NullLogger<ProcessMonobankCallbackHandler>.Instance).HandleAsync(
            new ProcessMonobankCallbackCommand("inv_late", "success", null, "{}", "sig"),
            CancellationToken.None);

        var payment = await repo.FindByMonobankInvoiceIdAsync(new MonobankInvoiceId("inv_late"), CancellationToken.None);
        Assert.Equal(PaymentStatus.Completed, payment!.Status);
    }

    // ── Host manual Accept (#5064) ─────────────────────────────────────────
    [Fact]
    public async Task AcceptPayment_HappyPath_MarksAccepted()
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        await APendingLiqPayPaymentAsync(repo, new FakeSignatureService(), "order-accept-happy", orders);
        var payment = await repo.FindByProviderOrderRefAsync(Tenant, "order-accept-happy", CancellationToken.None);

        await new AcceptPaymentHandler(repo, orders).HandleAsync(
            new AcceptPaymentCommand(Tenant, ConnectionOwner.Studio(Tenant), payment!.Id, "cash"), CancellationToken.None);

        Assert.Equal(PaymentStatus.Accepted, payment.Status);
    }

    // A host clicking Accept is a human asserting something about a row they are looking at RIGHT NOW —
    // unlike a background sweep or a webhook, a lost race here must surface rather than silently replay
    // the host's assertion against state they have not seen (the row may have just been auto-settled by
    // a webhook, or presumed abandoned by the expiry sweep).
    [Fact]
    public async Task AcceptPayment_LosesConcurrencyRace_ThrowsConcurrentModification()
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        await APendingLiqPayPaymentAsync(repo, new FakeSignatureService(), "order-accept-race", orders);
        var payment = await repo.FindByProviderOrderRefAsync(Tenant, "order-accept-race", CancellationToken.None);

        repo.NextSaveLosesTheConcurrencyRace = true;

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new AcceptPaymentHandler(repo, orders).HandleAsync(
                new AcceptPaymentCommand(Tenant, ConnectionOwner.Studio(Tenant), payment!.Id, "cash"), CancellationToken.None));

        Assert.Equal(DomainErrorCodes.Payment.ConcurrentModification, ex.Message);
    }

    // A host attesting a manual refund is the same kind of human assertion as Accept — a lost race
    // surfaces rather than silently replaying the attestation against state they have not seen.
    [Fact]
    public async Task RefundPayment_LosesConcurrencyRace_ThrowsConcurrentModification()
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        await APendingLiqPayPaymentAsync(repo, new FakeSignatureService(), "order-refund-race", orders);
        var payment = await repo.FindByProviderOrderRefAsync(Tenant, "order-refund-race", CancellationToken.None);
        payment!.MarkCompleted("{}", DateTimeOffset.UtcNow);

        repo.NextSaveLosesTheConcurrencyRace = true;

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new RefundPaymentHandler(repo, orders).HandleAsync(
                new RefundPaymentCommand(Tenant, ConnectionOwner.Studio(Tenant), payment.Id, "goodwill", "host-1", "manual-ref-1"), CancellationToken.None));

        Assert.Equal(DomainErrorCodes.Payment.ConcurrentModification, ex.Message);
    }

    // ── Monobank invoice reconciliation (#5053) ───────────────────────────
    //
    // Written as the two holes the issue names, not as "the handler sets a status". `expired` is the ONE
    // word monobank's webhook never delivers (the Acquiring doc says the callback fires on every status
    // change «окрім статусу expired»), so before this sweep existed the callback handler's expired branch
    // was unreachable and the only thing that ever noticed was PaymentExpiryWorker's LOCAL 24h clock —
    // 23 hours after the invoice was already dead at the provider, with INV-PAY-012 holding credential
    // rotation shut for the whole of that window. The lost-callback case is worse: a payment that
    // SUCCEEDED was presumed abandoned.

    // The clock is moved by the COMMAND, for the same reason SweepTwoDaysFromNow does it: CreatedAt is
    // stamped by Payment.Create from UtcNow and nothing may overwrite it.
    private static ReconcileMonobankInvoicesCommand SweepPastValidity() =>
        new(DateTimeOffset.UtcNow.AddHours(2), TimeSpan.FromMinutes(70), MaxAge);

    // The window's older edge, mirroring MonobankInvoiceReconciliationWorker.MaxAge (#5073) — the
    // expiry TTL plus two of that reaper's sweep intervals, so this bound never fires ahead of it.
    private static readonly TimeSpan MaxAge = TimeSpan.FromHours(24) + TimeSpan.FromMinutes(30);

    private static ReconcileMonobankInvoicesHandler Reconcile(
        IPaymentRepository payments, IOrderRepository orders, IMonobankApiClient api,
        IPaymentProviderCredentialResolver? resolver = null,
        IQueuedMonobankCallbackRepository? queuedCallbacks = null) =>
        new(payments, orders, api, resolver ?? new FakePaymentProviderCredentialResolver(),
            queuedCallbacks ?? new FakeQueuedMonobankCallbackRepository(), new FakeCredentialEncryptionService(), new FakeMonobankSignatureService(),
            new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher()),
            NullLogger<ReconcileMonobankInvoicesHandler>.Instance);

    // D52-X17 / #11261 — «Зарахувати»: a payment that arrived after the grace lapsed is kept. The payee only; a replay is silent; the failed attempt of the same order leaves the window list.
    private static async Task<Payment> ALateSettledMonobankPaymentAsync(IPaymentRepository repo, IOrderRepository orders, string orderRef)
    {
        var payment = await APendingMonobankInvoiceAsync(repo, orders, orderRef);
        var now = new DateTimeOffset(2026, 11, 19, 10, 26, 0, TimeSpan.Zero);
        payment.MarkFailedByMonobank("mono.decline", "{}", now);
        payment.LapseAfterFailure(now);
        payment.MarkCompletedByMonobankAfterFailure("{}", now);
        Assert.Equal(PaymentStatus.RefundOwed, payment.Status);
        return payment;
    }

    [Fact]
    public async Task CreditLateSettlement_KeepsThePayment_ForItsPayee_AndAReplayIsSilent()
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var payment = await ALateSettledMonobankPaymentAsync(repo, orders, "mono-credit");
        var handler = new CreditLateSettlementHandler(repo, orders);

        await handler.HandleAsync(new CreditLateSettlementCommand(Tenant, ConnectionOwner.Studio(Tenant), payment.Id), CancellationToken.None);
        await handler.HandleAsync(new CreditLateSettlementCommand(Tenant, ConnectionOwner.Studio(Tenant), payment.Id), CancellationToken.None);

        Assert.Equal(PaymentStatus.Completed, payment.Status);
        Assert.NotNull(payment.CreditedAt);
        Assert.Single(payment.DomainEvents.OfType<LateSettlementCredited>());
    }

    [Fact]
    public async Task CreditLateSettlement_IsRefused_ForAnotherParty_AndLeavesThePaymentOwed()
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var payment = await ALateSettledMonobankPaymentAsync(repo, orders, "mono-credit-other");

        await Assert.ThrowsAnyAsync<Exception>(() => new CreditLateSettlementHandler(repo, orders).HandleAsync(
            new CreditLateSettlementCommand(Tenant, ConnectionOwner.Studio(TenantId.New()), payment.Id), CancellationToken.None));

        Assert.Equal(PaymentStatus.RefundOwed, payment.Status);
        Assert.Null(payment.CreditedAt);
    }

    [Fact]
    public async Task CreditLateSettlement_LosesConcurrencyRace_ThrowsConcurrentModification()
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var payment = await ALateSettledMonobankPaymentAsync(repo, orders, "mono-credit-race");
        repo.NextSaveLosesTheConcurrencyRace = true;

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new CreditLateSettlementHandler(repo, orders).HandleAsync(
            new CreditLateSettlementCommand(Tenant, ConnectionOwner.Studio(Tenant), payment.Id), CancellationToken.None));

        Assert.Equal(DomainErrorCodes.Payment.ConcurrentModification, ex.Message);
    }

    private static async Task<Payment> APendingMonobankInvoiceAsync(
        IPaymentRepository repo, IOrderRepository orders, string orderRef)
    {
        await new CreateMonobankInvoiceHandler(
                repo, new OrderProvisioner(orders), new FakeMonobankApiClient { InvoiceId = "inv_" + orderRef },
                new FakePaymentProviderCredentialResolver(), Connections(), new FakeProEntitlementQuery())
            .HandleAsync(
                new CreateMonobankInvoiceCommand(Tenant, Client, orderRef, 10000, "Membership", "https://wh", "https://ret"),
                CancellationToken.None);

        var payment = await repo.FindByProviderOrderRefAsync(Tenant, orderRef, CancellationToken.None);
        Assert.Equal(PaymentStatus.Pending, payment!.Status);
        return payment;
    }

    // THE BUG. An expired invoice is never announced by webhook, so this re-query is the only thing that
    // can ever learn it — and before it existed the branch that handles the word was dead code.
    //
    // EXPIRED, not Failed (owner ruling on #5053). Nobody's card was refused; the invoice's hour ran out.
    // The dead branch grouped `expired` with `failure`, which was harmless only while it was unreachable
    // — making it reachable under that mapping would have counted every abandoned monobank checkout as a
    // decline in the funnel and shown the host a FailureCode for a card never presented.
    [Fact]
    public async Task ExpiredInvoice_IsLearnedByReQuery_AndExpiresThePayment()
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var payment = await APendingMonobankInvoiceAsync(repo, orders, "mono-expired");
        var api = new FakeMonobankApiClient
        {
            StatusResult = new MonobankInvoiceStatusResult("expired", "mono.expired", "{\"status\":\"expired\"}")
        };

        var settled = await Reconcile(repo, orders, api).HandleAsync(SweepPastValidity(), CancellationToken.None);

        Assert.Equal(1, settled);
        Assert.Equal(PaymentStatus.Expired, payment.Status);
        Assert.Null(payment.FailureCode);
        // Asked BY the invoice id, which is the only thing the status endpoint accepts — a sweep that
        // queried by order ref would get "no such invoice" and read it as a refusal.
        Assert.Equal("inv_mono-expired", api.LastStatusInvoiceId);
    }

    // The second hole, and the one that costs a client money: monobank makes at most three delivery
    // attempts, after which a SUCCESS callback is simply gone. The local clock's answer to that row is
    // "presumed abandoned", which is wrong and silent.
    [Fact]
    public async Task LostSuccessCallback_IsRecoveredByReQuery_AndCompletesThePayment()
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var payment = await APendingMonobankInvoiceAsync(repo, orders, "mono-lost-success");
        var api = new FakeMonobankApiClient
        {
            StatusResult = new MonobankInvoiceStatusResult("success", null, "{\"status\":\"success\"}")
        };

        var settled = await Reconcile(repo, orders, api).HandleAsync(SweepPastValidity(), CancellationToken.None);

        Assert.Equal(1, settled);
        Assert.Equal(PaymentStatus.Completed, payment.Status);
    }

    // #5060 — checked and found NOT reachable through this handler, not merely untested:
    // GetStuckMonobankInvoicesAsync filters `Status == Pending`, so a row already Failed is never loaded
    // into `stuck` in the first place. MonobankStatusOutcome.SettledAfterFailure is still named explicitly
    // in ReconcileMonobankInvoicesHandler's switch (rather than left to `default`) purely so a future
    // change to that filter cannot make it silently misreport as "unrecognised" — see the comment there.
    // The webhook path (ProcessMonobankCallback_SuccessAfterFailure_MovesPaymentToRefundOwedInsteadOfSwallowingIt,
    // above) is where this outcome is actually reachable and is covered there.

    // The control that matters most, because its failure mode is invisible: a status query that did not
    // reach monobank says NOTHING about the invoice. Settling on it — in either direction — is the one
    // answer that cannot be walked back, and the row must simply be asked again next sweep.
    [Fact]
    public async Task InconclusiveStatusQuery_LeavesThePaymentPending()
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var payment = await APendingMonobankInvoiceAsync(repo, orders, "mono-unreachable");
        var api = new FakeMonobankApiClient { StatusResult = null };

        var settled = await Reconcile(repo, orders, api).HandleAsync(SweepPastValidity(), CancellationToken.None);

        Assert.Equal(0, settled);
        Assert.Equal(PaymentStatus.Pending, payment.Status);
        Assert.Equal(1, api.StatusCalls);
    }

    // #5052's trap, asked of the re-query path: monobank may still say `processing` past the validity
    // window, and that is not a settlement. Settling it would hand the client a seat before the money is
    // confirmed, and a later failure could not walk it back.
    [Fact]
    public async Task NonTerminalStatusPastValidity_LeavesThePaymentPending()
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var payment = await APendingMonobankInvoiceAsync(repo, orders, "mono-processing");
        var api = new FakeMonobankApiClient
        {
            StatusResult = new MonobankInvoiceStatusResult("processing", null, "{\"status\":\"processing\"}")
        };

        var settled = await Reconcile(repo, orders, api).HandleAsync(SweepPastValidity(), CancellationToken.None);

        Assert.Equal(0, settled);
        Assert.Equal(PaymentStatus.Pending, payment.Status);
    }

    // #3830's trap, asked of the re-query path: a word this vocabulary does not know is not a refusal.
    [Fact]
    public async Task UnrecognisedStatus_LeavesThePaymentUnchanged()
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var payment = await APendingMonobankInvoiceAsync(repo, orders, "mono-unknown-word");
        var api = new FakeMonobankApiClient
        {
            StatusResult = new MonobankInvoiceStatusResult("quantum", null, "{\"status\":\"quantum\"}")
        };

        var settled = await Reconcile(repo, orders, api).HandleAsync(SweepPastValidity(), CancellationToken.None);

        Assert.Equal(0, settled);
        Assert.Equal(PaymentStatus.Pending, payment.Status);
    }

    // #5073 — Grace and MaxAge are adjacent TimeSpans and a swapped call site compiles. The window would
    // inverted, the query would match nothing, and the sweep would settle zero rows forever while looking
    // exactly like a quiet system. Refused at construction instead.
    [Fact]
    public void ACommandWhoseWindowIsInverted_IsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ReconcileMonobankInvoicesCommand(DateTimeOffset.UtcNow, MaxAge, TimeSpan.FromMinutes(70)));
    }

    // #5073 — the window's OTHER edge. Every row in this batch costs an outbound call and the batch is
    // OrderBy(CreatedAt).Take(50), so a row whose call fails on every tick would hold its slot forever
    // and queue younger rows behind it. What used to end that was PaymentExpiryWorker's Ttl reaping the
    // row out of Pending — a private constant in another worker in another file. This asserts the bound
    // is now the sweep's own.
    [Fact]
    public async Task ARowOlderThanTheSweepsMaxAge_IsNotQueriedAtAll()
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var payment = await APendingMonobankInvoiceAsync(repo, orders, "mono-aged-out");
        var api = new FakeMonobankApiClient
        {
            StatusResult = new MonobankInvoiceStatusResult("expired", null, "{\"status\":\"expired\"}")
        };

        var settled = await Reconcile(repo, orders, api).HandleAsync(
            new ReconcileMonobankInvoicesCommand(
                DateTimeOffset.UtcNow + MaxAge + TimeSpan.FromHours(6), TimeSpan.FromMinutes(70), MaxAge),
            CancellationToken.None);

        Assert.Equal(0, settled);
        Assert.Equal(0, api.StatusCalls);
        Assert.Equal(PaymentStatus.Pending, payment.Status);
    }

    // #5582 follow-up, THE BUG this session's repro named: closing a monobank checkout window left a payer
    // with no way to retry until the background sweep or the 24h reaper got to the row, because
    // ResumeLiqPayCheckoutHandler can only ever resume LiqPay. ReconcileNowAsync is the on-demand version of
    // the same query, called from the retry path itself — here, unlike HandleAsync's batch, there is no
    // Grace to wait out: the payer pressing "pay" again IS the signal the old attempt is abandoned.
    [Fact]
    public async Task ReconcileNowAsync_MonobankAttemptExpiredAtProvider_ReturnsNotLive()
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var payment = await APendingMonobankInvoiceAsync(repo, orders, "mono-retry-now");
        var api = new FakeMonobankApiClient
        {
            StatusResult = new MonobankInvoiceStatusResult("expired", null, "{\"status\":\"expired\"}")
        };

        var stillLive = await Reconcile(repo, orders, api)
            .ReconcileNowAsync(Tenant, "mono-retry-now", CancellationToken.None);

        Assert.False(stillLive);
        Assert.Equal(PaymentStatus.Expired, payment.Status);
    }

    // The provider may say the old attempt actually succeeded (a lost callback) — that must read as "not
    // live" too (nothing to wait on), but a caller must re-read the order's own status rather than assume
    // "expired, safe to charge again", or this would double-charge the exact class of client #5582's own
    // report worried about.
    [Fact]
    public async Task ReconcileNowAsync_MonobankAttemptActuallySucceeded_ReturnsNotLiveAndSettles()
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var payment = await APendingMonobankInvoiceAsync(repo, orders, "mono-retry-lost-success");
        var api = new FakeMonobankApiClient
        {
            StatusResult = new MonobankInvoiceStatusResult("success", null, "{\"status\":\"success\"}")
        };

        var stillLive = await Reconcile(repo, orders, api)
            .ReconcileNowAsync(Tenant, "mono-retry-lost-success", CancellationToken.None);

        Assert.False(stillLive);
        Assert.Equal(PaymentStatus.Completed, payment.Status);
    }

    // Still genuinely within monobank's own validity window: the retry must be refused exactly as before,
    // not just because the local row still says Pending but because monobank's own answer says so too.
    [Fact]
    public async Task ReconcileNowAsync_MonobankAttemptStillLiveAtProvider_ReturnsLive()
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var payment = await APendingMonobankInvoiceAsync(repo, orders, "mono-retry-still-live");
        var api = new FakeMonobankApiClient
        {
            StatusResult = new MonobankInvoiceStatusResult("processing", null, "{\"status\":\"processing\"}")
        };

        var stillLive = await Reconcile(repo, orders, api)
            .ReconcileNowAsync(Tenant, "mono-retry-still-live", CancellationToken.None);

        Assert.True(stillLive);
        Assert.Equal(PaymentStatus.Pending, payment.Status);
    }

    // Nothing monobank-Pending under this reference at all (no order, a LiqPay attempt, or none) — the
    // caller (the Web retry path) must not read that as "safe to open a fresh checkout" on its own; it is
    // meant to fall back to whatever the ordinary CanOpenCheckout/CanResumeCheckout read already says.
    [Fact]
    public async Task ReconcileNowAsync_NoOrderForThisReference_ReturnsLiveWithoutQuerying()
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var api = new FakeMonobankApiClient();

        var stillLive = await Reconcile(repo, orders, api)
            .ReconcileNowAsync(Tenant, "mono-retry-no-such-order", CancellationToken.None);

        Assert.True(stillLive);
        Assert.Equal(0, api.StatusCalls);
    }

    // #5582's actual complaint, closed properly: closing the checkout window and immediately retrying must
    // hand back the SAME still-live monobank invoice, not refuse outright while its own validity window is
    // still open — ReconcileNowAsync alone (above) correctly refuses a genuinely-live attempt, but the
    // payer needs the checkout BACK, not just a "no". ResumeMonobankCheckoutHandler is the local,
    // no-provider-call answer: the page url stored at AttachMonobankInvoice time.
    [Fact]
    public async Task ResumeMonobankCheckout_PendingAttemptWithStoredUrl_ReturnsTheSamePage()
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var payment = await APendingMonobankInvoiceAsync(repo, orders, "mono-resume");

        var resumed = await new ResumeMonobankCheckoutHandler(repo, orders)
            .HandleAsync(new ResumeMonobankCheckoutQuery(Tenant, "mono-resume"), CancellationToken.None);

        Assert.NotNull(resumed);
        Assert.Equal(payment.Id.Value, resumed!.PaymentId);
        Assert.Equal(payment.MonobankPageUrl, resumed.PageUrl);
        Assert.False(string.IsNullOrWhiteSpace(resumed.PageUrl));
    }

    // Nothing to resume: no attempt was ever opened under this reference at all.
    [Fact]
    public async Task ResumeMonobankCheckout_NoAttempt_ReturnsNull()
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();

        var resumed = await new ResumeMonobankCheckoutHandler(repo, orders)
            .HandleAsync(new ResumeMonobankCheckoutQuery(Tenant, "mono-resume-none"), CancellationToken.None);

        Assert.Null(resumed);
    }

    // A LiqPay attempt must never be handed back through the monobank resume path — that would be a
    // checkout for the wrong rail entirely, mirroring ResumeLiqPayCheckoutHandler's own #5047 guard in the
    // other direction.
    [Fact]
    public async Task ResumeMonobankCheckout_LiqPayAttempt_ReturnsNull()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        var orders = new FakeOrderRepository();
        await APendingLiqPayPaymentAsync(repo, sig, "mono-vs-liqpay", orders);

        var resumed = await new ResumeMonobankCheckoutHandler(repo, orders)
            .HandleAsync(new ResumeMonobankCheckoutQuery(Tenant, "mono-vs-liqpay"), CancellationToken.None);

        Assert.Null(resumed);
    }

    // The control that makes the assertion above evidence rather than a setup that queries nothing: the
    // SAME row, inside MaxAge, IS queried. Without this a broken fake or a mis-seeded row would produce
    // the zero above for reasons that have nothing to do with the bound.
    [Fact]
    public async Task ARowInsideTheSweepsMaxAge_IsStillQueried()
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var payment = await APendingMonobankInvoiceAsync(repo, orders, "mono-inside-maxage");
        var api = new FakeMonobankApiClient
        {
            StatusResult = new MonobankInvoiceStatusResult("expired", null, "{\"status\":\"expired\"}")
        };

        var settled = await Reconcile(repo, orders, api).HandleAsync(
            new ReconcileMonobankInvoicesCommand(
                DateTimeOffset.UtcNow + MaxAge - TimeSpan.FromHours(6), TimeSpan.FromMinutes(70), MaxAge),
            CancellationToken.None);

        Assert.Equal(1, api.StatusCalls);
        Assert.Equal(1, settled);
        Assert.Equal(PaymentStatus.Expired, payment.Status);
    }

    // A row still inside the provider's own validity window is a client on the payment page, not a stuck
    // invoice. The control that would catch a grace applied to the wrong field, or a sweep that queries
    // everything it finds.
    [Fact]
    public async Task InvoiceInsideItsValidityWindow_IsNotQueriedAtAll()
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var payment = await APendingMonobankInvoiceAsync(repo, orders, "mono-in-flight");
        var api = new FakeMonobankApiClient
        {
            StatusResult = new MonobankInvoiceStatusResult("expired", null, "{\"status\":\"expired\"}")
        };

        var settled = await Reconcile(repo, orders, api).HandleAsync(
            new ReconcileMonobankInvoicesCommand(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(70), MaxAge), CancellationToken.None);

        Assert.Equal(0, settled);
        Assert.Equal(0, api.StatusCalls);
        Assert.Equal(PaymentStatus.Pending, payment.Status);
    }

    // DEC-094 rule 1 — the status must be asked of the connection that MINTED the invoice, which is the
    // ORDER's payee. Asking the wrong merchant account answers "no such invoice", which is
    // indistinguishable from an invoice that genuinely failed; without this assertion the fake answers
    // identically for every owner and a handler that asked about the tenant would pass just as well.
    [Fact]
    public async Task StatusIsQueriedAgainstTheOrdersPayee()
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        await APendingMonobankInvoiceAsync(repo, orders, "mono-payee");
        var resolver = new FakePaymentProviderCredentialResolver { Credential = "payee-token" };
        var api = new FakeMonobankApiClient
        {
            StatusResult = new MonobankInvoiceStatusResult("success", null, "{\"status\":\"success\"}")
        };

        await Reconcile(repo, orders, api, resolver).HandleAsync(SweepPastValidity(), CancellationToken.None);

        var order = await orders.FindBySubjectRefAsync(Tenant, "mono-payee", CancellationToken.None);
        Assert.Equal(order!.Payee, resolver.LastOwner);
        Assert.Equal("payee-token", api.LastStatusToken);
    }

    // A studio may legally disconnect its provider, and this sweep runs long after the checkout it asks
    // about — so a refusal here is ordinary, not an error, and must not abandon the rest of the batch.
    // The row that CAN be resolved still is; PaymentExpiryWorker's TTL still bounds the other.
    [Fact]
    public async Task ARefusedCredential_IsSkipped_AndTheRestOfTheBatchStillSettles()
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var first = await APendingMonobankInvoiceAsync(repo, orders, "mono-batch-a");
        var second = await APendingMonobankInvoiceAsync(repo, orders, "mono-batch-b");

        var api = new FakeMonobankApiClient
        {
            StatusResult = new MonobankInvoiceStatusResult("expired", null, "{\"status\":\"expired\"}")
        };

        // Both rows share a payee here (one studio, one rail), so the seam has to be the CALL, not the
        // owner: refuse the first and resolve the rest. A resolver that refused every call could not tell
        // "the batch survived one refusal" from "the batch did nothing".
        var settled = await new ReconcileMonobankInvoicesHandler(
                repo, orders, api, new RefusesTheFirstCallResolver(),
                new FakeQueuedMonobankCallbackRepository(), new FakeCredentialEncryptionService(), new FakeMonobankSignatureService(),
                new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher()),
                NullLogger<ReconcileMonobankInvoicesHandler>.Instance)
            .HandleAsync(SweepPastValidity(), CancellationToken.None);

        Assert.Equal(1, settled);
        // The sweep orders by CreatedAt, so the refused one is the first invoice created.
        Assert.Equal(PaymentStatus.Pending, first.Status);
        Assert.Equal(PaymentStatus.Expired, second.Status);
    }

    // A Refund-kind row is swept by GetStuckRefundsAsync against the REFUND status endpoint. Asking the
    // INVOICE endpoint about one returns the ORIGINAL CHARGE's status — a `success` that would settle the
    // refund row as a completed charge, which is money reported as returned that never moved.
    //
    // What actually keeps it out is that CreateRefundAttempt stamps no MonobankInvoiceId, so the query's
    // invoice-id clause excludes it — NOT the `Kind == Charge` clause, which a mutation run showed kills
    // no test. The distinction is recorded rather than smoothed over because this assertion would read as
    // covering the Kind filter otherwise, and it does not.
    [Fact]
    public async Task RefundAttempts_AreNotSweptByTheInvoiceReconciler()
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var charge = await APendingMonobankInvoiceAsync(repo, orders, "mono-refund-source");
        charge.MarkCompletedByMonobank("{}", DateTimeOffset.UtcNow);

        var refund = Payment.CreateRefundAttempt(
            Tenant, charge.OrderId, charge, 10000, "refund-mono-refund-source", "client_request", DateTimeOffset.UtcNow);
        await repo.AddAsync(refund, CancellationToken.None);

        var api = new FakeMonobankApiClient
        {
            StatusResult = new MonobankInvoiceStatusResult("success", null, "{\"status\":\"success\"}")
        };

        await Reconcile(repo, orders, api).HandleAsync(SweepPastValidity(), CancellationToken.None);

        Assert.Equal(0, api.StatusCalls);
        Assert.Equal(PaymentStatus.Pending, refund.Status);
        Assert.Null(refund.MonobankInvoiceId);
    }

    // Found in review of #5053. The batch is OrderBy(CreatedAt).Take(N), so an unhandled throw does not
    // merely lose one tick: the offending row stays the HEAD of the batch on every tick after, and every
    // younger row behind it is never re-queried again — the exact bug this handler exists to fix, returned
    // for everyone else. Asserting only "the sweep does not crash" would miss that; what matters is that
    // the row AFTER it still settles.
    [Fact]
    public async Task AThrowingRow_DoesNotBlockTheRowsBehindIt()
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var first = await APendingMonobankInvoiceAsync(repo, orders, "mono-poison");
        var second = await APendingMonobankInvoiceAsync(repo, orders, "mono-behind-poison");

        var api = new FakeMonobankApiClient
        {
            ThrowsOnFirstStatusCall = new InvalidOperationException("boom"),
            StatusResult = new MonobankInvoiceStatusResult("expired", null, "{\"status\":\"expired\"}")
        };

        var settled = await Reconcile(repo, orders, api).HandleAsync(SweepPastValidity(), CancellationToken.None);

        Assert.Equal(1, settled);
        Assert.Equal(PaymentStatus.Pending, first.Status);
        Assert.Equal(PaymentStatus.Expired, second.Status);
    }

    // #10905 (audit B9) — the live callback and the replay flag a settlement whose reported amount differs from what the row was minted for (#5889); the status
    // sweep called MonobankInvoiceStatus.Apply directly and never did, so the same mismatch settled silently when the sweep found it. A response with no
    // amount is not a mismatch: absence is unknown, not different.
    [Theory]
    [InlineData("{\"status\":\"success\",\"amount\":9000}", PaymentStatus.RefundOwed)]
    [InlineData("{\"status\":\"success\",\"amount\":11000}", PaymentStatus.RefundOwed)]
    [InlineData("{\"status\":\"success\",\"amount\":10000}", PaymentStatus.Completed)]
    [InlineData("{\"status\":\"success\"}", PaymentStatus.Completed)]
    public async Task ASweepSettlement_IsFlaggedWhenMonobankReportsAnotherAmountThanTheRowWasMintedFor(string rawBody, PaymentStatus expected)
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var payment = await APendingMonobankInvoiceAsync(repo, orders, $"mono-amount-{Math.Abs(rawBody.GetHashCode())}");
        var api = new FakeMonobankApiClient { StatusResult = new MonobankInvoiceStatusResult("success", null, rawBody) };

        var settled = await Reconcile(repo, orders, api).HandleAsync(SweepPastValidity(), CancellationToken.None);

        Assert.Equal(1, settled);
        Assert.Equal(expected, payment.Status);
        if (expected is PaymentStatus.RefundOwed)
            Assert.Equal(RefundOwedReason.AmountMismatch, payment.RefundReason);
    }

    // Found in review of #5053. `errCode: ""` is not null, and MarkFailedByMonobank opens with
    // ArgumentException.ThrowIfNullOrWhiteSpace — so a `?? "monobank.provider_failed"` guard lets the
    // empty string straight through into a throw. On the webhook that is a 500 monobank retries against a
    // condition no retry can fix; here it was an aborted row. Both readers of the field produce "" rather
    // than null, so this is the ordinary shape, not an exotic one.
    [Fact]
    public async Task AnEmptyFailureCode_FallsBackInsteadOfThrowing()
    {
        var repo = new FakePaymentRepository();
        var orders = new FakeOrderRepository();
        var payment = await APendingMonobankInvoiceAsync(repo, orders, "mono-blank-errcode");
        var api = new FakeMonobankApiClient
        {
            StatusResult = new MonobankInvoiceStatusResult("failure", "  ", "{\"status\":\"failure\",\"errCode\":\"\"}")
        };

        var settled = await Reconcile(repo, orders, api).HandleAsync(SweepPastValidity(), CancellationToken.None);

        Assert.Equal(1, settled);
        Assert.Equal(PaymentStatus.Failed, payment.Status);
        Assert.Equal("monobank.provider_failed", payment.FailureCode);
    }
}

// #5053 — refuses the FIRST resolve and answers every later one, standing in for a batch that contains
// one row whose payee has since disconnected. The property under test is that the batch carries on.
file sealed class RefusesTheFirstCallResolver : IPaymentProviderCredentialResolver
{
    private int _calls;

    public Task<ResolvedProviderCredential> ResolveAsync(ConnectionOwner owner, PaymentProvider provider, CancellationToken ct)
        => _calls++ == 0
            ? Task.FromException<ResolvedProviderCredential>(
                new InvalidOperationException("payment.provider_not_connected"))
            : Task.FromResult(new ResolvedProviderCredential("token", IsPlatformFallback: false, PublicKey: "key"));
}

// DEC-150 (#6396) — the order is provisioned first at the class price, as every real caller's is; left to
// RecordOfflinePayment, the first receipt would create it at its own amount and nothing would ever be left to take.
// File-local because its signatures name this file's fakes.
file static class DeskFixture
{
    public const string Subject = "walk-in-6396";

    public static async Task<(RecordOfflinePaymentHandler Handler, FakePaymentRepository Payments, Order Order)> AnOrderOwing(
        TenantId tenant, PaymentClientId client, long dueKopecks)
    {
        var orders = new FakeOrderRepository();
        var order = await Fakes.Orders(orders).EnsureAsync(
            tenant, ConnectionOwner.Studio(tenant), client, Subject, dueKopecks, "Class", CancellationToken.None);
        var payments = new FakePaymentRepository();
        return (new RecordOfflinePaymentHandler(payments, Fakes.Orders(orders)), payments, order);
    }

    public static async Task<Payment> AnOnlineAttempt(TenantId tenant, PaymentClientId client, FakePaymentRepository payments, Order order, long kopecks)
    {
        var attempt = Payment.Create(tenant, order.Id, client, Subject, kopecks, "Class", provider: PaymentProvider.Monobank);
        await payments.AddAsync(attempt, CancellationToken.None);
        return attempt;
    }

    public static Task<PaymentId> Cash(TenantId tenant, PaymentClientId client, RecordOfflinePaymentHandler handler, long kopecks) =>
        handler.HandleAsync(new RecordOfflinePaymentCommand(tenant, ConnectionOwner.Studio(tenant), client, Subject, kopecks, "Class", "cash"), CancellationToken.None);

    public static async Task<long> Outstanding(TenantId tenant, FakePaymentRepository payments, Order order) =>
        order.OutstandingKopecks((await payments.GetByOrderAsync(order.Id, tenant, CancellationToken.None)).Select(SettlementLine.From));
}

// #6407 — hands back one fixed plaintext credential, as the resolver does for a Connected row.
file sealed class FixedCredentialResolver(string plaintext) : IPaymentProviderCredentialResolver
{
    public Task<ResolvedProviderCredential> ResolveAsync(ConnectionOwner owner, PaymentProvider provider, CancellationToken cancellationToken)
        => Task.FromResult(new ResolvedProviderCredential(plaintext, IsPlatformFallback: false));
}

// #11727 — each owner holds a different terminal, so a read under the wrong owner is visible in the token and in the terminal id.
file sealed class PerOwnerCredentialResolver : IPaymentProviderCredentialResolver
{
    public Task<ResolvedProviderCredential> ResolveAsync(ConnectionOwner owner, PaymentProvider provider, CancellationToken cancellationToken)
    {
        var (token, terminal) = owner.Kind == ConnectionOwnerKind.Practitioner ? ("teacherToken", "MT999999") : ("studioToken", "MT000001");
        return Task.FromResult(new ResolvedProviderCredential(MonobankTerminalCredential.Create(token, terminal).Encode(), IsPlatformFallback: false));
    }
}

// #6408 — answers every status read with one scripted answer (null = inconclusive) and records who was asked.
file sealed class ScriptedTerminalStatus(MonobankTerminalStatusAnswer? answer = null) : IMonobankTerminalApiClient
{
    public List<(string ExternalPaymentId, string Token)> Calls { get; } = [];

    public Task<MonobankTerminalStatusAnswer?> GetPaymentStatusAsync(string externalPaymentId, string merchantToken, CancellationToken cancellationToken)
    {
        Calls.Add((externalPaymentId, merchantToken));
        return Task.FromResult(answer);
    }

    public Task<MonobankTerminalListResult> ListTerminalsAsync(string merchantToken, CancellationToken cancellationToken)
        => throw new NotSupportedException();
}

// #6409 — one answer for one payment id, another for every other.
file sealed class PerPaymentTerminalStatus(string externalPaymentId, MonobankTerminalStatusAnswer forIt, MonobankTerminalStatusAnswer forOthers) : IMonobankTerminalApiClient
{
    public Task<MonobankTerminalStatusAnswer?> GetPaymentStatusAsync(string id, string merchantToken, CancellationToken cancellationToken)
        => Task.FromResult<MonobankTerminalStatusAnswer?>(id == externalPaymentId ? forIt : forOthers);

    public Task<MonobankTerminalListResult> ListTerminalsAsync(string merchantToken, CancellationToken cancellationToken)
        => throw new NotSupportedException();
}

// #6408 — "now" moved forward by a fixed offset, for the retry window.
file sealed class ShiftedClock(TimeSpan offset) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + offset;
}
