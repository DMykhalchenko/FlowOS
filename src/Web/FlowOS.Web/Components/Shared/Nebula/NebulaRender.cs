// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared.Nebula;

// #4016 — the whole procedural output of one FlowAvatar nebula: everything the Random walk produces and
// nothing else. It is immutable and shared by every component instance that hits the same cache key, so
// no caller may mutate it — hence the record + IReadOnlyList rather than the List<> the builder fills.
public sealed record NebulaRender(IReadOnlyList<NebulaFilament> Filaments, IReadOnlyList<NebulaHaze> Haze);
