// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components;

// Visual weight of a morphed contextual-dock key (#2004): Primary = the lit take key, Danger = rose,
// Default = quiet. Destructive (D52-K1, #9394) = rose like Danger but a key that only OPENS something (a confirmation step, a sheet): it is not the old
// «the same key turns into Confirm» shape, so DockDangerKeyRatchetGuardTests does not count it.
public enum DockKeyKind { Default, Primary, Danger, Destructive }
