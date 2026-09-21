// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Tenants;

namespace FlowOS.Modules.Platform.Application.Tenants;

/// <summary>
/// What a studio-status command left the studio as (#5979). <paramref name="Changed"/> is false for a repeat — the
/// aggregate raises no event, so no audit entry was written — which is how a caller says «already suspended» instead
/// of claiming a change it did not make.
/// </summary>
public sealed record TenantStatusChangeResult(TenantStatus Status, bool Changed);
