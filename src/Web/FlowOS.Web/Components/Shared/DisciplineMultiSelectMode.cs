// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// component-canon §2 — Discipline multiselect (FlowOS#4104).
public enum DisciplineMultiSelectMode
{
    /// <summary>Collapsed Select-shaped trigger that opens a panel — settings/gate surfaces.</summary>
    Dropdown,

    /// <summary>Panel content renders directly, no trigger/collapse — onboarding step 3.</summary>
    Inline,

    /// <summary>Panel content renders directly like <see cref="Inline"/>, but the disciplines are a
    /// wrapping cloud of toggle tags rather than checkbox rows — teacher/student settings (#7150).</summary>
    Cloud
}
