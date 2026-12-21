// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components;

// Shell-level signal that a mandatory ("hard") gate is active, so the nav-dock must lock until it is
// satisfied (page-canon §5). Scoped per circuit: the gate layout sets it; MainLayout consumes it to
// drive FlowDock.Locked.
public sealed class ShellGateState
{
    public bool HardGateActive { get; private set; }

    /// <summary>Which settings category satisfies the active gate, so the surface holding a person does
    /// not have to re-derive it. Null means the caller did not say — see the remarks.</summary>
    /// <remarks>
    /// #5137 — there are TWO hard gates now (the account key, then disciplines), and they are satisfied
    /// on different categories. A bare boolean is enough to lock the nav-dock, which is all this class
    /// was originally for, and NOT enough to pick a destination: a page reading only
    /// <see cref="HardGateActive"/> would send a person held for an unconfirmed phone to «Дисципліни»,
    /// where nothing they can do releases them.
    ///
    /// Null keeps every pre-existing caller correct without touching it: the disciplines gate says
    /// nothing and its pages already default to their own category. Only a gate that is NOT the one a
    /// surface assumes has to speak up.
    /// </remarks>
    public string? HardGateCategory { get; private set; }

    public event Action? Changed;

    public void SetHardGate(bool active, string? category = null)
    {
        if (active == HardGateActive && category == HardGateCategory)
            return;
        HardGateActive = active;
        HardGateCategory = active ? category : null;
        Changed?.Invoke();
    }
}
