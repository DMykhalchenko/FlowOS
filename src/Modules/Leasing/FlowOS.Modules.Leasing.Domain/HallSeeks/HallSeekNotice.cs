// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Domain.Events;

namespace FlowOS.Modules.Leasing.Domain.HallSeeks;

// «Шукаю зал» (D52-X63b/X63u, #12320 layer 9): the memory that the teacher was told ONCE about a request. The unique index on the request is the guarantee — the
// «hall opened» handler, the «rental cancelled» handler and a redelivery can race, and the loser's insert fails. Platform-owned like the request it answers: it carries the
// teacher and no tenant. Nothing resets it, not even «Продовжити»: one per request means one per request.
public sealed class HallSeekNotice : IPlatformOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public HallSeekNoticeId Id { get; private set; }
    public HallSeekRequestId RequestId { get; private set; }
    public PlatformActorId TeacherActorId { get; private set; }
    public PlatformActorId ActorId => TeacherActorId;
    public Guid HallId { get; private set; }
    public HallSeekNoticeTrigger Trigger { get; private set; }
    public DateTimeOffset NotifiedAtUtc { get; private set; }

    // The end of the freed window the teacher was told about (WindowFreed); null for a hall that simply opened. Once it has passed the request is closed (D52-X63x (4)).
    public DateTimeOffset? WindowEndUtc { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    private HallSeekNotice() { }

    public static HallSeekNotice Tell(HallSeekRequest request, Guid hallId, HallSeekNoticeTrigger trigger, DateTimeOffset now, DateTimeOffset? windowEndUtc = null)
    {
        if (request.Status != HallSeekStatus.Open || request.ExpiresAtUtc <= now)
            throw new InvalidOperationException("hall_seek.not_open");

        var notice = new HallSeekNotice
        {
            Id = HallSeekNoticeId.New(),
            RequestId = request.Id,
            TeacherActorId = request.TeacherActorId,
            HallId = hallId,
            Trigger = trigger,
            NotifiedAtUtc = now,
            WindowEndUtc = windowEndUtc,
        };
        notice._domainEvents.Add(new HallSeekHallAvailable(notice.Id, request.Id, request.TeacherActorId, hallId, trigger, now));
        return notice;
    }
}
