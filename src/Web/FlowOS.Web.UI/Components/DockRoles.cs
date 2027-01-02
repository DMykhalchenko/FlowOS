// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components;

// The names a dock key can carry in DockKey.Role (D41-F6a, #7752). They are looked up by js/confirm-step.js through
// the data-dock-role attribute, which is what lets the focus find a key after the dock has been rebuilt.
public static class DockRoles
{
    // «Назад» of a confirmation step.
    public const string Back = "back";

    // The exit key of a detail that was opened by a drill-in (DockKey.Exit, component-canon §6b): «Назад» to the list. On a phone the list is hidden behind the
    // detail, so the key is the way back; from 768 px the list stands beside the panel and the panel's bar does not draw it (#9340; boards TabletSplit, DeskActual).
    public const string Exit = "exit";

    // «Назад» / «Скасувати» of a surface that draws its own back link at the top of the page (a wizard, D52-K1 #9394): it stays in the context's key list — the surface's own logic and tests address it there —
    // but it is not a key of the row, so neither the dock nor the foot of a panel draws it, and it is not counted against DockContext.MaxKeys.
    public const string PageBack = "page-back";

    // The destructive key of a confirmation step.
    public const string Confirm = "confirm";

    // The key of the previous dock that OPENED the step. The page marks it; when the step is left by «Назад» or Esc the
    // focus goes back to it.
    public const string ConfirmOpener = "confirm-opener";

    // #13924 (boards MyPlanLevels, DeskMyPlanLevels) — «Готово» of a sheet that closes it: a key on the phone; from 768 px the panel's ✕ does the same, so the foot does not draw it (FlowPanelActions).
    public const string Done = "done";

    // #14115 — the keys of the story picture. A phone opens the share sheet only inside the press, so story-card.js hears the key itself and the circuit collects the answer.
    public const string StorySave = "story-save";
    public const string StoryShare = "story-share";
}
