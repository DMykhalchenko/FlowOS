namespace FlowOS.Modules.Platform.Domain.Subscriptions;

// Why a platform-billing charge was initiated — the async callback's only signal of what transition the
// result should drive. NOT persisted (it lives inside the provider order_id, decoded at reconcile time),
// so — unlike the ordinal-backed billing enums — reordering is harmless; it is matched by name.
public enum BillingChargePurpose
{
    // A hosted-capture: the subject added a card-on-file and made the first real charge (action:pay +
    // recurringbytoken). A success saves the token and converts the trial to Active.
    Capture,

    // A server-side recurring charge against the saved token — a renewal the scheduler drove. A success
    // advances the paid period; a failure enters dunning.
    Renewal,
}
