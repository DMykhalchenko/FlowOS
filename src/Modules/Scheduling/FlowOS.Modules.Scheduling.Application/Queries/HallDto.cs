// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Domain.Entities;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// #2530/#2534 — a space carries the practices it welcomes, so the create form can say when a class
// does not match it. It SAYS; it does not refuse (page-canon §6c C: "the system surfaces matches and
// mismatches; humans decide").
public sealed record HallDto(
    Guid Id, string Name, int Capacity, string? Equipment, string? PhotoUrl,
    IReadOnlyList<string> DisciplinesWelcomed)
{
    public static HallDto From(Hall h) =>
        new(h.Id.Value, h.Name, h.Capacity, h.Equipment, h.PhotoUrl, h.DisciplinesWelcomed);

    // "Declared nothing" is no opinion, never a prohibition (#2530).
    public bool Welcomes(string discipline) =>
        DisciplinesWelcomed.Count == 0
        || DisciplinesWelcomed.Any(d => string.Equals(d, discipline, StringComparison.OrdinalIgnoreCase));
}
