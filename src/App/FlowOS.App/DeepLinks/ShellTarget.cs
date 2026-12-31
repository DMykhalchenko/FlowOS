// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.App.DeepLinks;

// Where the page an event leads to opens (#13850): the class and the question about a finished one (#13864) in the app, as a sheet over the list; every other page of the product on the web, until the app has it.
public static class ShellTarget
{
    // The pages the app draws itself (the @page lines of Components/Pages). The router also finds the pages of the shared library, but those are drawn in the web's layout, whose services the app does not have: the view stopped answering (#13832).
    private static readonly HashSet<string> s_drawn = new(StringComparer.OrdinalIgnoreCase) { "", "/me/feed", "/me/notifications", "/calendar", "/not-found" };

    // The page of the web → what holds the same sheet open over the list.
    private static readonly (string Path, string Sheet)[] s_sheets = [("/me/event/", "event"), ("/me/close/", "close")];

    /// <summary>Whether the app has the page of this path; any other page of the product is the web's.</summary>
    public static bool Draws(string path) => s_drawn.Contains(path.TrimEnd('/'));

    /// <summary>The address inside the app, or null when the page is the web's.</summary>
    public static string? InApp(string href)
    {
        foreach (var (path, sheet) in s_sheets)
        {
            if (href.StartsWith(path, StringComparison.OrdinalIgnoreCase) && Guid.TryParse(href[path.Length..].TrimEnd('/'), out var id))
                return $"/me/feed?{sheet}={id}";
        }

        return null;
    }
}
