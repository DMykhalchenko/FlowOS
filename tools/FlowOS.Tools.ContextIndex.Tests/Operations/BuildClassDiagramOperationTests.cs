using FlowOS.Tools.ContextIndex.Operations;

namespace FlowOS.Tools.ContextIndex.Tests.Operations;

public sealed class BuildClassDiagramOperationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

    public BuildClassDiagramOperationTests() => Directory.CreateDirectory(_root);

    [Fact]
    public void Execute_EmitsMermaidClassDiagram_WithRelationships()
    {
        Write("domain.cs", """
            public interface IOwned { System.Guid TenantId { get; } }
            public enum Status { Draft, Open }
            public readonly record struct ThingId(System.Guid Value);
            public sealed record ThingCreated(ThingId Id, int Count);
            public sealed class Thing : IOwned
            {
                public ThingId Id { get; private set; }
                public System.Guid TenantId { get; private set; }
                public Status Status { get; private set; }
                public static Thing Create()
                {
                    var t = new Thing();
                    var _ = new ThingCreated(t.Id, 1);
                    return t;
                }
            }
            """);

        var result = new BuildClassDiagramOperation().Execute(new BuildClassDiagramCommand(_root, "Sample"));

        Assert.True(result.IsSuccess, string.Join("; ", result.Errors));
        var d = result.Value!;

        Assert.Contains("classDiagram", d);
        Assert.Contains("class Thing {", d);
        Assert.Contains("<<enumeration>>", d);
        Assert.Contains("Draft", d);
        Assert.Contains("IOwned <|.. Thing", d);          // interface realization
        Assert.Contains("Thing --> ThingId : Id", d);     // in-set association, not a body field
        Assert.Contains("Thing --> Status : Status", d);
        Assert.Contains("Thing ..> ThingCreated : raises", d); // domain event constructed in a method
        Assert.Contains("+Create() Thing$", d);            // static classifier
        Assert.DoesNotContain("AssemblyMarker", d);
    }

    [Fact]
    public void Execute_Fails_WhenPathMissing()
    {
        var result = new BuildClassDiagramOperation().Execute(
            new BuildClassDiagramCommand(Path.Combine(_root, "nope"), "X"));

        Assert.True(result.IsFailure);
    }

    private void Write(string name, string content) => File.WriteAllText(Path.Combine(_root, name), content);

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }
}
