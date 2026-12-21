// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Settings;

// A group of the /settings list: its heading (Акаунт · Учень · Викладач · Простір · name) and its rows.
public sealed record SettingsGroupView(string Heading, IReadOnlyList<SettingsRowView> Rows);
