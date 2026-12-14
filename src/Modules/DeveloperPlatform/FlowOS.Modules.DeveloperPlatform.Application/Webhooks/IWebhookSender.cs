// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.DeveloperPlatform.Application.Webhooks;

// Null answer: delivered. Otherwise a short reason without any response content.
public interface IWebhookSender
{
    bool IsConfigured { get; }

    Task<string?> SendAsync(WebhookRequest request, CancellationToken cancellationToken);
}
