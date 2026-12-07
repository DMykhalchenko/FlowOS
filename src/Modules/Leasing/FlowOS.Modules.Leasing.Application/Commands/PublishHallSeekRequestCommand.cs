// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Catalogue;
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
    private readonly ICityReference _cities;
    private readonly ICatalogueReader _catalogue;

    public PublishHallSeekRequestHandler(IHallSeekRepository requests, TimeProvider clock, ICityReference cities, ICatalogueReader catalogue)
    {
        _requests = requests;
        _clock = clock;
        _cities = cities;
        _catalogue = catalogue;
    }

    public async Task<HallSeekRequestId> HandleAsync(PublishHallSeekRequestCommand command, CancellationToken cancellationToken)
    {
        EnsureKnownCatalogueValues(command);
        var now = _clock.GetUtcNow();

        // One active request per teacher: a new one opens with the old fields (the sheet's job), after the old one is withdrawn — never beside it.
        // A request past its expiry that the sweep has not reached yet is expired here, so it does not hold the teacher for up to a sweep tick.
        if (await _requests.FindOpenAsync(command.TeacherActorId, cancellationToken).ConfigureAwait(false) is { } open)
        {
            if (!open.IsDue(now))
                throw new InvalidOperationException(DomainErrorCodes.HallSeek.AlreadyOpen);

            // Losing the race to the sweep or to the teacher's own withdrawal leaves the request closed either way.
            open.Expire(now);
            await _requests.TrySaveConcurrentlyAsync(open, cancellationToken).ConfigureAwait(false);
        }

        var request = HallSeekRequest.Publish(
            command.TeacherActorId, command.When, command.Place, command.Duration, command.Arrangement,
            command.MaxHourPriceKopecks, command.People, command.Needs, command.Discipline, now);

        await _requests.AddAsync(request, cancellationToken).ConfigureAwait(false);
        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return request.Id;
    }

    // Whether a slug or a key exists is a question about the catalogues, so the command asks them; the aggregate keeps only the shape.
    private void EnsureKnownCatalogueValues(PublishHallSeekRequestCommand command)
    {
        if (string.IsNullOrWhiteSpace(command.Place.CitySlug))
            return; // a blank city the aggregate refuses with its own code

        if (!_cities.TryGetBySlug(command.Place.CitySlug.Trim(), out var city))
            throw new InvalidOperationException(DomainErrorCodes.Relationships.SeekCityUnknown);
        if (command.Place.DistrictSlug is not null && !city.TryGetDistrict(command.Place.DistrictSlug, out _))
            throw new InvalidOperationException(DomainErrorCodes.Relationships.SeekDistrictNotInCity);
        if (command.Needs.Any(need => !_catalogue.TryGet(CatalogueKind.Amenity, need.Trim(), out _)))
            throw new InvalidOperationException(DomainErrorCodes.HallSeek.NeedsInvalid);
        if (command.Discipline is { } discipline && !string.IsNullOrWhiteSpace(discipline) && !_catalogue.TryGet(CatalogueKind.Discipline, discipline.Trim(), out _))
            throw new InvalidOperationException(DomainErrorCodes.HallSeek.DisciplineInvalid);
    }
}
