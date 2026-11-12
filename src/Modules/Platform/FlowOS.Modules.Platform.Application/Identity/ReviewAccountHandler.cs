// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Modules.Platform.Application.Identity;

// DEC-401 / #10222 — makes and ends a review account. Who may call it (a platform admin, through the host
// command, never an HTTP endpoint) is the caller's; what is enforced here is what only the act can re-prove: a
// reason, an account that is not already taken, a password the host's policy accepts, and the audit entry staged
// in the same unit of work, so a review account that is not audited does not exist.
public sealed class ReviewAccountHandler
{
    // DEC-401 ruling 3 — 30 days, a constant and not an option: a longer window is a new decision, not a setting.
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(30);

    private readonly IReviewAccountStore _store;
    private readonly OperatorAuditTrail _audit;
    private readonly TimeProvider _clock;

    public ReviewAccountHandler(IReviewAccountStore store, OperatorAuditTrail audit, TimeProvider clock)
    {
        _store = store;
        _audit = audit;
        _clock = clock;
    }

    public async Task<ReviewAccountCreated> CreateAsync(CreateReviewAccountCommand command, CancellationToken cancellationToken)
    {
        var reason = RequireReason(command.Reason);
        if (string.IsNullOrEmpty(command.Password))
            throw new InvalidOperationException("user.review_account_password_required");
        if (await _store.FindByEmailAsync(command.Email.Trim(), cancellationToken).ConfigureAwait(false) is not null)
            throw new InvalidOperationException("user.review_account_email_taken");

        var user = FlowOSUser.CreateReviewAccount(command.Email);
        user.PasswordHash = await _store.HashPasswordAsync(user, command.Password, cancellationToken).ConfigureAwait(false);
        var now = _clock.GetUtcNow();
        user.MarkAsReviewAccount(now, now + Lifetime);

        _audit.StageChange(command.Operator, OperatorAuditActions.UsersReviewAccountCreate, OperatorAuditSubjectKind.User, user.Id, null, reason);
        await _store.AddAsync(user, cancellationToken).ConfigureAwait(false);

        return new ReviewAccountCreated(user.Id, user.ReviewAccountExpiresAt!.Value);
    }

    public async Task RevokeAsync(RevokeReviewAccountCommand command, CancellationToken cancellationToken)
    {
        var reason = RequireReason(command.Reason);
        var user = await _store.FindByEmailAsync(command.Email.Trim(), cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("user.not_found");

        user.RevokeReviewAccount();
        _audit.StageChange(command.Operator, OperatorAuditActions.UsersReviewAccountRevoke, OperatorAuditSubjectKind.User, user.Id, null, reason);
        await _store.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static string RequireReason(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new InvalidOperationException("user.review_account_reason_required");
        return reason.Trim();
    }
}
