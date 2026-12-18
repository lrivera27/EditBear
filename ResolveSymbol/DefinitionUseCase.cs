using EditBear.Refactor;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace EditBear.ResolveSymbol;

internal class DefinitionUseCase
{
    public SymbolLookup Execute(string file, int line, int column, List<string> references, string? projectPath)
    {
        if (projectPath != null)
        {
            return AcrossReference(file, line, column, projectPath);
        }

        var load = RefactorProject.Load(".", references);
        if (load.Project is not { } project)
        {
            return new SymbolLookup { Error = load.Error };
        }

        if (project.Incomplete.Length > 0)
        {
            return new SymbolLookup { Error = $"Search incomplete. {project.Incomplete}" };
        }

        var tree = project.Find(file);
        if (tree == null)
        {
            return new SymbolLookup { Error = $"'{file}' is outside the scan. Run definition from the C# source root." };
        }

        return Resolve(project.Snapshot, tree, file, line, column);
    }

    private static SymbolLookup AcrossReference(string file, int line, int column, string projectPath)
    {
        var load = DirectReferenceProject.Load(projectPath);
        if (load.Compilation is not { } compilation)
        {
            return new SymbolLookup { Error = load.Error };
        }

        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var path = Path.GetFullPath(file);
        var tree = compilation.SyntaxTrees.FirstOrDefault(source => source.FilePath.Equals(path, comparison));
        if (tree == null)
        {
            return new SymbolLookup { Error = "Choose a C# file included in the calling project." };
        }

        var snapshot = new CompilationSnapshot(compilation);
        var lookup = Resolve(snapshot, tree, file, line, column);
        if (lookup.Resolution is { } resolved && (resolved.Target.Locations is not [{ SourceTree: { } sourceTree }]
            || compilation.ContainsSyntaxTree(sourceTree)))
        {
            return new SymbolLookup { Error = "Choose one unambiguous definition in the referenced project." };
        }

        return lookup;
    }

    private static SymbolLookup Resolve(
        CompilationSnapshot snapshot,
        SyntaxTree tree,
        string file,
        int line,
        int column)
    {
        var lines = tree.GetText().Lines;
        if (line > lines.Count || column > lines[line - 1].Span.Length)
        {
            return new SymbolLookup { Error = $"Position {line}:{column} is outside '{file}'. Use 1-based line and column." };
        }

        var position = lines[line - 1].Start + column - 1;
        var token = tree.GetRoot().FindToken(position);
        // FindToken also returns a neighboring token when the cursor falls in trivia
        if (!token.Span.Contains(position) || token.Parent is not TypeSyntax name
            || name is not (SimpleNameSyntax or PredefinedTypeSyntax))
        {
            return new SymbolLookup { Error = "Point to a C# method or type identifier at a use site." };
        }

        var model = snapshot.GetSemanticModel(tree);
        var info = model.GetSymbolInfo(name);
        if (info.CandidateReason == CandidateReason.LateBound || IsDynamicCall(model, name))
        {
            return new SymbolLookup { Error = $"'{name}' is bound at runtime. Choose a statically bound call." };
        }

        if (info.Symbol is not (IMethodSymbol or INamedTypeSymbol) || info.Symbol is IErrorTypeSymbol)
        {
            return new SymbolLookup { Error = $"Cannot resolve '{name}' to one method or type. Check the call or supply --reference Library.dll." };
        }

        var target = MemberFamily.Definition(info.Symbol);
        var resolution = new SymbolResolution(snapshot, target);
        return new SymbolLookup { Matches = [resolution] };
    }

    private static bool IsDynamicCall(SemanticModel model, TypeSyntax name)
    {
        // A dynamic argument can leave a single visible candidate without a static binding
        ExpressionSyntax expression = name.Parent switch
        {
            MemberAccessExpressionSyntax access when access.Name == name => access,
            MemberBindingExpressionSyntax binding => binding,
            _ => name,
        };
        return expression.Parent is InvocationExpressionSyntax call
            && model.GetOperation(call) is IDynamicInvocationOperation;
    }
}
