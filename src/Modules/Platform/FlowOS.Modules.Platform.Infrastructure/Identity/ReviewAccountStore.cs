// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Modules.Platform.Infrastructure.Identity;

// DEC-401 / #10222 — the same scoped PlatformDbContext the operator audit trail stages into, on purpose (see
// AccountControlStore): CreateAsync below saves the new account and the audit entry the handler staged in ONE
// transaction. The password is hashed here from the host's own hasher and judged by the host's own validators, so
// a review account never has a weaker password than an ordinary one.
internal sealed class ReviewAccountStore : IReviewAccountStore
{
    private readonly PlatformDbContext _db;
    private readonly UserManager<FlowOSUser> _users;

    public ReviewAccountStore(PlatformDbContext db, UserManager<FlowOSUser> users)
    {
        _db = db;
        _users = users;
    }

    public Task<FlowOSUser?> FindByEmailAsync(string email, CancellationToken cancellationToken) =>
        _users.FindByEmailAsync(email);

    public async Task<Guid?> FindPlatformOperatorIdAsync(string email, CancellationToken cancellationToken)
    {
        var user = await _users.FindByEmailAsync(email).ConfigureAwait(false);
        if (user is null)
            return null;

        var isOperator = await _users.IsInRoleAsync(user, FlowOSRoles.PlatformOwner).ConfigureAwait(false)
            || await _users.IsInRoleAsync(user, FlowOSRoles.PlatformAdmin).ConfigureAwait(false);
        return isOperator ? user.Id : null;
    }

    public async Task<string> HashPasswordAsync(FlowOSUser user, string password, CancellationToken cancellationToken)
    {
        foreach (var validator in _users.PasswordValidators)
        {
            var result = await validator.ValidateAsync(_users, user, password).ConfigureAwait(false);
            if (!result.Succeeded)
                throw new InvalidOperationException("user.review_account_password_rejected");
        }

        return _users.PasswordHasher.HashPassword(user, password);
    }

    public async Task AddAsync(FlowOSUser user, CancellationToken cancellationToken)
    {
        var result = await _users.CreateAsync(user).ConfigureAwait(false);
        if (!result.Succeeded)
            throw new InvalidOperationException("user.review_account_create_failed");
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
