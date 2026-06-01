namespace FlowOS.Modules.Scheduling.Domain.ValueObjects;

public readonly record struct TimeRange(DateTimeOffset StartUtc, DateTimeOffset EndUtc)
{
    public bool IsValid() => EndUtc > StartUtc;
}
