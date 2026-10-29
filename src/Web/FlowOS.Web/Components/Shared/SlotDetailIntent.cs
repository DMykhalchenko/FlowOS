// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// What the host's slot sheet does on opening when a swipe key of «Розклад» opened it (D15-W4, boards Swipe, #8762): the action of the dock key of the same name, under that key's gate.
public enum SlotDetailIntent
{
    None,
    Publish,
    Resume,
}
