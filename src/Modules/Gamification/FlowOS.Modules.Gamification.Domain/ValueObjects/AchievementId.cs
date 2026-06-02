namespace FlowOS.Modules.Gamification.Domain.ValueObjects;

public readonly record struct AchievementId(Guid Value)
{
    public static AchievementId New() => new(Guid.NewGuid());
}
