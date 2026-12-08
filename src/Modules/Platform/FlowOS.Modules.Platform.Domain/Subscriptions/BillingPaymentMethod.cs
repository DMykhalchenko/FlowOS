// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Platform.Domain.Subscriptions;

// The card-on-file for a subject's PLATFORM subscription (#3180b, DEC-067) — the credential FlowOS charges
// to renew Pro. A SIBLING aggregate to Subscription, not a field on it: the token's secrecy, the revoke
// lifecycle and GDPR erasure are all independent of the subscription's status.
//
// Marker-less and subject-keyed (SubscriptionSubject), exactly like Subscription — it owns EITHER a studio
// (TenantId) or a practitioner (PlatformActorId) and must carry no tenant FK (anti-capture). It is the
// platform-billing context's OWN aggregate, sharing nothing with the client→studio Payments module's
// StoredPaymentMethod — its own table, its own RecurringToken type, its own provider credential.
public sealed class BillingPaymentMethod : IHasDomainEvents
{
    private readonly List<object> _events = [];

    public BillingPaymentMethodId Id { get; private set; }
    public SubscriptionSubject Subject { get; private set; }
    public BillingProvider Provider { get; private set; }
    public RecurringToken Token { get; private set; }

    // Deterministic lookup key for the token: RecurringToken holds an at-rest-encrypted ciphertext
    // (non-deterministic per encryption) and cannot be matched by equality — the application computes this
    // before constructing the aggregate, the same seam Payments' StoredPaymentMethod.TokenHash uses.
    public string TokenHash { get; private set; } = string.Empty;

    public CardDisplay Display { get; private set; }
    public BillingPaymentMethodStatus Status { get; private set; }
    public DateTimeOffset SavedAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }

    /// <summary>
    /// Who saved the card (DEC-429): it is revoked when that person deletes their account, whatever the subject. Null for a space's card
    /// saved before this was kept and not attributable to one owner.
    /// </summary>
    public PlatformActorId? SavedBy { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();

    public void ClearDomainEvents() => _events.Clear();

    // Required by EF Core for materialization.
    private BillingPaymentMethod() { }

    private BillingPaymentMethod(
        BillingPaymentMethodId id, SubscriptionSubject subject, BillingProvider provider,
        RecurringToken token, string tokenHash, CardDisplay display, DateTimeOffset now, PlatformActorId? savedBy)
    {
        Id = id;
        Subject = subject;
        Provider = provider;
        Token = token;
        TokenHash = tokenHash;
        Display = display;
        Status = BillingPaymentMethodStatus.Active;
        SavedAt = now;
        SavedBy = savedBy;
    }

    public static BillingPaymentMethod Save(
        SubscriptionSubject subject, BillingProvider provider, RecurringToken token, string tokenHash,
        CardDisplay display, DateTimeOffset now, PlatformActorId? savedBy = null)
    {
        if (string.IsNullOrWhiteSpace(token.Value))
            throw new InvalidOperationException("platform.billing.method_token_required");
        if (string.IsNullOrWhiteSpace(tokenHash))
            throw new InvalidOperationException("platform.billing.method_token_hash_required");

        var method = new BillingPaymentMethod(BillingPaymentMethodId.New(), subject, provider, token, tokenHash, display, now, savedBy);
        method._events.Add(new BillingMethodSaved(method.Id, subject, provider, display, now));
        return method;
    }

    // Idempotent — a repeat Revoke on an already-Revoked method is a safe no-op (mirrors Payments'
    // StoredPaymentMethod.Revoke). Never a hard delete: the audit row survives, the card just stops being
    // charged.
    public void Revoke(DateTimeOffset now)
    {
        if (Status == BillingPaymentMethodStatus.Revoked)
            return;

        Status = BillingPaymentMethodStatus.Revoked;
        RevokedAt = now;
        _events.Add(new BillingMethodRevoked(Id, Subject, now));
    }

    // GDPR erasure — destroy the token (the one thing that can charge) while preserving the audit row
    // (who, when, which brand). Idempotent: erasing an already-empty token raises nothing.
    public void EraseToken(DateTimeOffset now)
    {
        if (string.IsNullOrEmpty(Token.Value))
            return;

        Token = new RecurringToken(string.Empty);
        TokenHash = string.Empty;
        _events.Add(new BillingMethodTokenErased(Id, Subject, now));
    }
}
