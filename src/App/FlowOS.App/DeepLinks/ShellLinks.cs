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

    // The router is drawn, so a navigation will be heard: before that the web view takes the call and loses it, or refuses it (a cold start from a link, #13825). A page loaded afresh is not ready again until it is drawn.
    public static bool RouterReady { get; private set; }

    public static void SetRouterReady(bool ready)
    {
        RouterReady = ready;
        if (ready && s_pending is not null)
            Arrived?.Invoke();
    }

    // The web view refused a taken link: it waits for the next sign of readiness, in silence. Told as an arrival it would be taken at once by the same listener, round and round until the stack ends. A link that came meanwhile is the newer wish and stays.
    public static void PutBack(string link) => s_pending ??= link;

    public static string? Take()
    {
        var link = s_pending;
        s_pending = null;
        return link;
    }
}
