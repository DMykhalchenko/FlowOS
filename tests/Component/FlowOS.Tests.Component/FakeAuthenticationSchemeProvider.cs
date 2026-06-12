using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace FlowOS.Tests.Component;

// Test double for IAuthenticationSchemeProvider: reports exactly the named schemes as registered,
// standing in for "these social providers have configured credentials".
internal sealed class FakeAuthenticationSchemeProvider : IAuthenticationSchemeProvider
{
    private readonly List<AuthenticationScheme> _schemes;

    public FakeAuthenticationSchemeProvider(params string[] schemeNames) =>
        _schemes = [.. schemeNames.Select(n => new AuthenticationScheme(n, n, typeof(CookieAuthenticationHandler)))];

    public Task<IEnumerable<AuthenticationScheme>> GetAllSchemesAsync() =>
        Task.FromResult<IEnumerable<AuthenticationScheme>>(_schemes);

    public Task<AuthenticationScheme?> GetSchemeAsync(string name) =>
        Task.FromResult(_schemes.FirstOrDefault(s => s.Name == name));

    public Task<IEnumerable<AuthenticationScheme>> GetRequestHandlerSchemesAsync() =>
        Task.FromResult<IEnumerable<AuthenticationScheme>>([]);

    public Task<AuthenticationScheme?> GetDefaultAuthenticateSchemeAsync() => Task.FromResult<AuthenticationScheme?>(null);
    public Task<AuthenticationScheme?> GetDefaultChallengeSchemeAsync() => Task.FromResult<AuthenticationScheme?>(null);
    public Task<AuthenticationScheme?> GetDefaultForbidSchemeAsync() => Task.FromResult<AuthenticationScheme?>(null);
    public Task<AuthenticationScheme?> GetDefaultSignInSchemeAsync() => Task.FromResult<AuthenticationScheme?>(null);
    public Task<AuthenticationScheme?> GetDefaultSignOutSchemeAsync() => Task.FromResult<AuthenticationScheme?>(null);
    public void AddScheme(AuthenticationScheme scheme) { }
    public void RemoveScheme(string name) { }
}
