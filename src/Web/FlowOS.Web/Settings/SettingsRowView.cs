// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Settings;

// One row as the list draws it: where it goes, whether it is the open one, whether a hard gate holds it shut. A row of a collection (D52-P9: «Галерея») also carries the first photos as a preview and how many there are.
public sealed record SettingsRowView(string Label, string Href, bool IsActive, bool IsLocked, IReadOnlyList<string>? PreviewRefs = null, int? Count = null);
