// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Telegram;

/// <summary>#5304 — the waiting page's poll answer. One field, and it is a NAME rather than a boolean
/// pair: `ready:false` alone cannot tell "keep waiting" from "this is over", and a page that cannot tell
/// them apart either polls forever at a dead code or gives up on a live one.</summary>
/// <param name="Progress">A <see cref="FlowOS.Modules.Telegram.Domain.Entities.TelegramSignInProgress"/>
/// name — <c>Waiting</c>, <c>Ready</c> or <c>Dead</c>.</param>
internal sealed record TelegramSignInStatus(string Progress);
