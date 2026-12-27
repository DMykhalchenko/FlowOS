// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Settings;

// A group of the /settings list: its heading (Акаунт · Учень · Викладач · Простір · name) and its rows.
// A group of a place's list is a CARD (#13632, boards SettingsPlaceSpace / SettingsPlaceTeach): an icon and a second line per row.
public sealed record SettingsGroupView(string Heading, IReadOnlyList<SettingsRowView> Rows, bool IsCard = false);
