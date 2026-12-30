// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.App.DeepLinks;

// Where the page an event leads to opens (#13850): the class in the app, as a sheet over the list; every other page of the product on the web, until the app has it.
public static class ShellTarget
{
    private const string ClassPath = "/me/event/";

    /// <summary>The address inside the app, or null when the page is the web's.</summary>
    public static string? InApp(string href) =>
        href.StartsWith(ClassPath, StringComparison.OrdinalIgnoreCase) && Guid.TryParse(href[ClassPath.Length..], out var slot) ? $"/me/feed?event={slot}" : null;
}
