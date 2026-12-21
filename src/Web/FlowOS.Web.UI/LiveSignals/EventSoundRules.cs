// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.Taxonomy;

namespace FlowOS.Web.LiveSignals;

// D52-X32 — «no sound when the person is already on the screen of that event». A signal carries no data (ADR-0026), so what the screen can know is the ROUTE, and only where the route names the event's own screen:
// a message — the open conversation (the signal's id IS the conversation's); a received payment — the payments list, which draws the row as it arrives. «Запис» and «Увага» are about a class, and the signal does not
// say which, so no route is «its screen»: they sound everywhere (quiet hours and the 10-second gap still apply).
internal static class EventSoundRules
{
    private const string ConversationPrefix = "/me/messages/c/";

    public static bool IsOnTheScreenOfTheEvent(EventSound sound, string path, string query, Guid? conversationId)
    {
        var route = path.TrimEnd('/');
        return sound switch
        {
            EventSound.Message => conversationId is { } id && string.Equals(route, ConversationPrefix + id.ToString("D"), StringComparison.OrdinalIgnoreCase),
            EventSound.Payment => string.Equals(route, "/me/feed", StringComparison.OrdinalIgnoreCase)
                && query.TrimStart('?').Split('&').Contains("group=payments", StringComparer.OrdinalIgnoreCase),
            _ => false,
        };
    }

    public static string ClientName(EventSound sound) => sound switch
    {
        EventSound.Payment => "payment",
        EventSound.Message => "message",
        EventSound.Booking => "booking",
        _ => "attention",
    };
}
