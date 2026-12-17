// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Platform;

/// <summary>
/// When each teacher's own classes were created and held, by the teacher's actor id (#11814). Read from the domain events in the outbox, which is never purged: a slot keeps no creation time, and a held class
/// is the moment its attendance was sealed. A class a teacher leads in a studio's name is the studio's, not the teacher's, and is not here.
/// </summary>
public sealed record TeacherClassActivity(
    IReadOnlyDictionary<Guid, IReadOnlyList<DateTimeOffset>> CreatedByActor,
    IReadOnlyDictionary<Guid, IReadOnlyList<DateTimeOffset>> HeldByActor)
{
    public static readonly string CreatedEventType = typeof(ScheduleCreated).FullName!;

    public static readonly string HeldEventType = typeof(OccurrenceSealed).FullName!;

    /// <summary>Builds the two maps from outbox rows of the two event types. A row whose payload cannot be read is skipped; it is one class, and the count is an aggregate.</summary>
    public static TeacherClassActivity From(IEnumerable<(string EventType, string Payload, DateTimeOffset OccurredAtUtc)> rows)
    {
        var created = new Dictionary<Guid, List<DateTimeOffset>>();
        var ownerOfSlot = new Dictionary<Guid, Guid>();
        var sealedSlots = new List<(Guid Slot, DateTimeOffset At)>();

        foreach (var (eventType, payload, occurredAt) in rows)
        {
            try
            {
                using var doc = JsonDocument.Parse(payload);
                var root = doc.RootElement;
                var slot = root.GetProperty(eventType == CreatedEventType ? nameof(ScheduleCreated.SlotId) : nameof(OccurrenceSealed.SlotId)).GetProperty("Value").GetGuid();

                if (eventType == CreatedEventType)
                {
                    var owner = root.GetProperty(nameof(ScheduleCreated.Owner));
                    if (owner.GetProperty(nameof(SlotOwner.Kind)).GetInt32() != (int)SlotOwnerKind.Practitioner)
                        continue;

                    var actor = owner.GetProperty(nameof(SlotOwner.Id)).GetGuid();
                    ownerOfSlot[slot] = actor;
                    if (!created.TryGetValue(actor, out var list))
                        created[actor] = list = [];
                    list.Add(occurredAt);
                }
                else
                {
                    sealedSlots.Add((slot, occurredAt));
                }
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
            {
                continue;
            }
        }

        var held = new Dictionary<Guid, List<DateTimeOffset>>();
        foreach (var (slot, at) in sealedSlots)
        {
            if (!ownerOfSlot.TryGetValue(slot, out var actor))
                continue;
            if (!held.TryGetValue(actor, out var list))
                held[actor] = list = [];
            list.Add(at);
        }

        return new TeacherClassActivity(
            created.ToDictionary(p => p.Key, p => (IReadOnlyList<DateTimeOffset>)p.Value),
            held.ToDictionary(p => p.Key, p => (IReadOnlyList<DateTimeOffset>)p.Value));
    }
}
