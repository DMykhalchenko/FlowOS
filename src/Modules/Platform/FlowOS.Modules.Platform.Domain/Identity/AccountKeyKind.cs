// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Identity;

// DEC-432 (#12166) — what an account's key (`UserName`) is. Read from the key itself, never stored: the three shapes cannot be mistaken for
// one another (a phone is `+…`, an e-mail carries `@`, a Telegram key starts with `tg-`), so a stored kind could only ever disagree with it.
public enum AccountKeyKind
{
    Phone = 0,
    Email = 1,
    Telegram = 2,
}
