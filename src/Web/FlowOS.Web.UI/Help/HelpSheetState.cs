// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Help;

/// <summary>
/// What the help sheet shows: the choice «Чим допомогти?» (board WaiterMenu, D52-K25) or an article (board HelpSheet). One per circuit, like the shell's other state: the key in the header
/// opens it, the sheet in the shell root draws it, and a navigation closes it (the sheet is over the page it explains; «Відкрити повністю ›» is a navigation too).
/// </summary>
public sealed class HelpSheetState
{
    public event Action? Changed;

    public string? OpenSlug { get; private set; }

    public bool ChoiceOpen { get; private set; }

    public bool IsOpen => ChoiceOpen || OpenSlug is not null;

    public void Open(string slug) => Show(slug, choice: false);

    /// <summary>Opens the choice, also from an article: that is «‹ Чим допомогти?».</summary>
    public void OpenChoice() => Show(slug: null, choice: true);

    public void Close() => Show(slug: null, choice: false);

    /// <summary>The articles were read again: what is open is drawn anew (#14058).</summary>
    public void Redraw() => Changed?.Invoke();

    private void Show(string? slug, bool choice)
    {
        if (OpenSlug == slug && ChoiceOpen == choice)
            return;
        OpenSlug = slug;
        ChoiceOpen = choice;
        Changed?.Invoke();
    }
}
