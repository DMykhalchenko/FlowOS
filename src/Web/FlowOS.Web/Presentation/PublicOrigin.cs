// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Presentation;

/// <summary>
/// The origin a link that leaves the app points at — a profile link a person copies, a canonical URL, a
/// calendar subscription, a payment return. It is the configured public origin
/// (<c>Account:BaseUrl</c> first, <c>Seo:BaseUrl</c> second — the order every letter already used) and only
/// when none is configured the origin of the current request. Reading the request alone leaks whatever host
/// the process was reached on (a container's internal name, an IP) into a link someone sends on (#7293).
/// </summary>
public static class PublicOrigin
{
    /// <summary>The configured origin without a trailing slash, or null. An empty value is not a configured one:
    /// both deploy composes declare <c>Account__BaseUrl: ${Account__BaseUrl:-}</c>, so the key exists and is "".</summary>
    public static string? Configured(IConfiguration configuration)
    {
        foreach (var key in new[] { "Account:BaseUrl", "Seo:BaseUrl" })
        {
            var value = configuration[key];
            if (!string.IsNullOrWhiteSpace(value))
                return value.Trim().TrimEnd('/');
        }

        return null;
    }

    // A component hands in its base address, which under the English prefix (DEC-412) is `https://host/en/`: the origin is the authority alone, never a path.
    public static string Resolve(IConfiguration configuration, string requestOrigin) =>
        Configured(configuration)
        ?? (Uri.TryCreate(requestOrigin.Trim(), UriKind.Absolute, out var uri) ? uri.GetLeftPart(UriPartial.Authority) : requestOrigin.Trim().TrimEnd('/'));

    public static string Resolve(IConfiguration configuration, HttpRequest request) =>
        Resolve(configuration, $"{request.Scheme}://{request.Host}");
}

/// <summary>
/// The same origin for components. Stateless on purpose: the request's own base address is passed in
/// (<c>NavigationManager.BaseUri</c>), so this holds no circuit state and is a singleton — a component cannot
/// reach a request origin of its own, but it already has the navigation manager that knows it.
/// </summary>
public interface IPublicOrigin
{
    /// <summary>The origin without a trailing slash.</summary>
    string Origin(string requestBaseUri);

    /// <summary>With a trailing slash — a drop-in for <c>NavigationManager.BaseUri</c>.</summary>
    string BaseUri(string requestBaseUri);
}

internal sealed class PublicOriginProvider : IPublicOrigin
{
    private readonly IConfiguration _configuration;

    public PublicOriginProvider(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public string Origin(string requestBaseUri) => PublicOrigin.Resolve(_configuration, requestBaseUri);

    public string BaseUri(string requestBaseUri) => Origin(requestBaseUri) + "/";
}
