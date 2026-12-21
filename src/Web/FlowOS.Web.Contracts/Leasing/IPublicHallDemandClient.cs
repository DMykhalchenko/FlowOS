// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using FlowOS.Modules.Practitioner.Application.Hiding;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Leasing;

// One open hall request as the public «Шукають зал» shows it (D52-X63b, #12320 layer 8, boards HallDemandPublic and DeskHallDemandPublic): when, how long, where, the ceiling, the
// people, what matters and the discipline — never who sent it. The request id and the teacher are not carried: a card names nobody and links to nothing about a person.
public sealed record PublicHallDemandCard(
    string CitySlug,
    string? DistrictSlug,
    HallSeekWhen When,
    HallSeekDuration Duration,
    long? MaxHourPriceKopecks,
    int People,
    IReadOnlyList<string> Needs,
    string? Discipline);

public interface IPublicHallDemandClient
{
    // The open requests of teachers whose profile is not hidden, newest first; none while Release.Leasing.SeekHall is off.
    Task<IReadOnlyList<PublicHallDemandCard>> GetAsync(CancellationToken cancellationToken);
}
