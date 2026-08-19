// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components;

// Shell-level active facet (page-canon §1). Scoped per circuit; the top-bar switcher sets it and
// role-scoped surfaces may read it. Observable so the shell re-renders on change.
public sealed class ActiveFacetState
{
    public AppFacet? Active { get; private set; }

    public event Action? Changed;

    public void SetFacet(AppFacet facet)
    {
        if (Active == facet)
            return;
        Active = facet;
        Changed?.Invoke();
    }
}
