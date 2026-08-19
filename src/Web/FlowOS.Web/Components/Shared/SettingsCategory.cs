// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// A category cell on the settings drum (page-canon §47-56): identity + label, whether it is already
// filled (✓) and whether it is locked behind the active hard gate.
//
// Section is the OWNER-BOUNDARY group the category belongs to (#2908): personal settings are
// PLATFORM-scoped (about you-the-human, cross-tenant) and studio settings are TENANT-scoped (about the
// studio-as-tenant, ADR-0009). When a host's ring carries both, they are grouped under «Ваш акаунт» /
// «Студія: {name}» with a hairline divider so the owner boundary stays legible even though the entry and
// visual surface are merged. Null = ungrouped (a single-owner ring needs no divider).
public sealed record SettingsCategory(string Id, string Label, bool Filled = false, bool Locked = false, string? Section = null);
