// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components;

/// <summary>The person came back to a shared page from what its host opened over it (#13905): in the app a purchase is made in the browser, and the page under it may be stale by then. The web cascades none.</summary>
public sealed class ScreenReturn
{
    public event Action? Happened;

    public void Tell() => Happened?.Invoke();
}
