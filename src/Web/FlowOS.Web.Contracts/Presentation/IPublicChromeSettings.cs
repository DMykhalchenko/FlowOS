// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Presentation;

/// <summary>
/// What the public footer needs from configuration: whether the cookie manager is offered, whether the acquirer's own
/// mark is shown, and FlowOS's social accounts. The host reads the configuration and fills it; the layout reads this.
/// </summary>
public sealed record PublicChromeSettings(bool CookieManagerEnabled, bool ShowLiqPayMark, IReadOnlyList<(string Label, string Url)> SocialLinks);

public interface IPublicChromeSettings
{
    PublicChromeSettings Get();
}
