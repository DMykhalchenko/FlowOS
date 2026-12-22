// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.App.DeepLinks;

// The https link of the product's host, as it came (the sign-in's answer is a link too, and is told apart by its address). A link that arrives while the web view may not exist yet (a cold start from a link): it waits here, and the page takes it when the view is ready.
public static class ShellLinks
{
    private static string? s_pending;

    public static event Action? Arrived;

    public static void Offer(string? link)
    {
        if (ShellDeepLink.TryToRelative(link) is null)
            return;

        s_pending = link;
        Arrived?.Invoke();
    }

    public static string? Take()
    {
        var link = s_pending;
        s_pending = null;
        return link;
    }
}
