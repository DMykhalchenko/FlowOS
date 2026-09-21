// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Web.Account;

// #5976 / DEC-141 §5 — the ONE place OperatorLockedSignInException becomes an answer. It has to sit INSIDE
// DomainProblemDetailsMiddleware (registered after it): the exception is an InvalidOperationException, and the
// outer one would otherwise turn a locked person's sign-in into a problem-details 4xx.
internal sealed class OperatorLockedSignInMiddleware(RequestDelegate next, ILogger<OperatorLockedSignInMiddleware> logger)
{
    internal const string ViolationCode = "locked_operator";
    internal const string NeutralCode = "locked_neutral";

    public async Task InvokeAsync(HttpContext http)
    {
        try
        {
            await next(http);
        }
        catch (OperatorLockedSignInException ex) when (!http.Response.HasStarted)
        {
            // No account id, no reason: this line must be safe in any log sink, and «a locked account tried a
            // door» is all an operator reading it needs.
            logger.LogInformation("Sign-in refused: the account is locked by an operator ({Kind}).", ex.Kind);

            if (ex.Kind == AccountLockKind.Violation && !string.IsNullOrWhiteSpace(ex.Reason))
            {
                OperatorLockNoticeCookie.Write(http, ex.Reason);
                http.Response.Redirect($"{OperatorLockNoticeCookie.SignInPath}?error={ViolationCode}");
                return;
            }

            http.Response.Redirect($"{OperatorLockNoticeCookie.SignInPath}?error={NeutralCode}");
        }
    }
}
