namespace FlowOS.Modules.Scheduling.Application.Queries;

// Shared feed-slot projection for role feeds (teacher own-schedule, host studio-schedule).
// Student feed keeps its own DTO (StudentFeedSlotDto) for source-compatibility.
public sealed record FeedSlotDto(
    Guid Id,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    Guid TenantId,
    string InstructorDisplayName,
    int CapacityTotal);
