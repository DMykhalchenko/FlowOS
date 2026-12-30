// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;

namespace FlowOS.Modules.Payments.Infrastructure.Persistence;

public sealed class PaymentsDbContext : DbContext
{
    // #9172 — a transaction this context opened only to hold an advisory lock. It belongs to the CONTEXT, not to the repository that took
    // the lock, because the save that ends the unit of work may come through any repository on it: OrderProvisioner locks through
    // IOrderRepository, five of its seven callers then save through IPaymentRepository. Owned by OrderRepository, the transaction was
    // committed by nobody on those paths and rolled back at scope end, taking the order and the payment with it.
    private Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? _lockTransaction;

    public PaymentsDbContext(DbContextOptions<PaymentsDbContext> options) : base(options) { }

    // Held until this context's next save commits or fails, or until AbandonUnitOfWorkAsync; uses the caller's transaction when one is open.
    internal async Task AcquireAdvisoryLockAsync(string key, CancellationToken cancellationToken)
    {
        if (!Database.IsNpgsql())
            return;

        if (Database.CurrentTransaction is null)
            _lockTransaction = await Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        await Database
            .ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", cancellationToken)
            .ConfigureAwait(false);
    }

    // A unit of work abandoned between the lock and the save (a refusal, a provider error) must not leave the lock held for the rest of a
    // long-lived scope — an outbox drain batch shares one scope across every message. Its tracked entities go too: an order Added and never
    // saved would otherwise be written by the next handler's save in the batch, outside any lock — the duplicate this lock exists to stop.
    internal async Task AbandonUnitOfWorkAsync()
    {
        await RollbackLockAsync().ConfigureAwait(false);
        ChangeTracker.Clear();
    }

    private async Task RollbackLockAsync()
    {
        if (_lockTransaction is not { } transaction)
            return;

        _lockTransaction = null;
        await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
        await transaction.DisposeAsync().ConfigureAwait(false);
    }

    // With a lock held, the changes are accepted only once the commit has landed: accepted first, a commit that then failed would leave the
    // tracker saying «saved» about rows the database rolled back. The commit itself is not cancellable — the rows are already written.
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        if (_lockTransaction is not { } transaction)
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken).ConfigureAwait(false);

        int written;
        try
        {
            written = await base.SaveChangesAsync(acceptAllChangesOnSuccess: false, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await RollbackLockAsync().ConfigureAwait(false);
            throw;
        }

        _lockTransaction = null;
        try
        {
            await transaction.CommitAsync(CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            await transaction.DisposeAsync().ConfigureAwait(false);
        }

        if (acceptAllChangesOnSuccess)
            ChangeTracker.AcceptAllChanges();
        return written;
    }

    // The synchronous save keeps the same contract, so no caller can write inside a lock transaction that nothing then commits.
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        if (_lockTransaction is not { } transaction)
            return base.SaveChanges(acceptAllChangesOnSuccess);

        int written;
        try
        {
            written = base.SaveChanges(acceptAllChangesOnSuccess: false);
        }
        catch
        {
            _lockTransaction = null;
            transaction.Rollback();
            transaction.Dispose();
            throw;
        }

        _lockTransaction = null;
        try
        {
            transaction.Commit();
        }
        finally
        {
            transaction.Dispose();
        }

        if (acceptAllChangesOnSuccess)
            ChangeTracker.AcceptAllChanges();
        return written;
    }

    public DbSet<Order> Orders => Set<Order>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentProviderConnection> PaymentProviderConnections => Set<PaymentProviderConnection>();
    public DbSet<StoredPaymentMethod> StoredPaymentMethods => Set<StoredPaymentMethod>();
    public DbSet<QueuedMonobankCallback> QueuedMonobankCallbacks => Set<QueuedMonobankCallback>();
    public DbSet<QueuedLiqPayCallback> QueuedLiqPayCallbacks => Set<QueuedLiqPayCallback>();
    public DbSet<TenantPaymentPolicy> TenantPaymentPolicies => Set<TenantPaymentPolicy>();
    public DbSet<PractitionerPaymentPolicy> PractitionerPaymentPolicies => Set<PractitionerPaymentPolicy>();
    public DbSet<TenantTrialPolicy> TenantTrialPolicies => Set<TenantTrialPolicy>();
    public DbSet<DiscountCoupon> DiscountCoupons => Set<DiscountCoupon>();
    public DbSet<TrialPolicyChangeAudit> TrialPolicyChangeAudits => Set<TrialPolicyChangeAudit>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.AddOutbox(ownsMigration: false);

        builder.Entity<PaymentProviderConnection>(b =>
        {
            b.ToTable("payment_provider_connections", "payments");
            b.HasKey(c => c.Id);
            b.Property(c => c.Id)
             .HasConversion(id => id.Value, raw => new PaymentProviderConnectionId(raw))
             .HasColumnName("id");
            // DEC-095/ADR-0019 (#4545) — the owning SUBJECT, replacing tenant_id. Kind is a string for
            // the same reason ScheduleEventType is (#3330); see ConnectionOwnerKind on why that is not a
            // licence to reorder.
            b.ComplexProperty(c => c.Owner, o =>
            {
                o.Property(x => x.Kind).HasColumnName("owner_kind").HasConversion<string>().HasMaxLength(32);
                o.Property(x => x.Id).HasColumnName("owner_id");
            });
            b.Property(c => c.Provider).HasColumnName("provider");
            b.Property(c => c.Status).HasColumnName("status");
            b.Property(c => c.CredentialRef)
             .HasConversion(c => c.CipherText, raw => new ProviderCredential(raw))
             .HasColumnName("credential_ciphertext");
            b.Property(c => c.CredentialVersion).HasColumnName("credential_version");
            b.ComplexProperty(c => c.PayoutDestination, p =>
            {
                p.IsRequired(false);
                p.Property(d => d.MaskedAccountDisplay).HasColumnName("payout_masked_account_display").HasMaxLength(128);
                p.Property(d => d.RecipientDisplayName).HasColumnName("payout_recipient_display_name").HasMaxLength(256);
            });
            b.Property(c => c.ConnectedByUserId).HasColumnName("connected_by_user_id");
            b.Property(c => c.ConnectedAt).HasColumnName("connected_at");
            b.Property(c => c.UpdatedAt).HasColumnName("updated_at");
            b.Property(c => c.DisconnectedAt).HasColumnName("disconnected_at");
            b.Property(c => c.LastVerifiedAt).HasColumnName("last_verified_at");
            b.Property(c => c.TestModeSeenAt).HasColumnName("test_mode_seen_at");
            // ADR-0029 / AUD-PAYM-028 (#9069) — xmin-backed optimistic concurrency, as on Payment (#5064): two writers
            // of one connection (a rotate and a disconnect, say) no longer overwrite each other; the loser's save throws.
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
            b.Ignore(c => c.DomainEvents);

            // INV-PAY-009's cross-row half — one connection per (owner, provider) — is a UNIQUE INDEX
            // created by the PaymentConnectionOwnerSubject migration, not declared here. EF cannot index
            // the members of a complex property: `HasIndex("Owner_Kind", ...)` fails at model build with
            // "no corresponding CLR property or field", because the members are not properties of this
            // entity. The index is therefore owned by the migration and is invisible to the model
            // snapshot — so a future `migrations add` will neither manage nor drop it. Anyone replacing
            // this ComplexProperty with two scalar properties should move the index back up here.
        });

        builder.Entity<Payment>(b =>
        {
            b.ToTable("payments", "payments");
            b.HasKey(p => p.Id);
            b.Property(p => p.Id)
             .HasConversion(id => id.Value, raw => new PaymentId(raw))
             .HasColumnName("id");
            b.Property(p => p.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            // #4638 — discriminated (Kind, Guid): a CRM client and a linked platform actor are
            // incompatible identity spaces, and client_kind is the column that finally says which one a
            // given row's client_id names. Same ComplexProperty shape as Order.Payee/Owner above.
            b.ComplexProperty(p => p.ClientId, c =>
            {
                c.Property(x => x.Kind).HasColumnName("client_kind").HasConversion<string>().HasMaxLength(32);
                c.Property(x => x.Value).HasColumnName("client_id");
            });
            // ADR-0017 — the order this row settles, and separately the string a provider matches its
            // callback on. One column until #3442, and the reason a ledger could not exist: the ledger
            // needs the order key non-unique, the callback needs its own key to resolve exactly one row.
            b.Property(p => p.OrderId)
             .HasConversion(id => id.Value, raw => new OrderId(raw))
             .HasColumnName("order_id");
            b.Property(p => p.ProviderOrderRef).HasColumnName("provider_order_ref").HasMaxLength(128);
            b.Property(p => p.Kind).HasColumnName("kind");
            b.Property(p => p.AmountKopecks).HasColumnName("amount_kopecks");
            b.Property(p => p.Description).HasColumnName("description").HasMaxLength(512);
            b.Property(p => p.Status).HasColumnName("status");
            b.Property(p => p.CallbackData).HasColumnName("callback_data");
            b.Property(p => p.FailureCode).HasColumnName("failure_code").HasMaxLength(128);
            b.Property(p => p.ClientDisplayName).HasColumnName("client_display_name").HasMaxLength(256);
            b.Property(p => p.AcceptedAt).HasColumnName("accepted_at");
            b.Property(p => p.AcceptedMethod).HasColumnName("accepted_method").HasMaxLength(32);
            b.Property(p => p.CardLastDigits).HasColumnName("card_last_digits").HasMaxLength(4);
            b.Property(p => p.RefundReason).HasColumnName("refund_reason").HasMaxLength(512);
            b.Property(p => p.MonobankInvoiceId)
             .HasConversion(id => id.HasValue ? id.Value.Value : null, raw => raw != null ? new MonobankInvoiceId(raw) : (MonobankInvoiceId?)null)
             .HasColumnName("monobank_invoice_id")
             .HasMaxLength(64);
            b.HasIndex(nameof(Payment.MonobankInvoiceId))
             .IsUnique()
             .HasFilter("monobank_invoice_id IS NOT NULL")
             .HasDatabaseName("uq_payments_monobank_invoice_id");
            // #5582 follow-up — the invoice's hosted page, carried on the row so a still-Pending attempt can
            // be RESUMED (the same still-live checkout handed back) rather than only ever re-queried or
            // reaped. Never rewritten after AttachMonobankInvoice, same as ProviderOrderRef.
            b.Property(p => p.MonobankPageUrl)
             .HasColumnName("monobank_page_url")
             .HasMaxLength(512);
            // #2872 — the in-person terminal operation handle; nullable (only POS charges set it). PrivatBank's is
            // a JWT, so it can be long — 2048 leaves headroom; monobank Tap-to-Phone's is the PaymentId (#6407).
            b.Property(p => p.PosOperationToken)
             .HasConversion(t => t.HasValue ? t.Value.Value : null, raw => raw != null ? new PosOperationToken(raw) : (PosOperationToken?)null)
             .HasColumnName("pos_operation_token")
             .HasMaxLength(2048);
            b.Property(p => p.CreatedAt).HasColumnName("created_at");
            b.Property(p => p.CompletedAt).HasColumnName("completed_at");
            b.Property(p => p.FailedAt).HasColumnName("failed_at");
            b.Property(p => p.RefundedAt).HasColumnName("refunded_at");
            b.Property(p => p.RefundOwedAt).HasColumnName("refund_owed_at");
            b.Property(p => p.RefundOwedKopecks).HasColumnName("refund_owed_kopecks");
            b.Property(p => p.ReportedAmountKopecks).HasColumnName("reported_amount_kopecks");
            b.Property(p => p.CreditedAt).HasColumnName("credited_at");
            b.Property(p => p.ExpiredAt).HasColumnName("expired_at");
            // #3832 — when a refused attempt's grace ran out. Null on every row that has not been through
            // the refusal sweep, which is what makes the sweep idempotent (see Payment.LapseAfterFailure).
            b.Property(p => p.FailureLapsedAt).HasColumnName("failure_lapsed_at");
            // DEC-069-A (#3419) — which real-money provider settled this row; nullable (Cash/Comp/WriteOff
            // never touch a provider). Backfilled once for existing Charge rows by this migration.
            b.Property(p => p.Provider).HasColumnName("provider");
            // Set only on a SettlementKind.Refund row: the charge row it reverses. Plain FK-shaped column,
            // no navigation — Payment does not load its sibling rows (ADR-0017).
            b.Property(p => p.RefundOfPaymentId)
             .HasConversion(id => id.HasValue ? id.Value.Value : (Guid?)null, raw => raw.HasValue ? new PaymentId(raw.Value) : (PaymentId?)null)
             .HasColumnName("refund_of_payment_id");
            b.Property(p => p.RefundSourceKind).HasColumnName("refund_source");
            b.Property(p => p.RefundActorId).HasColumnName("refund_actor_id").HasMaxLength(128);
            b.Property(p => p.RefundUnconfirmedAt).HasColumnName("refund_unconfirmed_at");
            b.Property(p => p.ReportedRefundKopecks).HasColumnName("reported_refund_kopecks");
            b.Property(p => p.AskedRefundKopecks).HasColumnName("asked_refund_kopecks");
            b.Property(p => p.RefundSuccessWithoutAmount).HasColumnName("refund_success_without_amount");
            b.Property(p => p.RefundProviderTransactionReference).HasColumnName("refund_provider_transaction_reference").HasMaxLength(256);
            b.Ignore(p => p.DomainEvents);

            // #5064 — xmin-backed optimistic concurrency, same contract as TelegramLinkCode (#2591):
            // PaymentExpiryWorker and any authoritative settlement path (a webhook, the reconcile sweep,
            // the host's manual Accept) can each load the SAME row Pending in separate DbContext scopes
            // and both commit. Payment.IsSettleable/Expire's own guards do not close this — both writers
            // evaluate them against their own stale in-memory instance before either one commits. This
            // shadow property redirects EF's row-version tracking to Postgres's own `xmin` system column
            // (no real column is created), so the SECOND writer's SaveChangesAsync throws
            // DbUpdateConcurrencyException instead of silently overwriting the first — and because
            // DomainEventOutboxInterceptor drains into the outbox inside the SAME transaction, the
            // loser's domain events never reach the outbox either.
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();

            b.HasIndex(nameof(Payment.TenantId)).HasDatabaseName("ix_payments_tenant_id");
            // #3417 — the expiry sweep's query, and the only one that reads across tenants: status first
            // (it is the selective term — Pending is a small minority of a mature table), created_at second
            // so the age cut and the oldest-first ordering are both served by the same index.
            b.HasIndex(nameof(Payment.Status), nameof(Payment.CreatedAt))
             .HasDatabaseName("ix_payments_status_created_at");
            // Still unique per tenant, and still the callback's matching key — only its column is named
            // for what it is now. Several settlement rows may share an OrderId; no two may share this.
            b.HasIndex(nameof(Payment.TenantId), nameof(Payment.ProviderOrderRef))
             .IsUnique()
             .HasDatabaseName("uq_payments_tenant_order_id");
            b.HasIndex(nameof(Payment.TenantId), nameof(Payment.OrderId))
             .HasDatabaseName("ix_payments_tenant_order_id");
        });

        builder.Entity<Order>(b =>
        {
            b.ToTable("orders", "payments");
            b.HasKey(o => o.Id);
            b.Property(o => o.Id)
             .HasConversion(id => id.Value, raw => new OrderId(raw))
             .HasColumnName("id");
            b.Property(o => o.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            // DEC-094 rule 1 (#4544) — who is PAID, next to the tenant that says where. Same complex
            // property shape and same string-valued Kind as the connection's own owner above, so the two
            // compare column-for-column when a settlement is traced back to the rail it ran through.
            b.ComplexProperty(o => o.Payee, o =>
            {
                o.Property(x => x.Kind).HasColumnName("payee_kind").HasConversion<string>().HasMaxLength(32);
                o.Property(x => x.Id).HasColumnName("payee_id");
            });
            // #6293 — ix_orders_payee_created_at (payee_kind, payee_id, created_at), serving the Teacher
            // facet's payee-scoped window queries, is created by the AddOrderPayeeCreatedAtIndex
            // migration, not declared here. Same limitation as the connection-owner index above: EF
            // cannot index a ComplexProperty's own members.
            // #4638 — same discriminated shape as Payment.ClientId above.
            b.ComplexProperty(o => o.ClientId, c =>
            {
                c.Property(x => x.Kind).HasColumnName("client_kind").HasConversion<string>().HasMaxLength(32);
                c.Property(x => x.Value).HasColumnName("client_id");
            });
            b.Property(o => o.AmountDueKopecks).HasColumnName("amount_due_kopecks");
            b.Property(o => o.Description).HasColumnName("description").HasMaxLength(512);
            b.Property(o => o.ClientDisplayName).HasColumnName("client_display_name").HasMaxLength(256);
            b.Property(o => o.CreatedAt).HasColumnName("created_at");
            b.Property(o => o.VoidedAt).HasColumnName("voided_at");
            b.Property(o => o.VoidReason).HasColumnName("void_reason").HasMaxLength(256);
            // #9386 — the host took the order off «Потребує дії» without a payment (the debt stays).
            b.Property(o => o.HostHiddenAt).HasColumnName("host_hidden_at");
            b.Property(o => o.AttemptLapsedAt).HasColumnName("attempt_lapsed_at");
            b.Property(o => o.PayByUtc).HasColumnName("pay_by_utc");
            b.Property(o => o.LastReminderRequestedAt).HasColumnName("last_reminder_requested_at");

            // The append-only subject list, stored as a PostgreSQL text[] from the aggregate's private
            // backing field. The aggregate exposes it read-only, so the mapping addresses the field.
            b.PrimitiveCollection<List<string>>("_subjectRefs")
             .HasColumnName("subject_refs")
             .HasColumnType("text[]")
             .Metadata.SetValueComparer(new ValueComparer<List<string>>(
                 (a, b) => a != null && b != null && a.SequenceEqual(b),
                 v => v.Aggregate(0, (h, s) => HashCode.Combine(h, s.GetHashCode(StringComparison.Ordinal))),
                 v => new List<string>(v)));
            b.Ignore(o => o.SubjectRefs);
            b.Ignore(o => o.CurrentSubjectRef);
            b.Ignore(o => o.DomainEvents);

            b.HasIndex(nameof(Order.TenantId)).HasDatabaseName("ix_orders_tenant_id");
            // #3988 — the unattempted sweep's index. PARTIAL, because the sweep's whole point is that it
            // almost always returns nothing: the filter matches only orders still eligible to be announced,
            // so the index stays a small fraction of the table and every row already announced or voided
            // leaves it for good. Without it the every-15-minute platform-wide scan is a seq scan + sort of
            // a table that only grows — the same shape #3417 indexed deliberately (ix_payments_status_created_at).
            b.HasIndex(nameof(Order.CreatedAt))
             .HasDatabaseName("ix_orders_unattempted_created_at")
             .HasFilter("voided_at IS NULL AND attempt_lapsed_at IS NULL AND amount_due_kopecks > 0");
            // FindBySubjectRefAsync is `<ref> = ANY(subject_refs)`, which a GIN index on the array serves.
            b.HasIndex("_subjectRefs").HasMethod("gin").HasDatabaseName("ix_orders_subject_refs");
        });

        builder.Entity<StoredPaymentMethod>(b =>
        {
            b.ToTable("stored_payment_methods", "payments");
            b.HasKey(m => m.Id);
            b.Property(m => m.Id)
             .HasConversion(id => id.Value, raw => new StoredPaymentMethodId(raw))
             .HasColumnName("id");
            b.Property(m => m.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            // #4638 — same discriminated shape as Payment.ClientId above.
            b.ComplexProperty(m => m.ClientId, c =>
            {
                c.Property(x => x.Kind).HasColumnName("client_kind").HasConversion<string>().HasMaxLength(32);
                c.Property(x => x.Value).HasColumnName("client_id");
            });
            b.Property(m => m.Provider).HasColumnName("provider");
            // Ciphertext (at-rest encrypted via ICredentialEncryptionService) — no max length, mirrors
            // PaymentProviderConnection.CredentialRef's unconstrained credential_ciphertext column.
            b.Property(m => m.ProviderToken)
             .HasConversion(t => t.Value, raw => new ProviderToken(raw))
             .HasColumnName("provider_token");
            // Deterministic SHA-256 hex digest (64 chars) — the lookup/uniqueness key, since the
            // ciphertext above can't be matched by equality across separate encryptions.
            b.Property(m => m.TokenHash).HasColumnName("token_hash").HasMaxLength(64);
            b.Property(m => m.Status).HasColumnName("status");
            b.ComplexProperty(m => m.Display, d =>
            {
                d.Property(x => x.Brand).HasColumnName("display_brand").HasMaxLength(32);
                d.Property(x => x.Last4).HasColumnName("display_last4").HasMaxLength(4);
                d.Property(x => x.ExpiryMonth).HasColumnName("display_expiry_month");
                d.Property(x => x.ExpiryYear).HasColumnName("display_expiry_year");
            });
            b.Property(m => m.SavedAt).HasColumnName("saved_at");
            b.Property(m => m.RevokedAt).HasColumnName("revoked_at");
            b.Ignore(m => m.DomainEvents);

            // #4638 — both indexes below are created by the PaymentClientIdKind migration, not declared
            // here: EF cannot index the members of a complex property (client_id/client_kind are now
            // members of ClientId, not top-level properties), which also means the model snapshot does
            // not know about them and will not drop them. Same pattern as
            // PaymentProviderConnection.Owner's uq_payment_provider_connections_owner_provider above.
        });

        // #5887 — a Monobank callback held until its payee's credential resolves again; see the
        // aggregate's own doc comment.
        builder.Entity<QueuedMonobankCallback>(b =>
        {
            b.ToTable("queued_monobank_callbacks", "payments");
            b.HasKey(q => q.Id);
            b.Property(q => q.Id)
             .HasConversion(id => id.Value, raw => new QueuedMonobankCallbackId(raw))
             .HasColumnName("id");
            b.Property(q => q.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(q => q.MonobankInvoiceId)
             .HasConversion(id => id.Value, raw => new MonobankInvoiceId(raw))
             .HasColumnName("monobank_invoice_id");
            b.Property(q => q.PaymentId)
             .HasConversion(id => id.Value, raw => new PaymentId(raw))
             .HasColumnName("payment_id");
            b.Property(q => q.IsWalletCallback).HasColumnName("is_wallet_callback");
            // #10905 (audit B1) — SHA-256 hex of the plaintext body; part of the uniqueness key so a distinct delivery is queued and a verbatim one is not.
            b.Property(q => q.BodyHash).HasColumnName("body_hash").HasMaxLength(64).HasDefaultValue(string.Empty);
            // Ciphertext, at-rest encrypted via ICredentialEncryptionService — no max length, same
            // unconstrained shape as StoredPaymentMethod.ProviderToken and
            // PaymentProviderConnection.CredentialRef above.
            b.Property(q => q.RawBodyCipherText).HasColumnName("raw_body_ciphertext");
            b.Property(q => q.XSignBase64).HasColumnName("x_sign_base64");
            b.Property(q => q.ReceivedAt).HasColumnName("received_at");
            // String, not ordinal — see QueuedCallbackStatus's own doc comment.
            b.Property(q => q.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(32);
            b.Property(q => q.ResolvedAt).HasColumnName("resolved_at");

            // The queue's own uniqueness rule: one row per distinct body per (tenant, invoice, kind) — a verbatim redelivery is a no-op, and the handler caps
            // how many distinct bodies one key may hold (#10905 B1), so an unauthenticated replay of an invoiceId still cannot grow storage without limit.
            b.HasIndex(nameof(QueuedMonobankCallback.TenantId), nameof(QueuedMonobankCallback.MonobankInvoiceId), nameof(QueuedMonobankCallback.IsWalletCallback), nameof(QueuedMonobankCallback.BodyHash))
             .IsUnique()
             .HasDatabaseName("uq_queued_monobank_callbacks_tenant_invoice_kind_body");
            // The replay sweep's own query: oldest-first, filtered to Pending, mirrors
            // ix_payments_status_created_at's reasoning for the sibling stuck-payment sweep.
            b.HasIndex(nameof(QueuedMonobankCallback.Status), nameof(QueuedMonobankCallback.ReceivedAt))
             .HasDatabaseName("ix_queued_monobank_callbacks_status_received_at");
        });

        // #10937 B6 — a LiqPay callback held until its payee's credential resolves again; see the aggregate's own doc comment.
        builder.Entity<QueuedLiqPayCallback>(b =>
        {
            b.ToTable("queued_liqpay_callbacks", "payments");
            b.HasKey(q => q.Id);
            b.Property(q => q.Id)
             .HasConversion(id => id.Value, raw => new QueuedLiqPayCallbackId(raw))
             .HasColumnName("id");
            b.Property(q => q.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(q => q.ProviderOrderRef).HasColumnName("provider_order_ref").HasMaxLength(128);
            b.Property(q => q.PaymentId)
             .HasConversion(id => id.Value, raw => new PaymentId(raw))
             .HasColumnName("payment_id");
            b.Property(q => q.BodyHash).HasColumnName("body_hash").HasMaxLength(64);
            b.Property(q => q.DataCipherText).HasColumnName("data_ciphertext");
            b.Property(q => q.Signature).HasColumnName("signature");
            b.Property(q => q.ReceivedAt).HasColumnName("received_at");
            b.Property(q => q.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(32);
            b.Property(q => q.ResolvedAt).HasColumnName("resolved_at");
            // ADR-0029 — xmin-backed optimistic concurrency, as on Payment (#5064): two sweeps cannot both move one entry out of Pending. A lost race surfaces as a failed row in the sweep, retried next tick.
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();

            b.HasIndex(nameof(QueuedLiqPayCallback.TenantId), nameof(QueuedLiqPayCallback.ProviderOrderRef), nameof(QueuedLiqPayCallback.BodyHash))
             .IsUnique()
             .HasDatabaseName("uq_queued_liqpay_callbacks_tenant_order_ref_body");
            b.HasIndex(nameof(QueuedLiqPayCallback.Status), nameof(QueuedLiqPayCallback.ReceivedAt))
             .HasDatabaseName("ix_queued_liqpay_callbacks_status_received_at");
        });

        // #2949 — a singleton per tenant: TenantId IS the key (no surrogate id), one policy row per studio.
        builder.Entity<TenantPaymentPolicy>(b =>
        {
            b.ToTable("tenant_payment_policies", "payments");
            b.HasKey(p => p.TenantId);
            b.Property(p => p.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(p => p.TimingPolicy).HasColumnName("timing_policy");
            b.Property(p => p.ExpirySeatPolicy).HasColumnName("expiry_seat_policy");
            b.Property(p => p.CashAccepted).HasColumnName("cash_accepted").HasDefaultValue(true);
            b.Property(p => p.RefundDestination).HasColumnName("refund_destination").HasDefaultValue(RefundDestination.SameWay);
            b.Property(p => p.UpdatedAt).HasColumnName("updated_at");
        });

        // #11745 — a teacher's own payment rules: a singleton per PERSON (ActorId is the key), platform-owned, with no tenant column. Both rules are nullable: null is «not set», and the studio's governs.
        builder.Entity<PractitionerPaymentPolicy>(b =>
        {
            b.ToTable("practitioner_payment_policies", "payments");
            b.HasKey(p => p.ActorId);
            b.Property(p => p.ActorId)
             .HasConversion(id => id.Value, raw => new PlatformActorId(raw))
             .HasColumnName("actor_id");
            b.Property(p => p.TimingPolicy).HasColumnName("timing_policy");
            b.Property(p => p.CashAccepted).HasColumnName("cash_accepted");
            b.Property(p => p.UpdatedAt).HasColumnName("updated_at");
        });

        builder.Entity<TenantTrialPolicy>(b =>
        {
            b.ToTable("tenant_trial_policies", "payments");
            b.HasKey(p => p.TenantId);
            b.Property(p => p.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(p => p.Enabled).HasColumnName("enabled");
            b.Property(p => p.Mode).HasColumnName("mode");
            b.Property(p => p.DiscountedPriceKopecks).HasColumnName("discounted_price_kopecks");
            b.Property(p => p.UpdatedAt).HasColumnName("updated_at");
            // Mapping hygiene (#3187): a List<object> is not a column. The outbox interceptor reads the
            // events off the tracked instance at SaveChanges, so ignoring the column still publishes them.
            b.Ignore(p => p.DomainEvents);
        });

        // #8074 — a percent off one single class, given by a studio's reward rule.
        builder.Entity<DiscountCoupon>(b =>
        {
            b.ToTable("discount_coupons", "payments");
            b.HasKey(c => c.Id);
            b.Property(c => c.Id)
             .HasConversion(id => id.Value, raw => new DiscountCouponId(raw))
             .HasColumnName("id");
            b.Property(c => c.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(c => c.ClientId).HasColumnName("client_id");
            b.Property(c => c.Percent).HasColumnName("percent");
            b.Property(c => c.SourceGrantId).HasColumnName("source_grant_id");
            b.Property(c => c.IssuedAt).HasColumnName("issued_at");
            b.Property(c => c.ExpiresAt).HasColumnName("expires_at");
            b.Property(c => c.OrderId)
             .HasConversion(id => id.HasValue ? id.Value.Value : (Guid?)null, raw => raw.HasValue ? new OrderId(raw.Value) : (OrderId?)null)
             .HasColumnName("order_id");
            b.Property(c => c.ReleasedAt).HasColumnName("released_at");
            b.Ignore(c => c.IsRedeemed);
            // Two bookings confirmed at once must not both take one coupon: the second save throws and its delivery is retried.
            b.Property<uint>("Version").HasColumnName("xmin").IsRowVersion();
            b.HasIndex(c => new { c.TenantId, c.SourceGrantId }).IsUnique().HasDatabaseName("uq_discount_coupons_tenant_grant");
            b.HasIndex(c => new { c.TenantId, c.ClientId }).HasDatabaseName("ix_discount_coupons_tenant_client");
            b.HasIndex(c => c.OrderId).HasDatabaseName("ix_discount_coupons_order");
        });

        // #3250 — the trial-policy-change audit trail. Infrastructure bookkeeping, keyed by a surrogate id;
        // SourceOutboxMessageId is uniquely indexed so a replayed outbox event cannot write a duplicate row.
        builder.Entity<TrialPolicyChangeAudit>(b =>
        {
            b.ToTable("trial_policy_change_audits", "payments");
            b.HasKey(a => a.Id);
            b.Property(a => a.Id).HasColumnName("id");
            b.Property(a => a.SourceOutboxMessageId).HasColumnName("source_outbox_message_id");
            b.Property(a => a.TenantId)
             .HasConversion(id => id.Value, raw => new TenantId(raw))
             .HasColumnName("tenant_id");
            b.Property(a => a.Enabled).HasColumnName("enabled");
            b.Property(a => a.Mode).HasColumnName("mode");
            b.Property(a => a.DiscountedPriceKopecks).HasColumnName("discounted_price_kopecks");
            b.Property(a => a.PreviousEnabled).HasColumnName("previous_enabled");
            b.Property(a => a.PreviousMode).HasColumnName("previous_mode");
            b.Property(a => a.PreviousDiscountedPriceKopecks).HasColumnName("previous_discounted_price_kopecks");
            b.Property(a => a.OccurredAt).HasColumnName("occurred_at");
            b.HasIndex(nameof(TrialPolicyChangeAudit.SourceOutboxMessageId))
             .IsUnique()
             .HasDatabaseName("uq_trial_policy_change_audits_source_outbox_message_id");
            b.HasIndex(nameof(TrialPolicyChangeAudit.TenantId))
             .HasDatabaseName("ix_trial_policy_change_audits_tenant_id");
        });
    }
}
