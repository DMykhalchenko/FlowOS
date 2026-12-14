// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.DeveloperPlatform.Domain.Webhooks;

public enum WebhookDeliveryStatus
{
    Pending = 0,
    Delivered = 1,
    Failed = 2,
    // The installation, the scope or the address was gone at delivery time: never sent (blueprint §4).
    Cancelled = 3,
}
