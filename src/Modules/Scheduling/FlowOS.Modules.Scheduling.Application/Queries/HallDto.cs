using FlowOS.Modules.Scheduling.Domain.Entities;

namespace FlowOS.Modules.Scheduling.Application.Queries;

public sealed record HallDto(Guid Id, string Name, int Capacity, string? Equipment, string? PhotoUrl)
{
    public static HallDto From(Hall h) => new(h.Id.Value, h.Name, h.Capacity, h.Equipment, h.PhotoUrl);
}
