// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Localization;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Components;

// A single morphed contextual-dock key (#2004). Icon is a FlowIcon name.
public sealed record DockKey(
    string Label,
    string IconName,
    // #5650 — an EventCallback, NOT a Func<Task>. Same reasoning as DockContext.OnSave (#5226):
    // FlowDock invokes this from its OWN click handler (HandleKey), so Blazor's automatic
    // post-event re-render targets FlowDock, not the body that supplied the delegate — the two
    // are separate subtrees. With a Func<Task>, a body whose handler set page-local state (e.g. an
    // inline error message or a success panel) never got re-rendered — the write happened, the
    // state was correctly set, and the result was invisible until an unrelated re-render reached
    // it (FlowCreatePanel/checkout, reproduced live up to 6s later). EventCallback closes that by
    // construction — invoking it re-renders its RECEIVER regardless of who calls InvokeAsync — so
    // a body cannot forget. Build one with EventCallback.Factory.Create(this, Handler).
    EventCallback OnClick,
    DockKeyKind Kind = DockKeyKind.Default,
    bool Enabled = true,
    // #5122 — a native tooltip, and it exists for exactly one shape: a key that is PERMANENTLY disabled.
    // A dead key with no explanation is worse than no key, and the pages that used to draw their own dock
    // carried that explanation in a `title` the dock had nowhere to put. Not for transient disabling —
    // a key greyed out mid-request explains itself by relabelling.
    string? Title = null,
    // D41-F6a (#7752) — a name the shell and js/confirm-step.js can find the key by: the focus goes to the key
    // that opened a confirmation step when the step is left. Not a style and not an id; see DockRoles.
    string? Role = null,
    // D52-K1 (#9494) — the word a key DRAWS under its circle when the full Label does not fit a key (76 px, one verb: «Запропонувати» for the aria-label «Запропонувати співпрацю»).
    // null = the Label itself. The accessible name is always the full Label.
    string? VisibleLabel = null,
    // #9483 (boards StudentCardMore, DeskStudentCardMore) — a key that holds rows opens them in a menu over itself instead of acting: the key is pressed (aria-expanded) while it is open,
    // a press of a row closes the menu and runs the row. A key with a Menu has no action of its own; OnClick is not called for it.
    IReadOnlyList<DockMenuItem>? Menu = null,
    // D52-X13 (#10560, board AlarmManualOn) — the label under a main key drawn in the take green instead of the shared grey: «Відбій» of a manual alarm. Every other key keeps the
    // owner ruling of 04.11 (a label under every key, in the ink of the row; only a danger key recolours it).
    // #13701 (board ReflectDoneNext) — on a Default key it draws the glyph in the same green too: the quiet «Готово» beside an offer.
    bool TakeLabel = false,
    // #12415 (boards RefundUnconfirmedTerminalNoAmount and its desk one) — a lone key that stays in the first cell instead of the middle one (D52-K20): its neighbour is absent
    // in this state only, and the key keeps its place from the state that has both (D52-K19).
    bool KeepsFirstCell = false,
    // #14115 (board EventStory) — what stands in the circle when it is not a glyph of the icon set: «Аа» in the face of the text, the background that is on. IconName is then not drawn.
    RenderFragment? Glyph = null)
{
    // #2491 — the detail-sheet family's exit key (component-canon §6b): every member is entered via a
    // drill-in (FlowMasterDetail from a feed row), so leaving it is BACK navigation, not a dismissal to
    // close. One shared definition instead of four copy-pasted `(Localizer["Detail.Close"], "close", ...)`
    // literals — and an icon a destructive dock key (EventDetail's Cancel) can never collide with again.
    internal static DockKey Exit(IStringLocalizer<PublicResource> localizer, EventCallback onClick) =>
        new(localizer["Detail.Back"].Value, "back-arrow", onClick, Role: DockRoles.Exit);
}
