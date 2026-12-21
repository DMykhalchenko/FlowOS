// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.People;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Practitioner;

public sealed record HostCalendarDay(
    DateOnly Date,
    IReadOnlyList<HostCalendarLane> Lanes,
    IReadOnlyList<HallView> AllHalls);

public sealed record HostCalendarLane(Guid? HallId, string? HallName, IReadOnlyList<HostCalendarSlot> Slots);

public sealed record HostCalendarSlot(
    Guid Id, string Title,
    DateTimeOffset StartUtc, DateTimeOffset EndUtc,
    int Capacity, string Status, Guid? HallId, string? InstructorName);

public sealed record HallView(Guid Id, string Name, int Capacity, string? Equipment, string? PhotoUrl);

public interface IHostCalendarClient
{
    Task<HostCalendarDay> GetCalendarAsync(Guid tenantId, DateOnly date, CancellationToken cancellationToken);
    Task<IReadOnlyList<HallView>> GetHallsAsync(Guid tenantId, CancellationToken cancellationToken);
    Task<Guid> CreateHallAsync(Guid tenantId, string name, int capacity, string? equipment, string? photoUrl, CancellationToken cancellationToken);
    Task UpdateHallAsync(Guid tenantId, Guid hallId, string name, int capacity, string? equipment, string? photoUrl, CancellationToken cancellationToken);
    Task DeleteHallAsync(Guid tenantId, Guid hallId, CancellationToken cancellationToken);
    Task<string> UploadHallPhotoAsync(Guid tenantId, string contentType, Stream stream, CancellationToken cancellationToken);
}
