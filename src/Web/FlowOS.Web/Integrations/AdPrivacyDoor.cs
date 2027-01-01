// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Integrations;

/// <summary>
/// From the link to the window of the same page. The link stands inside a photo, a sheet or a sentence, and a window drawn there would be cut by it,
/// so the page draws the window at its root. A booking opened over a profile has its own page, so only one of the two windows answers.
/// </summary>
public sealed class AdPrivacyDoor
{
    public event Action<AdPage, AdPrivacyOwner>? Opened;

    public void Open(AdPage page, AdPrivacyOwner owner) => Opened?.Invoke(page, owner);
}
