// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Messenger.Application.Registry;

// Platform-level, not per-tenant (#3707 — confirmed against meta-integration-blueprint.md's DEC-064:
// all tenants authorize through the ONE shared FlowOS Meta App). A per-tenant table would model a
// choice no tenant actually has.
//
// Corrected post-review (#3725): the Facebook/Instagram Messenger Send API has no WhatsApp-style
// "provider-hosted approved copy" concept — Meta never renders template text for Messenger, the
// sender always supplies it. What Messenger DOES require is a Message Tag (a small fixed enum —
// see MessengerMessageTags) selected per template, which governs whether the message is allowed
// outside the 24h standard messaging window. So this registry, like
// TelegramMessageTemplateResolver, owns the rendered copy itself (locale-resolved, FlowOS-side) and
// additionally resolves the Message Tag the send must declare. Resolve returns null for an unknown
// templateKey so the caller reports TemplateNotApproved rather than sending untranslated content.
public interface IMessengerTemplateRegistry
{
    MessengerTemplate? Resolve(string templateKey, string locale, IReadOnlyDictionary<string, string>? parameters = null);
}

public sealed record MessengerTemplate(string Text, string MessageTag);
