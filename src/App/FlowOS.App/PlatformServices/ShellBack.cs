// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.App.PlatformServices;

// What the phone's «back» closes when the web view has no step back to offer (#13839). A sheet opened by a link stands over a list the person never touched, and the
// engine leaves such a step out of its history: it says it cannot go back, and the system closes the app with the sheet still open.
// Kept by page, because the page that comes speaks before the one that goes is disposed.
public class ShellBack
{
    private object? _page;
    private Func<Task>? _close;
    private bool _covers;

    public event Action? Changed;

    public bool HasOpen => _close is not null;

    /// <summary>What is open lies over the dock, which then steps aside. A category of the settings is a page and leaves it.</summary>
    public bool CoversDock => HasOpen && _covers;

    /// <summary>The page says how its open sheet is closed, or null when none is open.</summary>
    public void Set(object page, Func<Task>? close, bool coversDock = true)
    {
        if (close is null && !ReferenceEquals(page, _page))
            return;

        var before = (HasOpen, CoversDock);
        _page = close is null ? null : page;
        _close = close;
        _covers = coversDock;
        if ((HasOpen, CoversDock) != before)
            Changed?.Invoke();
    }

    /// <summary>The window is gone with its page, which may never be disposed: what it had open is not the next window's.</summary>
    public void Forget()
    {
        if (_page is { } page)
            Set(page, null);
    }

    public Task CloseAsync() => _close?.Invoke() ?? Task.CompletedTask;
}
