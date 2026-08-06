namespace FlowOS.Modules.Messenger.Application.Registry;

// Bound from configuration section "Messenger" (Infrastructure wiring: Templates sub-key) — one
// shared catalogue for the whole platform (see IMessengerTemplateRegistry). Keys are FlowOS
// TemplateKey values; values are the exact template names Meta has approved for the platform's App.
public sealed class MessengerTemplateOptions
{
    public Dictionary<string, string> Templates { get; init; } = [];
}
