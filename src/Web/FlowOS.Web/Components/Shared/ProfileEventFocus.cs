// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

/// The subject a <see cref="ProfileEventRow"/> leads with (component-canon §6).
public enum ProfileEventFocus
{
    /// Circular avatar; the essence is the person (teacher name) — the default row law.
    Teacher,

    /// Squircle avatar (place, not person); the essence is the studio name — the owner-context
    /// inversion used by a teacher's own «Де викладала» list, where the person is constant.
    Studio
}
