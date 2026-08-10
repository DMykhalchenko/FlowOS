namespace FlowOS.Modules.Messenger.Domain.Entities;

// Ordinal-persisted — append-only, values are never renumbered or reordered (AGENTS.md).
//
// No Pending here, unlike TelegramBindingStatus — but the 2026-08-06 rationale that used to be recorded
// here ("OAuth-initiated only, actor always known at creation") turned out to rest on a technically
// unachievable premise: #3854 confirmed against Meta's own Messenger Platform docs that a real Send-API
// PSID/IGSID can only exist once the person has messaged the studio's Page/IG account first — the exact
// "cold inbound message to correlate later" case this comment used to say didn't apply. See
// docs/architecture/messenger-identity-binding.md for the corrected design (Pending reintroduced,
// mirroring TelegramBindingStatus) and its follow-up Feature issue for when Pending is actually added here.
public enum MessengerBindingStatus
{
    Active = 1,
    Revoked = 2,
}
