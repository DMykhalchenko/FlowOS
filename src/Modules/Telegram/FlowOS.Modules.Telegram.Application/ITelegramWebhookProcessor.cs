// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Telegram.Application;

public interface ITelegramWebhookProcessor
{
    Task ProcessAsync(string tenantToken, string rawJson, CancellationToken cancellationToken);
}
