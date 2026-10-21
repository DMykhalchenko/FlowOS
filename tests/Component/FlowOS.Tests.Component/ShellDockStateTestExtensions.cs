// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components;

namespace FlowOS.Tests.Component;

internal static class ShellDockStateTestExtensions
{
    // The whole offer of a surface: the dock's keys with «Ще» replaced by the keys that sit behind it (DockKeyLimit.Cap). A test that asks «does the surface offer X» asks this; a test that asks
    // «what is on the dock» reads Current.Keys.
    public static IReadOnlyList<DockKey> AllKeys(this ShellDockState dock) =>
        [.. (dock.Current?.Keys ?? []).SelectMany(k => k.Overflow ?? [k])];
}
