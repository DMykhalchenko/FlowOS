// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components;

// Shell-level signal that a mandatory ("hard") gate is active, so the nav-dock must lock until it is
// satisfied (page-canon §5). Scoped per circuit: the gate layout sets it; MainLayout consumes it to
// drive FlowDock.Locked.
public sealed class ShellGateState
{
    public bool HardGateActive { get; private set; }

    public event Action? Changed;

    public void SetHardGate(bool active)
    {
        if (active == HardGateActive)
            return;
        HardGateActive = active;
        Changed?.Invoke();
    }
}
