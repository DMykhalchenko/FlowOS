// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Messenger.Domain.Entities;

// Ordinal-persisted — append-only, values are never renumbered or reordered (AGENTS.md).
//
// #3858 — Pending added per the corrected design (docs/architecture/messenger-identity-binding.md):
// a real Send-API PSID/IGSID only exists once the person has messaged the studio's Page/IG account
// first, so an inbound webhook must be able to record a binding before FlowOS knows which person it
// is — exactly the "cold inbound message to correlate later" case TelegramBindingStatus already has.
// Appended at 3, not inserted between Active/Revoked — see the ordinal-persistence rule above.
public enum MessengerBindingStatus
{
    Active = 1,
    Revoked = 2,
    Pending = 3,
}
