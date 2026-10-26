// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components;

namespace FlowOS.Tests.Component;

internal static class ShellDockStateTestExtensions
{
    // The surface's dock keys, in order. A test that asks «does the surface offer X» asks this: nothing hides behind «Ще» any more (#8251), so what is on the dock is the whole offer.
    public static IReadOnlyList<DockKey> AllKeys(this ShellDockState dock) =>
        [.. dock.Current?.Keys ?? []];
}
