using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Tests.Component;

// The doubles every settings-page suite needs to render «Безпека» (the unified tree's Account block, #6951): a
// UserManager whose GetUserAsync short-circuits to null, its inert store, and a fixed auth-state provider.
// They lived inside the Teacher suite while that was the only page that opened on security.
internal sealed class FixedAuthStateProvider(Task<AuthenticationState> state) : AuthenticationStateProvider
{
    public override Task<AuthenticationState> GetAuthenticationStateAsync() => state;
}

// Minimal UserManager double — GetUserAsync short-circuits to null so the store is never touched.
internal sealed class FakeUserManager() : UserManager<FlowOSUser>(
    new NullUserStore(), null!, null!, [], [], null!, null!, null!, null!)
{
    public override Task<FlowOSUser?> GetUserAsync(ClaimsPrincipal principal) => Task.FromResult<FlowOSUser?>(null);
}

internal sealed class NullUserStore : IUserStore<FlowOSUser>
{
    public void Dispose() { }
    public Task<string> GetUserIdAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
    public Task<string?> GetUserNameAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
    public Task SetUserNameAsync(FlowOSUser user, string? userName, CancellationToken ct) => throw new NotSupportedException();
    public Task<string?> GetNormalizedUserNameAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
    public Task SetNormalizedUserNameAsync(FlowOSUser user, string? normalizedName, CancellationToken ct) => throw new NotSupportedException();
    public Task<IdentityResult> CreateAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
    public Task<IdentityResult> UpdateAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
    public Task<IdentityResult> DeleteAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
    public Task<FlowOSUser?> FindByIdAsync(string userId, CancellationToken ct) => throw new NotSupportedException();
    public Task<FlowOSUser?> FindByNameAsync(string normalizedUserName, CancellationToken ct) => throw new NotSupportedException();
}
