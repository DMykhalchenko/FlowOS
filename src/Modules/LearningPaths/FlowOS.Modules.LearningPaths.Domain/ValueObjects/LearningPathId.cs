namespace FlowOS.Modules.LearningPaths.Domain.ValueObjects;

public readonly record struct LearningPathId(Guid Value)
{
    public static LearningPathId New() => new(Guid.NewGuid());
    public override string ToString() => Value.ToString();
}
