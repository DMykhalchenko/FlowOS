// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Queries;

public interface IPaymentRepository
{
    Task<Payment?> FindAsync(PaymentId id, TenantId tenantId, CancellationToken cancellationToken);
    // ADR-0017 — the provider's own matching key, unique per tenant: a callback names this string and must
    // resolve exactly one settlement row. NOT the way to find "the payment for booking X" — that goes
    // through IOrderRepository.FindBySubjectRefAsync and then GetByOrderAsync, because an order may carry
    // several settlements and several subjects over its life.
    Task<Payment?> FindByProviderOrderRefAsync(TenantId tenantId, string providerOrderRef, CancellationToken cancellationToken);

    // Every settlement row against one order — the ledger the balance is derived from.
    Task<IReadOnlyList<Payment>> GetByOrderAsync(OrderId orderId, TenantId tenantId, CancellationToken cancellationToken);
    Task<Payment?> FindByMonobankInvoiceIdAsync(MonobankInvoiceId invoiceId, CancellationToken cancellationToken);
    Task<IReadOnlyList<Payment>> GetByTenantAsync(TenantId tenantId, PaymentStatus? status, int skip, int take, CancellationToken cancellationToken);

    // A time WINDOW rather than a page (#2479): the «Оплати» feed cell shows a span of time — pending
    // above «зараз», settled history below — and narrows it by date, instead of paging an unbounded
    // table. Every status; the caller decides what each one means.
    Task<IReadOnlyList<Payment>> GetByTenantInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
    Task<int> CountByTenantAsync(TenantId tenantId, PaymentStatus? status, CancellationToken cancellationToken);

    // INV-PAY-012 guards (Disconnect/Rotate) key on this, not CountByTenantAsync: a Pending payment only
    // depends on the credential of the provider IT used — a pending charge under provider A has no bearing
    // on rotating or disconnecting provider B's credential.
    Task<int> CountByTenantAndProviderAsync(TenantId tenantId, PaymentProvider provider, PaymentStatus? status, CancellationToken cancellationToken);

    // #4544 — the same INV-PAY-012 question asked of a PAYEE rather than a tenant, which is the only form
    // of it that survives hoteling. A Payment is tenant-owned, so counting by tenant could only ever
    // protect a studio's rail; a practitioner's connection was left unguarded and #4545 pinned that as a
    // known hole, correct only while nothing routed money to one. This routes money to one.
    //
    // It is also STRICTLY MORE PRECISE for a studio: a payment in flight for a practitioner-owned class
    // happening in that studio depends on the practitioner's credential, not the venue's, so counting it
    // against the venue would block a rotation that is perfectly safe.
    //
    // #4601 — and it counts only the rows that could ACTUALLY be carrying money on this credential.
    // `credentialProven` is the connection's LastVerifiedAt: the provider has demonstrably accepted this
    // credential at least once (a callback whose signature validated, an API call it took). While it has
    // NOT, the only Pending rows that can be in flight are the ones the provider itself acknowledged —
    // a Monobank invoice it minted, a POS operation token it issued — plus every `SettlementKind.Refund`
    // row, which carries neither marker and is nonetheless a provider call already made (DEC-069-A).
    // THE IMPLEMENTATION IS THOSE THREE, and a fake that reproduces only the two markers answers 0 where
    // production answers 1, silently disarming this guard in every test that uses it.
    //
    // KNOWN, ACCEPTED EXPOSURE (#4601): a Monobank invoice minted by the provider whose RESPONSE was lost
    // leaves a Pending row with no invoice id on a still-unproven credential — CreateMonobankInvoiceHandler
    // writes the row, then calls the API, then stamps both. Such a row blocked before this change and does
    // not now. It is narrow (first invoice after a connect or rotate, response lost, host rotating inside
    // the hour monobank keeps the invoice alive) and it is the one case the "unproven ⇒ the provider took
    // nothing" premise does not cover; the fix for it is ordering the mint before the row, not widening
    // this count back to every Pending row. A LiqPay row carries no such marker
    // by construction: it is written when the checkout form is generated, before LiqPay sees anything, so
    // a key LiqPay rejects at the door strands a Pending row that never carried a hryvnia — and, counted
    // as in-flight, held the credential lock for the full 24h expiry TTL, exactly when the broken
    // credential was the thing the host was trying to fix.
    Task<int> CountBlockingPendingForPayeeAsync(
        ConnectionOwner payee, PaymentProvider provider, bool credentialProven, CancellationToken cancellationToken);

    // #3417 — every tenant's stale Pending rows, for the expiry sweep. Cross-tenant BY DESIGN and the only
    // write path here that is: the sweep is a platform job with no tenant in context, the same shape as
    // FindByMonobankInvoiceIdAsync (a callback arrives naming an invoice, not a tenant). Every row it
    // returns still carries its own TenantId, and Payment.Expire touches nothing but that row's own state,
    // so no data crosses a tenant boundary — only the QUERY does.
    Task<IReadOnlyList<Payment>> GetStalePendingAsync(DateTimeOffset createdBefore, int take, CancellationToken cancellationToken);

    // DEC-069-A (#3419) ruling #6 — every tenant's Refund-kind attempt rows still Pending past the grace
    // window, for RefundReconciliationWorker's status-check sweep. Cross-tenant like GetStalePendingAsync
    // and for the same reason: the sweep is a platform job with no tenant in context.
    Task<IReadOnlyList<Payment>> GetStuckRefundsAsync(DateTimeOffset createdBefore, int take, CancellationToken cancellationToken);
    // #3832 / owner ruling on #3845 — every tenant's REFUSED rows whose grace window has run out and which
    // have not been lapsed yet, for the abandonment sweep. Cross-tenant for the same reason as the two
    // above: the sweep is a platform job with no tenant in context, and LapseAfterFailure touches nothing
    // but the row's own state.
    //
    // Keyed on FailedAt, not CreatedAt: the grace the ruling describes starts when the card was REFUSED,
    // and a checkout the client sat on for an hour before being declined has not thereby used its grace up.
    Task<IReadOnlyList<Payment>> GetLapsedFailuresAsync(DateTimeOffset failedBefore, int take, CancellationToken cancellationToken);

    Task AddAsync(Payment payment, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
