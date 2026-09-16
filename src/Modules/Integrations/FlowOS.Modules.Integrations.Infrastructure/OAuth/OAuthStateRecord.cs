// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Infrastructure.OAuth;

// #3173 — the persisted counterpart of Domain.OAuth.OAuthState, which is IOAuthStateStore's currency but
// is not itself EF-mapped (every other entity in this module is a plain class with a private ctor "for
// EF Core materialisation"; mapping a record's primary constructor would be the odd one out). A row here
// is pure anti-CSRF/anti-replay bookkeeping for the seconds between a redirect out and the callback back
// in — not a business aggregate, carries no domain events, and is deleted the instant it is consumed
// (PersistedOAuthStateStore.ConsumeAsync). A row from an ABANDONED flow (the admin never returns) is not
// swept — at one row per attempted connect and a ~10-minute TTL this is a slow, bounded accumulation, not
// a live concern; a cleanup pass is a follow-up if it ever needs to be, not built here.
public sealed class OAuthStateRecord
{
    public string Value { get; private set; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; private set; }

    private OAuthStateRecord() { } // for EF Core

    public OAuthStateRecord(string value, DateTimeOffset expiresAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        Value = value;
        ExpiresAt = expiresAt;
    }
}
