// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Components;

// A single morphed contextual-dock key (#2004). Icon is a FlowIcon name.
public sealed record DockKey(
    string Label,
    string IconName,
    Func<Task> OnClick,
    DockKeyKind Kind = DockKeyKind.Default,
    bool Enabled = true)
{
    // #2491 — the detail-sheet family's exit key (component-canon §6b): every member is entered via a
    // drill-in (FlowMasterDetail from a feed row), so leaving it is BACK navigation, not a dismissal to
    // close. One shared definition instead of four copy-pasted `(Localizer["Detail.Close"], "close", ...)`
    // literals — and an icon a destructive dock key (EventDetail's Cancel) can never collide with again.
    internal static DockKey Exit(IStringLocalizer<PublicResource> localizer, Func<Task> onClick) =>
        new(localizer["Detail.Back"].Value, "back-arrow", onClick);
}
