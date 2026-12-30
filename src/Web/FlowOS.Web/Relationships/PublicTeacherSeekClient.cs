// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Web.Relationships;

// One open request of a space as the public page «Простори шукають викладачів» shows it (#12156 layer 6, boards SpaceSeekPublic): the space by name and place, the discipline, the format, when, how they would work. Never who published it,
// never a count — a request names the space, which is a public entity, and nothing about a person.
internal sealed record PublicTeacherSeekCard(
    Guid RequestId, string SpaceName, string? Area, string? CitySlug, string Discipline, SessionFormat Format, SeekWhen When, TeacherSeekArrangement Arrangement, DateTimeOffset PublishedAtUtc,
    string? LogoRef = null);

internal interface IPublicTeacherSeekClient
{
    // The open requests of the spaces that may be shown (active, not withheld), newest first; none while the flag is off.
    Task<IReadOnlyList<PublicTeacherSeekCard>> GetAsync(CancellationToken cancellationToken);
}

// ADR-0014: one child scope per read — the page and the middleware read it beside other components of the circuit.
internal sealed class PublicTeacherSeekClient(IServiceScopeFactory scopeFactory, TimeProvider clock) : IPublicTeacherSeekClient
{
    public async Task<IReadOnlyList<PublicTeacherSeekCard>> GetAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        if (!sp.GetRequiredService<IReleaseFlagGate>().IsEnabled(ReleaseFlags.RelationshipsSeekTeacher))
            return [];

        var open = await sp.GetRequiredService<ITeacherSeekRepository>().GetOpenAtAsync(clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        var reach = sp.GetRequiredService<TeacherSeekReach>();
        var cards = new List<PublicTeacherSeekCard>(open.Count);
        foreach (var request in open.OrderByDescending(r => r.PublishedAtUtc))
        {
            if (await reach.SpaceAsync(request.TenantId, cancellationToken).ConfigureAwait(false) is not { } space)
                continue;

            cards.Add(new PublicTeacherSeekCard(
                request.Id.Value, space.Name, space.Area, space.CitySlug, request.Discipline, request.Format,
                new SeekWhen(request.WhenDays, request.WhenParts, null), request.Arrangement, request.PublishedAtUtc, space.LogoRef));
        }

        return cards;
    }
}
