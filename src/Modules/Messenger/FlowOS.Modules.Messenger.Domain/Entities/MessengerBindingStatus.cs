namespace FlowOS.Modules.Messenger.Domain.Entities;

// Ordinal-persisted — append-only, values are never renumbered or reordered (AGENTS.md).
//
// No Pending here, unlike TelegramBindingStatus. #3680's binding is OAuth-initiated only
// (owner decision, 2026-08-06): a person authenticates through FlowOS's own UI, so the
// actor is always known at creation — there is no cold inbound message to correlate later.
public enum MessengerBindingStatus
{
    Active = 1,
    Revoked = 2,
}
