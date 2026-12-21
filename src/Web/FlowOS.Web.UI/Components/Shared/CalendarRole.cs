// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// The calendar day-menu is role-specific (component-canon §5): a creator (teacher/host) gets a
// «Створити заняття» assist row as the last menu item; a consumer (student) gets «Знайти заняття».
public enum CalendarRole
{
    Consumer,
    Creator,
}
