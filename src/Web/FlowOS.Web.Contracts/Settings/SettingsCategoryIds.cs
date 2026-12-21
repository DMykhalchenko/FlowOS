// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Settings;

// The ids of the settings categories that a contract type has to link to; the tree itself (SettingsTree, in the component library) takes its ids from here, so a link and its category cannot drift.
public static class SettingsCategoryIds
{
    public const string Profile = "profile";
    public const string Security = "security";
    public const string Disciplines = "disciplines";
}
