// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Domain.Aggregates;

// What one person was told about classes matching their «Шукаю» requests, and when (D52-X63q, #12147 layer 15): the memory
// behind «one notice in 7 days» and «about the same class once». Platform-scoped, like the requests it answers.
public sealed class SeekMatchNotice : IPlatformOwned, IHasDomainEvents
{
    public const int MaxItems = 3;

    private readonly List<object> _domainEvents = [];
    private readonly List<SeekNoticeItem> _items = [];

    public SeekMatchNoticeId Id { get; private set; }
    public PlatformActorId StudentId { get; private set; }
    public PlatformActorId ActorId => StudentId;
    public DateTimeOffset NotifiedAtUtc { get; private set; }
    public IReadOnlyList<SeekNoticeItem> Items => _items.AsReadOnly();

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    private SeekMatchNotice() { }

    public static SeekMatchNotice Tell(PlatformActorId student, IReadOnlyList<SeekNoticeItem> items, DateTimeOffset now)
    {
        if (items.Count is 0 or > MaxItems || items.Select(i => i.Offer).Distinct().Count() != items.Count)
            throw new InvalidOperationException("relationships.seek_notice_items_invalid");

        var notice = new SeekMatchNotice { Id = SeekMatchNoticeId.New(), StudentId = student, NotifiedAtUtc = now };
        notice._items.AddRange(items);
        notice._domainEvents.Add(new SeekMatchFound(notice.Id, student, [.. items], now));
        return notice;
    }
}
