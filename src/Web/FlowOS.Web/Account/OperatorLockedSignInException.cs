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
internal sealed class OperatorLockedSignInException : InvalidOperationException
{
    private const string Code = "account.operator_locked";

    public OperatorLockedSignInException(AccountLockKind kind, string reason)
        : base(Code)
    {
        Kind = kind;
        Reason = reason;
    }

    // The three standard constructors exist because the BCL exception convention (RCS1194) requires them, as
    // it does of GoogleCalendarApiException. They default to Compromise with NO reason: the only construction
    // that could reach them is an accident, and the neutral message is the one that leaks nothing.
    public OperatorLockedSignInException()
        : this(AccountLockKind.Compromise, string.Empty)
    {
    }

    public OperatorLockedSignInException(string? message)
        : base(message)
    {
        Kind = AccountLockKind.Compromise;
        Reason = string.Empty;
    }

    public OperatorLockedSignInException(string? message, Exception? innerException)
        : base(message, innerException)
    {
        Kind = AccountLockKind.Compromise;
        Reason = string.Empty;
    }

    public AccountLockKind Kind { get; }

    // Operator-only for a Compromise lock: the middleware never puts it anywhere a person can read.
    public string Reason { get; }
}
