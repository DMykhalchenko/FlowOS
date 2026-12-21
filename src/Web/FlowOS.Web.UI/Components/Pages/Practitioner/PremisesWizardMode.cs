// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Pages.Practitioner;

// #7359 — which path of the premises wizard the host runs: `Space` creates a new space (the five steps, «Новий простір»); `Hall` adds a hall to the space the
// person already has (the hall step, then step 5, «Додати зал»). See docs/ui/pages/practitioner/venues/spec.md → Premises wizard.
public enum PremisesWizardMode
{
    Space = 0,
    Hall = 1,
}
