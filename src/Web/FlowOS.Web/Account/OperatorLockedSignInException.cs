// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Web.Account;

// #5976 / DEC-141 §5 — thrown by FlowOSSignInManager at the ONE place a session would be minted for an
// account an operator locked. It is thrown, not returned, because the ~nine doors that sign a person in do
// not share a result type and half of them (SignInManager.SignInAsync) have never had a way to say «no» —
// so a check that each door had to remember is a check a future door forgets. OperatorLockedSignInMiddleware
// is the single place it becomes the person-facing answer.
//
// It is only ever thrown AFTER the door's own proof (password, code, provider), by construction: minting a
// session is what a proof buys. That is what keeps the locked message from being an oracle for «is this
// account locked» to anyone who merely types an identifier.
internal sealed class OperatorLockedSignInException(AccountLockKind kind, string reason)
    : InvalidOperationException("account.operator_locked")
{
    public AccountLockKind Kind { get; } = kind;

    // Operator-only for a Compromise lock: the middleware never puts it anywhere a person can read.
    public string Reason { get; } = reason;
}
