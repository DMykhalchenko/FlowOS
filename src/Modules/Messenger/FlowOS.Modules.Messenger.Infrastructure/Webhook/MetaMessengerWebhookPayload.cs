// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FlowOS.Modules.Messenger.Infrastructure.Webhook;

// Meta's inbound Messenger/Instagram webhook shape — only the fields #3858's correlation needs.
// See docs/architecture/messenger-identity-binding.md: the `ref` parameter arrives either on
// `messaging[].referral` (existing conversation, Messenger's "messaging_referrals" event, and
// Instagram's inbound-message referral object) or `messaging[].postback.referral` (Messenger's
// "Get Started" / new-conversation path via messaging_postbacks).
public sealed record MetaMessengerWebhookPayload(
    [property: JsonPropertyName("object")] string Object,
    [property: JsonPropertyName("entry")] IReadOnlyList<MetaMessengerWebhookEntry>? Entry);

public sealed record MetaMessengerWebhookEntry(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("messaging")] IReadOnlyList<MetaMessagingEvent>? Messaging);

public sealed record MetaMessagingEvent(
    [property: JsonPropertyName("sender")] MetaSender? Sender,
    [property: JsonPropertyName("referral")] MetaReferral? Referral,
    [property: JsonPropertyName("postback")] MetaPostback? Postback,
    [property: JsonPropertyName("message")] MetaMessageBody? Message)
{
    // Keys Meta sent that FlowOS does not read — kept only so the webhook can log the SHAPE of an event (names, never values):
    // a pairing code that did not arrive could not otherwise be told apart from one that arrived somewhere unexpected (#5374).
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? OtherKeys { get; init; }
}

public sealed record MetaSender([property: JsonPropertyName("id")] string? Id);

public sealed record MetaReferral(
    [property: JsonPropertyName("ref")] string? Ref,
    [property: JsonPropertyName("source")] string? Source = null,
    [property: JsonPropertyName("type")] string? Type = null);

public sealed record MetaPostback([property: JsonPropertyName("referral")] MetaReferral? Referral);

public sealed record MetaMessageBody([property: JsonPropertyName("mid")] string? Mid)
{
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? OtherKeys { get; init; }
}
