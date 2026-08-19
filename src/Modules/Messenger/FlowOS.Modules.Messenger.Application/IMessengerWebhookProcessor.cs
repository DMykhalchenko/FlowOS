// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Messenger.Application;

// Mirrors ITelegramWebhookProcessor. Unlike Telegram's per-tenant webhook URL (a token in the route),
// Meta allows one webhook URL per App shared across every Page/IG account — so the endpoint has no
// tenant hint of its own; the processor resolves it per entry, from each entry's Page/IG account id.
public interface IMessengerWebhookProcessor
{
    Task ProcessAsync(string rawJson, CancellationToken cancellationToken);
}
