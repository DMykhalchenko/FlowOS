// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Pages.Public;

/// <summary>A facet of the space's schedule filter: «Викладач», «Дисципліна» or «Кімната», its values («Усі» first) and the chosen one.</summary>
public sealed record ClassFilterFacet(string Id, string Label, IReadOnlyList<ClassFilterOption> Options, string? SelectedKey)
{
    public ClassFilterOption Selected => Options.First(o => o.Key == SelectedKey);
}
