// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Domain.Aggregates;

// A person's quiet-hours setting (#2861) — one per actor, tenant-agnostic (the window follows the person
// across every studio, like PlatformNotificationPreference). Keyed by ActorId directly: there is exactly one
// window per person, so a surrogate id would only add a uniqueness index. The window itself lives as a
// QuietHoursWindow value object; the aggregate stores its parts and rebuilds it, validated on every write.
public sealed class PlatformQuietHours : IPlatformOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public PlatformActorId ActorId { get; private set; }
    public bool IsEnabled { get; private set; }
    public TimeOnly Start { get; private set; }
    public TimeOnly End { get; private set; }
    public string TimeZoneId { get; private set; } = "UTC";

    // DEC-267 — the kinds this person lets through the window; None by default.
    public QuietHoursPassThrough PassThrough { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();
    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core.
    private PlatformQuietHours() { }

    private PlatformQuietHours(PlatformActorId actorId, bool isEnabled, QuietHoursWindow window)
    {
        ActorId = actorId;
        IsEnabled = isEnabled;
        Start = window.Start;
        End = window.End;
        TimeZoneId = window.TimeZoneId;
    }

    public static PlatformQuietHours Create(
        PlatformActorId actorId, bool isEnabled, TimeOnly start, TimeOnly end, string timeZoneId)
    {
        // Always a valid, non-empty window — even when disabled — so the stored values are meaningful the
        // moment it is re-enabled (validation lives in QuietHoursWindow.Create).
        var window = QuietHoursWindow.Create(start, end, timeZoneId);
        var quietHours = new PlatformQuietHours(actorId, isEnabled, window);
        quietHours.AddDomainEvent(new PlatformQuietHoursUpdated(actorId, isEnabled, start, end, timeZoneId));
        return quietHours;
    }

    public void Set(bool isEnabled, TimeOnly start, TimeOnly end, string timeZoneId)
    {
        var window = QuietHoursWindow.Create(start, end, timeZoneId);
        IsEnabled = isEnabled;
        Start = window.Start;
        End = window.End;
        TimeZoneId = window.TimeZoneId;
        AddDomainEvent(new PlatformQuietHoursUpdated(ActorId, isEnabled, start, end, timeZoneId));
    }

    public void SetPassThrough(QuietHoursPassThrough passThrough)
    {
        if ((passThrough & ~QuietHoursPassThrough.All) != 0)
            throw new InvalidOperationException("notification.quiet_hours_unknown_pass_through");
        if (passThrough == PassThrough)
            return;
        PassThrough = passThrough;
        AddDomainEvent(new PlatformQuietHoursUpdated(ActorId, IsEnabled, Start, End, TimeZoneId));
    }

    // The window to evaluate for deferral — null when quiet hours are off, so QuietHoursPolicy never defers.
    public QuietHoursWindow? ActiveWindow => IsEnabled ? QuietHoursWindow.Create(Start, End, TimeZoneId) : null;

    private void AddDomainEvent(object domainEvent) => _domainEvents.Add(domainEvent);
}
