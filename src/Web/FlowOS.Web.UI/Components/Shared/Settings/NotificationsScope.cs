// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared.Settings;

// Which role's notifications a NotificationsSettingsBody lists (#7117). A consequence of the role the category
// lives under, never a control the reader sets: Account carries the learner's, Teacher the teacher's, Space the
// host's own notifications about the space they run.
public enum NotificationsScope
{
    Account,
    Teacher,
    Space,
}
