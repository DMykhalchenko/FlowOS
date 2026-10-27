// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// #8757 — the one move a list row carries on its pill (ListRow board: «Нагадати», «Повернути»). Numbered explicitly: a
// future «Продовжити» (#7332) and «Видати» (#7514) are appended, never inserted.
public enum FeedRowAction
{
    Remind = 1,
    Refund = 2,
}
