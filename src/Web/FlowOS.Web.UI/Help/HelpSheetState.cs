// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Help;

/// <summary>
/// Which article the «Довідка» sheet shows (board HelpSheet). One per circuit, like the shell's other state: the «?» key opens it, the sheet in the shell root draws it, and a navigation
/// closes it (the sheet is over the page it explains; «Відкрити повністю ›» is a navigation too).
/// </summary>
public sealed class HelpSheetState
{
    public event Action? Changed;

    public string? OpenSlug { get; private set; }

    public void Open(string slug)
    {
        if (OpenSlug == slug)
            return;
        OpenSlug = slug;
        Changed?.Invoke();
    }

    public void Close()
    {
        if (OpenSlug is null)
            return;
        OpenSlug = null;
        Changed?.Invoke();
    }
}
