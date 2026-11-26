// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Application.Queries;

// What holds a stretch of a hall (D47-P3, #10828 layer 3d-2). Ordinals are not persisted; the order is the priority when two things cover the same moment: the studio's own class
// wins over a rented window, the same rule as HallHourKind.
public enum HallBusyKind
{
    OwnSchedule = 1,
    Rented = 2,
}
