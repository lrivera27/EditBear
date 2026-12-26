using Microsoft.CodeAnalysis;

namespace EditBear.Refactoring;

public class ResolveDependencyUseCase : IUseCase<ResolveDependencyRequest, ResolveDependencyResult>
{
    private const string Invalid = "Invalid dependency parameters.";

    public Result<ResolveDependencyResult> Execute(ResolveDependencyRequest request)
    {
        // Check the requested type against the original project declarations
        var candidates = request.Project.Owners(request.Type);

        // Reserve the new source beside the first target
        if (request.Create)
            return NewDependency(request, candidates);

        // Qualify an existing class or retain the supplied forwarding type
        return ExistingDependency(request, candidates);
    }

    private Result<ResolveDependencyResult> NewDependency(
        ResolveDependencyRequest request,
        List<INamedTypeSymbol> candidates)
    {
        var project = request.Project;
        var type = request.Type;

        if (candidates.Count > 0 || !project.Identifier(type))
            return new Result<ResolveDependencyResult>.Failure(Invalid);

        var first = request.Targets.First();
        var source = first.Value.SyntaxTree.FilePath;
        var directory = Path.GetDirectoryName(source) ?? project.Root;
        var path = Path.Combine(directory, type + ".cs");
        var ns = first.Key.ContainingNamespace;
        var newline = project.Newline(first.Value);
        var header = ns.IsGlobalNamespace ? "" : $"namespace {ns};{newline}{newline}";
        var text = $"{header}public class {type}{newline}{{{newline}}}{newline}";
        var created = project.CreateFile(path, text, source);

        if (created is not Result<Writing.SourceChange>.Success { Value: var file })
            return created.PropagateFailure<ResolveDependencyResult>();

        var result = new ResolveDependencyResult
        {
            Targets = request.Targets,
            Type = ns.IsGlobalNamespace ? $"global::{type}" : $"global::{ns}.{type}",
            Name = CamelCase(type),
            Created = file
        };

        return new Result<ResolveDependencyResult>.Success(result);
    }

    private Result<ResolveDependencyResult> ExistingDependency(
        ResolveDependencyRequest request,
        List<INamedTypeSymbol> candidates)
    {
        if (candidates is not [var symbol] || symbol.IsStatic || symbol.IsGenericType || symbol.IsFileLocal)
            return new Result<ResolveDependencyResult>.Failure($"Expected a resolvable dependency {request.Type}.");

        if (request.Shared && !Constructible(symbol))
            return new Result<ResolveDependencyResult>.Failure($"Expected a resolvable dependency {request.Type}.");

        var stripPrefix = !request.Shared && HasInterfacePrefix(symbol);
        var simple = stripPrefix ? symbol.Name[1..] : symbol.Name;
        var name = CamelCase(simple);

        if (!request.Project.Identifier(name))
            return new Result<ResolveDependencyResult>.Failure(Invalid);

        var result = new ResolveDependencyResult
        {
            Targets = request.Targets,
            Type = request.Shared ? symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) : request.Type,
            Name = name
        };

        return new Result<ResolveDependencyResult>.Success(result);
    }

    private bool Constructible(INamedTypeSymbol symbol)
    {
        if (symbol.TypeKind != TypeKind.Class || symbol.IsAbstract)
            return false;

        return symbol.InstanceConstructors.Any(constructor => constructor.Parameters.Length == 0);
    }

    private bool HasInterfacePrefix(INamedTypeSymbol symbol)
    {
        if (symbol.TypeKind != TypeKind.Interface || symbol.Name.Length < 2)
            return false;

        return symbol.Name[0] == 'I' && char.IsUpper(symbol.Name[1]);
    }

    private string CamelCase(string name) => char.ToLowerInvariant(name[0]) + name[1..];
}
