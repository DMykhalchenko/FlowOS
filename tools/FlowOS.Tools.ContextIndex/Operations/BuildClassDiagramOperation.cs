using System.Text;
using FlowOS.Tools.ContextIndex.Common;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace FlowOS.Tools.ContextIndex.Operations;

public sealed record BuildClassDiagramCommand(string SourcePath, string Title);

/// <summary>
/// Generates a Mermaid <c>classDiagram</c> for the C# types under a source path, using Roslyn syntax
/// parsing only (no compilation/semantic model) — fast, no build, no reference resolution. Intra-set
/// member types become association edges; base types become inheritance/realization edges; domain
/// events constructed in method bodies become "raises" edges.
/// </summary>
public sealed class BuildClassDiagramOperation
{
    public Result<string> Execute(BuildClassDiagramCommand command)
    {
        var root = command.SourcePath.Replace('/', Path.DirectorySeparatorChar);
        if (!Directory.Exists(root))
            return Result<string>.Failure($"Source path not found: {command.SourcePath}");

        var files = Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(f => !IsGenerated(f))
            .ToArray();
        if (files.Length == 0)
            return Result<string>.Failure($"No .cs files under: {command.SourcePath}");

        var types = new List<TypeModel>();
        foreach (var file in files)
        {
            var unit = CSharpSyntaxTree.ParseText(File.ReadAllText(file)).GetRoot();
            foreach (var decl in unit.DescendantNodes().OfType<BaseTypeDeclarationSyntax>())
            {
                var model = Parse(decl);
                if (model is not null)
                    types.Add(model);
            }
        }

        if (types.Count == 0)
            return Result<string>.Failure($"No types found under: {command.SourcePath}");

        return Result<string>.Success(Render(command.Title, types));
    }

    private static bool IsGenerated(string path)
    {
        var p = path.Replace('\\', '/');
        return p.Contains("/obj/") || p.Contains("/bin/") || p.EndsWith(".g.cs", StringComparison.Ordinal);
    }

    private static TypeModel? Parse(BaseTypeDeclarationSyntax decl)
    {
        var name = decl.Identifier.Text;
        if (name.EndsWith("AssemblyMarker", StringComparison.Ordinal))
            return null;
        var bases = decl.BaseList?.Types.Select(t => Simple(t.Type.ToString())).ToList() ?? [];

        if (decl is EnumDeclarationSyntax e)
            return new TypeModel(name, "enum", bases,
                Members: [], EnumValues: e.Members.Select(m => m.Identifier.Text).ToList(), Creates: []);

        if (decl is not TypeDeclarationSyntax type)
            return null;

        var kind = type switch
        {
            RecordDeclarationSyntax { ClassOrStructKeyword.ValueText: "struct" } => "record",
            RecordDeclarationSyntax => "record",
            InterfaceDeclarationSyntax => "interface",
            StructDeclarationSyntax => "struct",
            _ => "class",
        };

        var members = new List<MemberModel>();

        // Positional record parameters read as properties.
        if (type is RecordDeclarationSyntax { ParameterList: { } pl })
            foreach (var p in pl.Parameters)
                members.Add(new MemberModel(p.Identifier.Text, p.Type?.ToString() ?? "", IsProperty: true, IsPublic: true, IsStatic: false, Signature: null));

        foreach (var m in type.Members)
        {
            switch (m)
            {
                case PropertyDeclarationSyntax prop:
                    members.Add(new MemberModel(prop.Identifier.Text, prop.Type.ToString(), IsProperty: true,
                        IsPublic: prop.Modifiers.Any(x => x.IsKind(SyntaxKind.PublicKeyword)), IsStatic: false, Signature: null));
                    break;
                case MethodDeclarationSyntax method:
                    var ps = string.Join(", ", method.ParameterList.Parameters.Select(x => Mermaid(x.Type?.ToString() ?? "")));
                    members.Add(new MemberModel(method.Identifier.Text, Mermaid(method.ReturnType.ToString()), IsProperty: false,
                        IsPublic: method.Modifiers.Any(x => x.IsKind(SyntaxKind.PublicKeyword)),
                        IsStatic: method.Modifiers.Any(x => x.IsKind(SyntaxKind.StaticKeyword)), Signature: $"{method.Identifier.Text}({ps})"));
                    break;
            }
        }

        var creates = type.DescendantNodes().OfType<ObjectCreationExpressionSyntax>()
            .Select(o => Simple(o.Type.ToString()))
            .Where(n => n != name)
            .Distinct()
            .ToList();

        return new TypeModel(name, kind, bases, members, EnumValues: [], creates);
    }

    private static string Render(string title, List<TypeModel> types)
    {
        var names = types.Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
        var interfaces = types.Where(t => t.Kind == "interface").Select(t => t.Name).ToHashSet(StringComparer.Ordinal);

        var sb = new StringBuilder();
        sb.AppendLine($"%% {title} — generated by `flowos-context diagram`");
        sb.AppendLine("classDiagram");
        sb.AppendLine("    direction LR");
        sb.AppendLine();

        var edges = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var t in types.OrderBy(t => t.Name, StringComparer.Ordinal))
        {
            sb.AppendLine($"    class {t.Name} {{");
            if (t.Kind is "interface" or "enum" or "record" or "struct")
                sb.AppendLine($"        <<{(t.Kind == "enum" ? "enumeration" : t.Kind)}>>");

            foreach (var v in t.EnumValues)
                sb.AppendLine($"        {v}");

            foreach (var m in t.Members)
            {
                var vis = m.IsPublic ? "+" : "-";
                if (m.IsProperty)
                {
                    // In-set typed properties become association edges, not body fields.
                    if (names.Contains(Simple(m.Type)))
                        edges.Add($"    {t.Name} --> {Simple(m.Type)} : {m.Name}");
                    else
                        sb.AppendLine($"        {vis}{Mermaid(m.Type)} {m.Name}");
                }
                else
                {
                    sb.AppendLine($"        {vis}{m.Signature} {m.Type}{(m.IsStatic ? "$" : "")}");
                }
            }
            sb.AppendLine("    }");
            sb.AppendLine();

            foreach (var b in t.Bases.Where(names.Contains).Concat(t.Bases.Where(b => !names.Contains(b) && IsInterfaceName(b))).Distinct())
            {
                if (interfaces.Contains(b) || (!names.Contains(b) && IsInterfaceName(b)))
                    edges.Add($"    {b} <|.. {t.Name}");
                else
                    edges.Add($"    {b} <|-- {t.Name}");
            }

            foreach (var c in t.Creates.Where(names.Contains))
                edges.Add($"    {t.Name} ..> {c} : raises");
        }

        foreach (var edge in edges)
            sb.AppendLine(edge);

        return sb.ToString().TrimEnd() + "\n";
    }

    private static bool IsInterfaceName(string n) => n.Length >= 2 && n[0] == 'I' && char.IsUpper(n[1]);

    // Last name segment, generics stripped — for set membership / edge endpoints.
    private static string Simple(string type)
    {
        var t = type.TrimEnd('?');
        var lt = t.IndexOf('<');
        if (lt >= 0) t = t[..lt];
        var dot = t.LastIndexOf('.');
        return (dot >= 0 ? t[(dot + 1)..] : t).Trim();
    }

    // Display form: namespaces stripped, generics as Mermaid ~T~, nullable dropped.
    private static string Mermaid(string type)
    {
        var t = type.Trim().TrimEnd('?').Replace('<', '~').Replace('>', '~');
        var parts = t.Split('~');
        for (var i = 0; i < parts.Length; i++)
        {
            var dot = parts[i].LastIndexOf('.');
            if (dot >= 0) parts[i] = parts[i][(dot + 1)..];
        }
        return string.Join("~", parts);
    }

    private sealed record TypeModel(
        string Name, string Kind, List<string> Bases, List<MemberModel> Members, List<string> EnumValues, List<string> Creates);

    private sealed record MemberModel(string Name, string Type, bool IsProperty, bool IsPublic, bool IsStatic, string? Signature);
}
