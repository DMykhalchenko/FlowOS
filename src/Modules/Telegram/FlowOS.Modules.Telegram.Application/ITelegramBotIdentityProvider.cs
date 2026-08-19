// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Telegram.Application;

// The studio bot's @username — the only thing missing to build a t.me deep link (#2570).
//
// It is asked of Telegram rather than stored, because it is Telegram's fact, not ours: a studio can
// rename its bot at any time and never tell us, and a link built from a stale username points at
// somebody else's bot. The token we hold is the source of truth for which bot we are.
public interface ITelegramBotIdentityProvider
{
    Task<string?> GetBotUsernameAsync(TenantId tenantId, CancellationToken cancellationToken);
}
