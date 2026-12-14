// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;
using FlowOS.Modules.DeveloperPlatform.Domain.Webhooks;

namespace FlowOS.Modules.DeveloperPlatform.Application.Webhooks;

public interface IWebhookDeliveryRepository
{
    Task<bool> ExistsAsync(AppInstallationId installationId, Guid sourceMessageId, CancellationToken cancellationToken);
    Task<IReadOnlyList<WebhookDelivery>> GetDueAsync(DateTimeOffset now, int batch, CancellationToken cancellationToken);
    void Add(WebhookDelivery delivery);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
