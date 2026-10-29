// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// Which step the class sheet opens into when it is opened by a swipe key (D15-W5, boards SwipeStudent, #8762). The key is only an accelerator (W1): the step is the one the sheet's own
// dock key opens, with the same gates — a key whose action the sheet would not offer opens the sheet plainly.
public enum EventDetailIntent
{
    None,
    Pay,
    Cancel,
}
