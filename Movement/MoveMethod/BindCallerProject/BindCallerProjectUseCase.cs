using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Movement;

public class BindCallerProjectUseCase(MovementSources sources, MovementCompiler compiler)
    : IUseCase<SelectMethodsResult, BindCallerProjectResult>
{
    public Result<BindCallerProjectResult> Execute(SelectMethodsResult selection)
    {
        // Only a static method can move with its callers
        var method = selection.Methods.Single();

        if (!method.Modifiers.Any(SyntaxKind.StaticKeyword))
            return new Result<BindCallerProjectResult>.Failure("Choose a static method.");

        // Reuse the selected trees in the project compilation
        var project = Compile(method.SyntaxTree, selection.Destination.SyntaxTree);

        if (project is not Result<CSharpCompilation>.Success { Value: var compilation })
            return project.PropagateFailure<BindCallerProjectResult>();

        // Resolve the exact overload before examining any references
        var model = compilation.GetSemanticModel(method.SyntaxTree);
        var selected = model.GetDeclaredSymbol(method);

        if (selected == null)
            return new Result<BindCallerProjectResult>.Failure("Cannot bind method.");

        // Collect imports and reject dependencies that cannot move
        var dependencies = Dependencies(method, model, selected);

        if (dependencies is not Result<HashSet<string>>.Success { Value: var imports })
            return dependencies.PropagateFailure<BindCallerProjectResult>();

        var result = new BindCallerProjectResult { Compilation = compilation, Method = selected, Imports = imports };

        return new Result<BindCallerProjectResult>.Success(result);
    }

    private Result<CSharpCompilation> Compile(SyntaxTree source, SyntaxTree target)
    {
        try
        {
            var root = Environment.CurrentDirectory;
            var trees = sources
                .Scan(root)
                .ToDictionary(path => path, sources.Read, SourcePaths.Comparer);

            if (!trees.ContainsKey(source.FilePath) || !trees.ContainsKey(target.FilePath))
                return new Result<CSharpCompilation>.Failure("Choose one project containing both classes.");

            var multipleProjects = Directory
                .EnumerateFiles(root, "*.csproj")
                .Skip(1)
                .Any();

            if (multipleProjects)
                return new Result<CSharpCompilation>.Failure("Choose one project containing both classes.");

            trees[source.FilePath] = source;
            trees[target.FilePath] = target;
            var compilation = compiler.Compile("Movement", trees.Values, []);
            var failure = compilation.FirstError();

            return Result<CSharpCompilation>.FromValidation(compilation, failure);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or System.Security.SecurityException or BadImageFormatException)
        {
            return new Result<CSharpCompilation>.Failure(exception.Message);
        }
    }

    private Result<HashSet<string>> Dependencies(MethodDeclarationSyntax method, SemanticModel model, IMethodSymbol selected)
    {
        var imports = new HashSet<string>();
        var names = method
            .DescendantNodes()
            .OfType<SimpleNameSyntax>();

        foreach (var name in names)
        {
            var symbol = model.GetSymbolInfo(name).Symbol;

            if (symbol is null or ILocalSymbol or IParameterSymbol or ITypeParameterSymbol)
                continue;

            var owned = SymbolEqualityComparer.Default.Equals(selected.ContainingType, symbol.ContainingType);

            if (owned && symbol.DeclaredAccessibility == Accessibility.Private)
                return new Result<HashSet<string>>.Failure("Cannot move a private dependency.");

            if (owned && !symbol.IsStatic)
                return new Result<HashSet<string>>.Failure("Cannot move an instance dependency.");

            if (IsQualified(name) || name.IsVar)
                continue;

            if (symbol is not INamedTypeSymbol type || type.ContainingNamespace.IsGlobalNamespace)
                continue;

            var space = type.ContainingNamespace.ToDisplayString();
            imports.Add(space);
        }

        return new Result<HashSet<string>>.Success(imports);
    }

    private bool IsQualified(SimpleNameSyntax name)
    {
        return name.Parent switch
        {
            QualifiedNameSyntax qualified => qualified.Right == name,
            MemberAccessExpressionSyntax access => access.Name == name,
            _ => false
        };
    }
}
