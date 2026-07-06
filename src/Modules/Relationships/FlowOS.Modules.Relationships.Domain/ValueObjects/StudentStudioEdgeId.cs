namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

public readonly record struct StudentStudioEdgeId(Guid Value)
{
    public static StudentStudioEdgeId New() => new(Guid.NewGuid());
    public static StudentStudioEdgeId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}
