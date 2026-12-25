using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Movement;

public class TypeRewrite(
    MovementProject origin,
    MovementProject destination,
    string oldName,
    string newName,
    string className,
    MovementCompiler compiler)
{
    private readonly Dictionary<string, List<string>> bindings = new(StringComparer.OrdinalIgnoreCase);

    public string? Update(MovementGraph graph, SyntaxTree source, string target, MovementPlan plan)
    {
        var moved = new List<SyntaxTree>();
        foreach (var project in graph.Projects)
        {
            var needsDestination = false;
            var needsOrigin = false;
            var compilation = project.Compilation ?? throw new IOException("Missing project compilation.");
            foreach (var tree in project.Trees.Values.ToList())
            {
                var model = compilation.GetSemanticModel(tree);
                var moving = tree == source;
                var path = moving ? target : tree.FilePath;
                bindings[path] = Bindings(model, true);
                var result = Rewrite(model, moving);
                if (result.Error != null)
                {
                    return result.Error;
                }

                var text = tree.GetText().WithChanges(result.Changes);
                var replacement = CSharpSyntaxTree.ParseText(text, path: path);
                if (moving)
                {
                    moved.Add(replacement);
                    plan.Create(tree.FilePath, target, text.ToString());
                    AddDependencies(graph, result);
                    continue;
                }

                needsDestination |= result.UsesTarget;
                needsOrigin |= result.Dependencies.Contains(origin.Name);
                project.Trees[path] = replacement;
                plan.Replace(path, tree.ToString(), text.ToString());
            }

            if (needsDestination)
            {
                project.Add(destination);
            }

            if (needsDestination && !needsOrigin)
            {
                project.Remove(origin);
            }
        }

        origin.Trees.Remove(source.FilePath);
        destination.Trees.Add(target, moved.Single());
        foreach (var project in graph.Projects.Where(item => item.Changed))
        {
            var updated = project.Render();
            plan.Replace(project.FileName, project.Original, updated);
        }

        return null;
    }

    private void AddDependencies(MovementGraph graph, TypeChanges result)
    {
        foreach (var project in graph.Projects.Where(item => result.Dependencies.Contains(item.Name)))
        {
            destination.Add(project);
        }
    }

    private TypeChanges Rewrite(SemanticModel model, bool moving)
    {
        var result = new TypeChanges();
        var tree = model.SyntaxTree;
        var root = tree.GetCompilationUnitRoot();
        if (moving)
        {
            var space = root.Members.OfType<BaseNamespaceDeclarationSyntax>().Single();
            Replace(space.Name, newName, result);
        }

        foreach (var name in root.DescendantNodes(descendIntoTrivia: true).OfType<SimpleNameSyntax>())
        {
            var symbol = model.GetSymbolInfo(name).Symbol;
            if (symbol is INamespaceSymbol or null)
            {
                continue;
            }

            var type = symbol as INamedTypeSymbol ?? symbol.ContainingType;
            if (type == null)
            {
                continue;
            }

            if (!IsMoved(type))
            {
                result.Dependencies.Add(type.ContainingAssembly.Name);
                result.NeedsLegacy |= type.ContainingNamespace.ToDisplayString() == oldName;
                continue;
            }

            result.UsesTarget = true;
            if (name.Identifier.ValueText != className || symbol is not (INamedTypeSymbol or IMethodSymbol { MethodKind: MethodKind.Constructor }))
            {
                continue;
            }

            var prefix = name.Parent switch
            {
                QualifiedNameSyntax qualified when qualified.Right == name => (SyntaxNode)qualified.Left,
                MemberAccessExpressionSyntax access when access.Name == name => access.Expression,
                QualifiedCrefSyntax cref => cref.Container,
                NameMemberCrefSyntax { Parent: QualifiedCrefSyntax link } => link.Container,
                _ => null
            };
            if (prefix == null)
            {
                result.NeedsImport = true;
                continue;
            }

            var qualifier = prefix.ToString().StartsWith("global::", StringComparison.Ordinal) ? "global::" : "";
            Replace(prefix, qualifier + newName, result);
        }

        var imports = root.DescendantNodes().OfType<UsingDirectiveSyntax>().Where(item => item.Alias == null).ToList();
        var legacy = imports.FirstOrDefault(item => item.Name?.ToString() == oldName);
        var hasNew = imports.Any(item => item.Name?.ToString() == newName);
        var newline = compiler.Newline(tree.ToString());
        if (result.UsesTarget && legacy?.Name != null && !result.NeedsLegacy && !hasNew)
        {
            Replace(legacy.Name, newName, result);
            hasNew = true;
        }

        if (moving && result.NeedsLegacy && legacy == null)
        {
            result.Changes.Add(new TextChange(new TextSpan(0, 0), $"using {oldName};{newline}"));
        }

        if (!moving && result.NeedsImport && !hasNew)
        {
            result.Changes.Add(new TextChange(new TextSpan(0, 0), $"using {newName};{newline}"));
        }

        return result;
    }

    private void Replace(SyntaxNode node, string text, TypeChanges result)
    {
        var span = node.Span;
        if (node.ToString().Contains('/'))
        {
            result.Error = "Cannot replace a qualifier containing a comment.";
            return;
        }

        result.Changes.Add(new TextChange(span, text));
    }

    private bool IsMoved(INamedTypeSymbol type)
    {
        return type.Name == className && type.ContainingAssembly.Name == origin.Name
            && type.ContainingNamespace.ToDisplayString() == oldName;
    }

    public string? Verify(MovementGraph graph)
    {
        foreach (var project in graph.Projects)
        {
            var compilation = project.Compilation ?? throw new IOException("Missing compilation.");
            foreach (var tree in project.Trees.Values)
            {
                var model = compilation.GetSemanticModel(tree);
                var current = Bindings(model, false);
                if (!current.SequenceEqual(bindings[tree.FilePath]))
                {
                    return $"Unexpected binding in '{tree.FilePath}'.";
                }
            }
        }

        return null;
    }

    private List<string> Bindings(SemanticModel model, bool before)
    {
        var names = new List<string>();
        var root = model.SyntaxTree.GetRoot();
        foreach (var name in root.DescendantNodes().OfType<SimpleNameSyntax>())
        {
            var symbol = model.GetSymbolInfo(name).Symbol;
            if (symbol == null || symbol is INamespaceSymbol)
            {
                continue;
            }

            var text = symbol.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);
            var expected = before ? text.Replace($"{oldName}.{className}", $"{newName}.{className}", StringComparison.Ordinal) : text;
            names.Add(expected);
        }

        return names;
    }
}

