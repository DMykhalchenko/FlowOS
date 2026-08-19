// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.HostFacet;

// Not permanent — activation has a bounded lifecycle.
// Active → PresenceConfirmed (RES-010: ≥2 distinct confirmers) → Closed (terminal).
public enum HostFacetStatus { Active, PresenceConfirmed, Closed }
