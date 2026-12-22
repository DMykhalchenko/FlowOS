// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.App.DeepLinks;

// A link that arrives while the web view may not exist yet (a cold start from a link): it waits here, and the page takes it when the view is ready.
public static class ShellLinks
{
    private static string? s_pending;

    public static event Action? Arrived;

    public static void Offer(string? link)
    {
        if (ShellDeepLink.TryToRelative(link) is not { } relative)
            return;

        s_pending = relative;
        Arrived?.Invoke();
    }

    public static string? Take()
    {
        var relative = s_pending;
        s_pending = null;
        return relative;
    }
}
