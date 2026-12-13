// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Localization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Relationships;

// «Мої запити» (MySeekRequests, MySeekRequestSheet; D52-X63, X63a; #12147): the student's own «Шукаю» requests, «Подовжити на 30 днів»
// and «Скасувати запит». Every call reads and writes as the given student only; the handlers refuse anyone else's request.
public interface IMySeekRequestsClient
{
    Task<IReadOnlyList<MySeekRequestRow>> GetAsync(PlatformActorId student, CancellationToken cancellationToken);

    Task RenewAsync(PlatformActorId student, Guid requestId, CancellationToken cancellationToken);

    Task WithdrawAsync(PlatformActorId student, Guid requestId, CancellationToken cancellationToken);
}

// ADR-0014: a fresh DI child scope per call, so two calls on one circuit never share its DbContext.
internal sealed class MySeekRequestsClient : IMySeekRequestsClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IDisciplineTaxonomyReader _taxonomy;
    private readonly ICityReference _cities;
    private readonly TimeProvider _clock;

    public MySeekRequestsClient(IServiceScopeFactory scopeFactory, IDisciplineTaxonomyReader taxonomy, ICityReference cities, TimeProvider clock)
    {
        _scopeFactory = scopeFactory;
        _taxonomy = taxonomy;
        _cities = cities;
        _clock = clock;
    }

    public async Task<IReadOnlyList<MySeekRequestRow>> GetAsync(PlatformActorId student, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var requests = await sp.GetRequiredService<GetStudentSeekRequestsHandler>()
            .HandleAsync(new GetStudentSeekRequestsQuery(student), cancellationToken).ConfigureAwait(false);

        var now = _clock.GetUtcNow();
        var listed = requests.Select(r => (Request: r, Where: MySeekRequestRows.Classify(r, now))).Where(x => x.Where is not null).ToList();
        if (listed.Count == 0)
            return [];

        // One read for every teacher named; sequential reads after it, as the scope shares one DbContext (#2953).
        var teacherIds = listed.Select(x => x.Request.PractitionerId).OfType<PlatformActorId>().Distinct().ToList();
        var teachers = teacherIds.Count == 0
            ? new Dictionary<PlatformActorId, string>()
            : (await sp.GetRequiredService<IPractitionerProfileRepository>().GetByActorIdsAsync(teacherIds, cancellationToken).ConfigureAwait(false))
                .ToDictionary(p => p.ActorId, p => p.DisplayName);

        var tenants = sp.GetRequiredService<ITenantRepository>();
        var spaces = new Dictionary<Guid, string?>();
        var catalogue = _taxonomy.GetAll();
        var rows = new List<MySeekRequestRow>(listed.Count);
        foreach (var (request, where) in listed)
        {
            string? space = null;
            if (request.StudioHintId is { } hint && !spaces.TryGetValue(hint, out space))
                spaces[hint] = space = (await tenants.FindAsync(new TenantId(hint), cancellationToken).ConfigureAwait(false))?.Name;

            rows.Add(new MySeekRequestRow(
                request.Id.Value,
                request.Discipline is { } d ? DisciplineDisplayName.Resolve(d, catalogue) : null,
                request.Format,
                request.WhenDays,
                request.WhenParts,
                request.WhenTime,
                request.Format == SessionFormat.Online ? null : space ?? PlaceName(request.Place),
                request.Level,
                request.PractitionerId is { } t ? MySeekRequestRows.ShortName(teachers.GetValueOrDefault(t)) : null,
                where!.Value.State,
                request.ExpiresAtUtc,
                where.Value.EndedAtUtc,
                request.AcknowledgedAtUtc is not null,
                request.PractitionerId is null && request.StudioHintId is not null ? space : null));
        }

        return rows;
    }

    public async Task RenewAsync(PlatformActorId student, Guid requestId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<RenewSessionInterestHandler>()
            .HandleAsync(new RenewSessionInterestCommand(student, new SessionInterestRequestId(requestId)), cancellationToken).ConfigureAwait(false);
    }

    public async Task WithdrawAsync(PlatformActorId student, Guid requestId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<WithdrawSessionInterestHandler>()
            .HandleAsync(new WithdrawSessionInterestCommand(student, new SessionInterestRequestId(requestId)), cancellationToken).ConfigureAwait(false);
    }

    // «Поділ» (MySeekRequests): the district when there is one, else the city; a slug the catalogue no longer has names no place.
    private string? PlaceName(SeekPlace? place)
    {
        if (place is not { } p || !_cities.TryGetBySlug(p.CitySlug, out var city))
            return null;
        return city.TryGetDistrict(p.DistrictSlug, out var district) ? district.NameUk : city.NameUk;
    }
}
