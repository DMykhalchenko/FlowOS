// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components;

// D52-K5b: the last menu a circuit loaded, kept so the sheet opens with its groups already there and refreshes quietly. Scoped per circuit (one person), so it holds nothing across people. The sheet owns the shape; this
// only keeps it between opens.
public sealed class LauncherMenuCache
{
    public object? Snapshot { get; set; }

    // #13537 (D52-N21): the place the person picked in the menu's row stays picked after the sheet closes; a page that belongs to a place still opens that place.
    public Shared.MenuPlaceKind? PickedPlace { get; set; }
}
