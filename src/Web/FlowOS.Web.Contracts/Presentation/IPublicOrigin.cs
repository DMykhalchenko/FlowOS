// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Presentation;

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
