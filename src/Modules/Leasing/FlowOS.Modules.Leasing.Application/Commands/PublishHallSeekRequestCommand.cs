// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HallSeeks;

namespace FlowOS.Modules.Leasing.Application.Commands;

// A teacher's hall request (D52-X63b, #12320). `TeacherActorId` must be derived by the caller from the session, never taken from a form field:
// the request belongs to that person and the handler trusts it.
public sealed record PublishHallSeekRequestCommand(
    PlatformActorId TeacherActorId,
    HallSeekWhen When,
    HallSeekPlace Place,
    HallSeekDuration Duration,
    HallSeekArrangement Arrangement,
    long? MaxHourPriceKopecks,
    int People,
    IReadOnlyList<string> Needs,
    string? Discipline);

public sealed class PublishHallSeekRequestHandler
{
    private readonly IHallSeekRepository _requests;
    private readonly TimeProvider _clock;

    public PublishHallSeekRequestHandler(IHallSeekRepository requests, TimeProvider clock)
    {
        _requests = requests;
        _clock = clock;
    }

    public async Task<HallSeekRequestId> HandleAsync(PublishHallSeekRequestCommand command, CancellationToken cancellationToken)
    {
        // One active request per teacher: a new one opens with the old fields (the sheet's job), after the old one is withdrawn — never beside it.
        if (await _requests.FindOpenAsync(command.TeacherActorId, cancellationToken).ConfigureAwait(false) is not null)
            throw new InvalidOperationException("hall_seek.already_open");

        var request = HallSeekRequest.Publish(
            command.TeacherActorId, command.When, command.Place, command.Duration, command.Arrangement,
            command.MaxHourPriceKopecks, command.People, command.Needs, command.Discipline, _clock.GetUtcNow());

        await _requests.AddAsync(request, cancellationToken).ConfigureAwait(false);
        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return request.Id;
    }
}
