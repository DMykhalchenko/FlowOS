// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Domain.Taxonomy;

// DEC-265 (D22-R1…R5) — the one place that decides which channels a matter goes to. Pure: reachability and the person's settings come in as
// facts, the plan comes out, so every class and every setting is a unit test.
public static class ChannelRouting
{
    // D22-R2 — a class that starts within this window is «Зараз». DEC-273 (D26-K12) makes it the person's own countdown threshold, so it is an argument.
    public static readonly TimeSpan DefaultNowWindow = TimeSpan.FromMinutes(15);

    // D22-R2 — a response deadline within this window is «Термін»; a later one is not yet a matter to interrupt for.
    public static readonly TimeSpan DeadlineWindow = TimeSpan.FromHours(24);

    // D22-R5 / D22-A3 — «Як пройшло?» is never pushed: trust is not begged for (DEC-245). Its prompt is a row in «Потребує дії» and the digest.
    public static readonly IReadOnlySet<string> NeverPushedTemplates = new HashSet<string>(StringComparer.Ordinal)
    {
        "attendance.class.closed",
    };

    public static bool IsNeverPushed(string templateKey) => NeverPushedTemplates.Contains(templateKey);

    // classStartsAt — the class the matter is about, when it has one; responseDeadline — when an answer is due, when it has one. A matter with
    // neither is information.
    public static UrgencyClass Classify(DateTimeOffset now, DateTimeOffset? classStartsAt, DateTimeOffset? responseDeadline, TimeSpan? nowWindow = null)
    {
        var window = nowWindow ?? DefaultNowWindow;

        if (classStartsAt is { } starts && starts > now - window && starts - now <= window)
            return UrgencyClass.Now;

        if (responseDeadline is { } due && due > now && due - now <= DeadlineWindow)
            return UrgencyClass.Deadline;

        return UrgencyClass.Info;
    }

    // external — the channels that can reach the person other than push, in the order the caller prefers (Telegram, Messenger, then Email, which
    // needs no binding). The result is `Always` (every channel is requested) and `FirstOf` (the first channel that accepts the request wins,
    // the rest are the fallback).
    public static ChannelPlan Plan(UrgencyClass urgency, string templateKey, bool hasPushDevice, IReadOnlyList<NotificationChannel> external)
    {
        // The reflection prompt is information whatever its timing says, and no push is built for it.
        if (IsNeverPushed(templateKey))
            urgency = UrgencyClass.Info;

        return urgency switch
        {
            UrgencyClass.Info => new ChannelPlan([NotificationChannel.InApp], []),
            UrgencyClass.Now => new ChannelPlan([NotificationChannel.InApp], Chain(hasPushDevice, external)),
            _ => new ChannelPlan([], Chain(hasPushDevice, external)),
        };
    }

    private static IReadOnlyList<NotificationChannel> Chain(bool hasPushDevice, IReadOnlyList<NotificationChannel> external)
    {
        var chain = new List<NotificationChannel>(external.Count + 1);
        if (hasPushDevice)
            chain.Add(NotificationChannel.WebPush);
        chain.AddRange(external.Where(c => c is not (NotificationChannel.WebPush or NotificationChannel.InApp)));
        return chain;
    }
}

public sealed record ChannelPlan(IReadOnlyList<NotificationChannel> Always, IReadOnlyList<NotificationChannel> FirstOf)
{
    // D22-R4 — when the push is first in line, the next channel is queued as a FALLBACK of it: it goes out only if the push was not delivered.
    public NotificationChannel? FallbackChannel =>
        FirstOf is [NotificationChannel.WebPush, var next, ..] ? next : null;
}
