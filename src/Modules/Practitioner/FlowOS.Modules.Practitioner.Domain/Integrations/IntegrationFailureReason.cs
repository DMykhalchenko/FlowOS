// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.Integrations;

// Ordinal-persisted, append-only — see AGENTS.md Code Conventions.
//
// TokenExpired is deliberately NOT a valid reason to call MarkDegraded — see the guard there. The
// blueprint's state diagram draws a single Syncing -> Degraded (SyncFailed) edge with no token-expiry
// branch, so this task names the interpretation explicitly (per #4414's DoD) rather than guessing
// silently: an expired token must be refreshed before the aggregate is allowed to record Degraded,
// so a caller that has not yet attempted a refresh cannot short-circuit straight to best-effort mode.
public enum IntegrationFailureReason
{
    ProviderError = 0,
    TokenExpired = 1,
    RefreshFailed = 2,
}
