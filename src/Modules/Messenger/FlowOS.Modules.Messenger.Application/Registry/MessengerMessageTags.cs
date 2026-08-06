namespace FlowOS.Modules.Messenger.Application.Registry;

// Meta's Messenger Platform Message Tags — the fixed, Meta-defined enum that lets a page send outside
// the 24h standard messaging window for a qualifying, non-promotional update. Unlike a WhatsApp
// template name, a tag is not registered or approved per-app; it is one of exactly these values.
// See developers.facebook.com/docs/messenger-platform/send-messages/message-tags. Confirm this list
// against the live Meta App at the #3710 App Review checkpoint (owner checkpoint 10.08, #3680) before
// treating it as final — Meta has narrowed this enum before and may again.
public static class MessengerMessageTags
{
    public const string ConfirmedEventUpdate = "CONFIRMED_EVENT_UPDATE";
    public const string PostPurchaseUpdate = "POST_PURCHASE_UPDATE";
    public const string AccountUpdate = "ACCOUNT_UPDATE";
    public const string HumanAgent = "HUMAN_AGENT";
}
