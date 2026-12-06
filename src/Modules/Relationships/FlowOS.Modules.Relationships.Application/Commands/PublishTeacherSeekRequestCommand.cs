// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Commands;

// «Шукаємо викладача» (D52-X63c, #12156): a host publishes it in the space's name. Whether the host may do so is the caller's question
// (the Web layer reads the role); this handler holds the rules that span requests.
public sealed record PublishTeacherSeekRequestCommand(
    TenantId TenantId,
    PlatformActorId PublishedBy,
    string Discipline,
    SeekWhen When,
    SessionFormat Format,
    TeacherSeekArrangement Arrangement,
    int? DemandCount);

public sealed class PublishTeacherSeekRequestHandler
{
    private readonly ISpaceAuthority _authority;
    private readonly ITeacherSeekRepository _requests;
    private readonly IDisciplineTaxonomyReader _taxonomy;
    private readonly TimeProvider _clock;

    public PublishTeacherSeekRequestHandler(ISpaceAuthority authority, ITeacherSeekRepository requests, IDisciplineTaxonomyReader taxonomy, TimeProvider clock)
    {
        _authority = authority;
        _requests = requests;
        _taxonomy = taxonomy;
        _clock = clock;
    }

    public async Task<TeacherSeekRequestId> HandleAsync(PublishTeacherSeekRequestCommand command, CancellationToken cancellationToken)
    {
        await TeacherSeekAuthority.EnsureAsync(_authority, command.PublishedBy, command.TenantId, cancellationToken).ConfigureAwait(false);

        var key = command.Discipline?.Trim();
        var entry = _taxonomy.GetAll().FirstOrDefault(e => string.Equals(e.Name, key, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException(DomainErrorCodes.Relationships.InterestDisciplineUnknown);

        var now = _clock.GetUtcNow();

        // One active request per (space, discipline): an Open one past its expiry is as good as gone, and the sweep is about to close it.
        var open = await _requests.FindOpenAsync(command.TenantId, entry.Name, cancellationToken).ConfigureAwait(false);
        if (open is not null && !open.IsDue(now))
            throw new InvalidOperationException(DomainErrorCodes.Relationships.TeacherSeekAlreadyOpen);
        if (open is not null)
        {
            open.Expire(now);
            await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        var request = TeacherSeekRequest.Publish(
            command.TenantId, command.PublishedBy, entry.Name, command.When, command.Format, command.Arrangement, command.DemandCount, now);

        await _requests.AddAsync(request, cancellationToken).ConfigureAwait(false);
        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return request.Id;
    }
}
