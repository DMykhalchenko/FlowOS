// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// #7317 (D13-W3, D13-W4) — which of the wizard's three states the shell is in; it decides the header and the dock set.
public enum WizardMode
{
    /// <summary>A new thing, step by step: «крок N з M», the progress and «Чернетка» on every step.</summary>
    Create,

    /// <summary>Editing opens here: the thing's own title, one «Змінити» per step; no progress and no «Чернетка».</summary>
    EditOverview,

    /// <summary>One step opened from the overview by «Змінити»: «Назад · Зберегти».</summary>
    EditStep,
}
