// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Notifications;

// #7673 / R6 — a message about a confidential class that goes to anyone but the leader names no class, no place and no person: the Subject, the push title and the lock screen are read on a shared device, and the sender line
// «{Простір} через FlowOS» must not pair a space with the class. The detail is behind the sign-in, so the target route and the time stay. Every template resolves a missing parameter to its static text (EmailTemplateResolver), so
// removing a key is the neutral message, never a broken one. The fact is read through ClassConfidentiality, the one function (R4); a handler never reads the slot's switch alone.
internal static class ConfidentialClassNotice
{
    private static readonly string[] NamingKeys = ["ClassName", "Where", "Name", "Changes", "Leader", "PreviousLeader"];

    public static bool Applies(ScheduleSlot? slot)
        => slot is not null && ClassConfidentiality.IsConfidential(disciplineDefault: false, audienceDefault: false, leaderSwitch: slot.Confidential);

    public static T Neutralise<T>(ScheduleSlot? slot, T parameters) where T : IDictionary<string, string>
    {
        if (!Applies(slot))
            return parameters;

        foreach (var key in NamingKeys)
            parameters.Remove(key);

        return parameters;
    }
}
