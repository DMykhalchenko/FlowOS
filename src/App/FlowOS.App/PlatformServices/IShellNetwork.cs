// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.App.PlatformServices;

// What the phone says about its network. «Gone» is only the phone's own plain «none»: a network that leads nowhere is not claimed to be known (D29-K8).
public interface IShellNetwork
{
    bool IsGone { get; }

    event Action? Changed;
}
