// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Domain.Zoom;

// Persisted as a string. Zoom's own user type: 1 Basic, 2 Licensed; anything else (unassigned, none) is
// treated as Basic — it cannot register participants either (zoom-integration.md §2).
public enum ZoomPlan
{
    Basic,
    Licensed,
}
