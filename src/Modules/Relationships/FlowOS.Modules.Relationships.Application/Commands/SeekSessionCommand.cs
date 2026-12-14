// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Commands;

// «Шукаю» (D52-X63, #12147 layer 2b): one request shape, to one teacher or, with no PractitionerId, to «Усім викладачам».
public sealed record SeekSessionCommand(
    PlatformActorId StudentId,
    PlatformActorId? PractitionerId,
    SeekWhen When,
    SessionFormat Format,
    string? Note,
    TenantId? StudioHint,
    string? Discipline = null,
    SeekPlace? Place = null,
    SeekLevel? Level = null);

// The rules that span several requests (D52-X63e (2)) live here because no single request can see them: a duplicate is merged
// into the request it repeats, and a student holds at most SessionInterestRequest.MaxLivePerStudent live requests.
public sealed class SeekSessionHandler
{
    private readonly ISessionInterestRequestRepository _requests;
    private readonly IEdgeRepository _edges;
    private readonly IPractitionerExistenceProbe _practitioners;
    private readonly IDisciplineTaxonomyReader _taxonomy;
    private readonly ICityReference _cities;
    private readonly TimeProvider _clock;

    public SeekSessionHandler(
        ISessionInterestRequestRepository requests,
        IEdgeRepository edges,
        IPractitionerExistenceProbe practitioners,
        IDisciplineTaxonomyReader taxonomy,
        ICityReference cities,
        TimeProvider clock)
    {
        _requests = requests;
        _edges = edges;
        _practitioners = practitioners;
        _taxonomy = taxonomy;
        _cities = cities;
        _clock = clock;
    }

    public async Task<SessionInterestRequestId> HandleAsync(SeekSessionCommand command, CancellationToken cancellationToken)
    {
        if (command.PractitionerId is { } practitioner)
            await EnsureReachableAsync(command.StudentId, practitioner, cancellationToken).ConfigureAwait(false);

        var discipline = CanonicalDiscipline(command.Discipline);
        EnsureKnownPlace(command.Place);
        var now = _clock.GetUtcNow();

        var open = await _requests.GetOpenOfStudentAsync(command.StudentId, cancellationToken).ConfigureAwait(false);
        var duplicate = open.FirstOrDefault(r =>
            r.Duplicates(command.PractitionerId, command.StudioHint, discipline, command.Format, command.Place, command.When, now));
        if (duplicate is not null)
        {
            duplicate.MergeDuplicate(command.When, now, command.Note);
            await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return duplicate.Id;
        }

        // The limit counts what «Мої запити» lists (#12891): a dated request from a teacher's sheet is not a «Шукаю» request, has its own cap per teacher below, and is not in that list.
        var live = open.Where(r => !r.IsDue(now)).ToList();
        if (live.Count(r => r.Window is null) >= SessionInterestRequest.MaxLivePerStudent)
            throw new InvalidOperationException(DomainErrorCodes.Relationships.SeekRequestLimit);

        // INV-REL-010 still holds for an addressed request: three unanswered ones to the same teacher is already a lot to ask.
        if (command.PractitionerId is { } addressee
            && live.Count(r => r.PractitionerId == addressee) >= RequestSessionInterestHandler.MaxOpenRequestsPerPractitioner)
            throw new InvalidOperationException(DomainErrorCodes.Relationships.TooManyOpenRequests);

        var request = SessionInterestRequest.Seek(
            command.StudentId, command.PractitionerId, command.When, command.Format, command.Note, command.StudioHint, now,
            discipline, command.Place, command.Level);

        await _requests.AddAsync(request, cancellationToken).ConfigureAwait(false);
        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return request.Id;
    }

    // The same refusal as the addressed sheet (#6232): a blocked student must not tell a block from "not a practitioner".
    private async Task EnsureReachableAsync(PlatformActorId student, PlatformActorId practitioner, CancellationToken cancellationToken)
    {
        var isPractitioner = await _practitioners.IsPractitionerAsync(practitioner, cancellationToken).ConfigureAwait(false);
        var block = isPractitioner
            ? await _edges.FindFollowBlockAsync(practitioner, student, cancellationToken).ConfigureAwait(false)
            : null;
        if (!isPractitioner || block is not null)
            throw new InvalidOperationException(DomainErrorCodes.Relationships.InterestRequestUnavailable);
    }

    private void EnsureKnownPlace(SeekPlace? place)
    {
        if (place is not { } p || string.IsNullOrWhiteSpace(p.CitySlug))
            return; // no place, or a blank city the aggregate refuses with its own code

        if (!_cities.TryGetBySlug(p.CitySlug, out var city))
            throw new InvalidOperationException(DomainErrorCodes.Relationships.SeekCityUnknown);
        if (p.DistrictSlug is not null && !city.TryGetDistrict(p.DistrictSlug, out _))
            throw new InvalidOperationException(DomainErrorCodes.Relationships.SeekDistrictNotInCity);
    }

    // The catalogue's own spelling of the key (D52-X29), as RequestSessionInterestHandler stores it: «Попит» groups by it.
    private string? CanonicalDiscipline(string? requested)
    {
        if (string.IsNullOrWhiteSpace(requested))
            return null;

        var key = requested.Trim();
        var entry = _taxonomy.GetAll().FirstOrDefault(e => string.Equals(e.Name, key, StringComparison.OrdinalIgnoreCase));
        return entry?.Name ?? throw new InvalidOperationException(DomainErrorCodes.Relationships.InterestDisciplineUnknown);
    }
}
