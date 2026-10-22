// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Scheduling;

public sealed record EventView(bool Visible, EventField Fields, EventAction Actions)
{
    public static readonly EventView Hidden = new(false, EventField.None, EventAction.None);

    public bool Shows(EventField field) => Visible && (Fields & field) == field;

    public bool Allows(EventAction action) => Visible && (Actions & action) == action;
}
