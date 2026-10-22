// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Settings;

// One row as the list draws it: where it goes, whether it is the open one, whether a hard gate holds it shut.
public sealed record SettingsRowView(string Label, string Href, bool IsActive, bool IsLocked);
