// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// #8757 — the one move a list row carries on its pill (ListRow board: «Нагадати», «Повернути»). Numbered explicitly: a
// future «Продовжити» (#7332) and «Видати» (#7514) are appended, never inserted.
public enum FeedRowAction
{
    Remind = 1,
    Refund = 2,
    // #7354 (D18-H5) — the host marks a rent charge «Отримано»: the landlord attests that the money arrived.
    Received = 3,
    // #12666 (owner 11.12, option c) — the teacher takes the money for their own abonement sale: «Прийняти» opens the sale, where the way it was paid is chosen.
    Accept = 4,
}
