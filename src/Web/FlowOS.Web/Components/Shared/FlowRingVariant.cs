// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// Tags a FlowRing as the Стрічка feed ring or the settings category drum for consumers that need to
// distinguish them (e.g. CSS hooks, tests). Geometry — including cell width — is otherwise identical
// between the two (#2263): the settings switcher and the feed ring are one visual system.
public enum FlowRingVariant
{
    Feed,
    Settings,
}
