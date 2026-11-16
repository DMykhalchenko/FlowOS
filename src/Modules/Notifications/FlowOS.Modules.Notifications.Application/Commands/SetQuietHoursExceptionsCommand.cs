// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Taxonomy;

namespace FlowOS.Modules.Notifications.Application.Commands;

public sealed record SetQuietHoursExceptionsCommand(
    PlatformActorId ActorId, QuietHoursPassThrough PassThrough, string TimeZoneId);

// DEC-267 — «Пропускати в тихі години»: the kinds a person lets through their window. A person who never set a
// window gets a DISABLED row (their stated choice is "no quiet hours of my own"), and the platform floor then no
// longer applies to them — so the first save of an exception on a person with no row keeps the window as the
// default night span, enabled, which is what the person sees on the screen.
public sealed class SetQuietHoursExceptionsHandler
{
    private readonly IQuietHoursRepository _repository;

    public SetQuietHoursExceptionsHandler(IQuietHoursRepository repository) => _repository = repository;

    public async Task<QuietHoursDto> HandleAsync(
        SetQuietHoursExceptionsCommand command, CancellationToken cancellationToken)
    {
        var existing = await _repository.FindAsync(command.ActorId, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            var seed = QuietHoursDto.Disabled(command.TimeZoneId);
            existing = PlatformQuietHours.Create(command.ActorId, true, seed.Start, seed.End, seed.TimeZoneId);
            await _repository.AddAsync(existing, cancellationToken).ConfigureAwait(false);
        }

        existing.SetPassThrough(command.PassThrough);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return QuietHoursDto.From(existing);
    }
}
