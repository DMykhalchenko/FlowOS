// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Student;

// The phone and e-mail the signed-in account holds (the ones «Безпека» shows). A student may copy either into
// the contact-disclosure field by an explicit action (DEC-169); reading them discloses nothing.
public sealed record AccountContactDto(string? Phone, string? Email);

public interface IAccountContactClient
{
    Task<AccountContactDto> GetOwnAsync(ClaimsPrincipal user, CancellationToken cancellationToken);
}

// Resolves the user manager from a fresh child scope per call, so it never shares the circuit's DbContext with a
// sibling component's overlapping load (ADR-0014, #2453).
public sealed class AccountContactClient(IServiceScopeFactory scopeFactory) : IAccountContactClient
{
    public async Task<AccountContactDto> GetOwnAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var account = await manager.GetUserAsync(user).ConfigureAwait(false);
        return new AccountContactDto(account?.PhoneNumber, account?.Email);
    }
}
