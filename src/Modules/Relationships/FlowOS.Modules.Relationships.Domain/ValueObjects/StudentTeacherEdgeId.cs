namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

public readonly record struct StudentTeacherEdgeId(Guid Value)
{
    public static StudentTeacherEdgeId New() => new(Guid.NewGuid());
    public static StudentTeacherEdgeId From(Guid value) => new(value);
    public override string ToString() => Value.ToString();
}
