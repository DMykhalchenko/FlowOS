// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Application.Queries;

// One stretch of a hall that is not free, to the minute: [StartUtc, EndUtc). Title is the name of the studio's own class, so a picker can say WHAT holds the hour; it is null for a rented
// stretch, which is somebody else's class or window and is not the studio's to name.
public sealed record HallBusyInterval(DateTimeOffset StartUtc, DateTimeOffset EndUtc, HallBusyKind Kind, string? Title);
