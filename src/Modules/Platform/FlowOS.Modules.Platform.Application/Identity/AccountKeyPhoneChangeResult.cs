// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Identity;

public enum AccountKeyPhoneChangeResult
{
    Succeeded,
    AccountNotFound,
    PhoneAlreadyTaken,
    Failed,

    // #5532 — distinct from PhoneAlreadyTaken: the number is CONFIRMED on another account that isn't
    // keyed by it (e.g. via Telegram), so the remedy is a merge, not a retry with a different number.
    PhoneConfirmedElsewhere,
}
