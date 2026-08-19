// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Messenger.Application.Registry;

// Bound from configuration section "Messenger" (Infrastructure wiring: Templates sub-key) — one
// shared catalogue for the whole platform (see IMessengerTemplateRegistry). Keys are FlowOS
// TemplateKey values.
public sealed class MessengerTemplateOptions
{
    public Dictionary<string, MessengerTemplateDefinitionOptions> Templates { get; init; } = [];
}

// MessageTag must be one of Meta's current Message Tags (see MessengerMessageTags) — it is what lets
// the send cross the 24h standard-messaging window; Text is FlowOS's own locale-keyed copy, since
// Messenger (unlike WhatsApp) never hosts or approves message body text.
public sealed class MessengerTemplateDefinitionOptions
{
    public string MessageTag { get; init; } = string.Empty;
    public Dictionary<string, string> Text { get; init; } = [];

    // #3890 — used only for a key IMessengerTemplateRegistry knows carries named placeholders, and only
    // when the request supplies every one of them; otherwise Text above (parameter-free) is what is sent.
    // Never merged into Text: Text is the degrade fallback and must stay parameter-free forever.
    public Dictionary<string, string> ParameterizedText { get; init; } = [];
}
