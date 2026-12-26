using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class ResolvePropagationUseCase : IUseCase<ResolvePropagationRequest, ResolvePropagationResult>
{
    public Result<ResolvePropagationResult> Execute(ResolvePropagationRequest request)
    {
        var project = request.Project;
        var selection = request.Selection;

        // Bind two distinct classes in the same namespace
        var models = ResolveModels(project, selection);

        if (models is not Result<List<PropagationModel>>.Success { Value: var classes })
            return models.PropagateFailure<ResolvePropagationResult>();

        // Validate the requested C# members in declaration order
        var properties = ReadProperties(project, selection);

        if (properties is not Result<Dictionary<string, VariableDeclarationSyntax>>.Success { Value: var members })
            return properties.PropagateFailure<ResolvePropagationResult>();

        // Select explicit files or scan all syntax trees for direct projections
        var mappers = ResolveMappers(project, selection);

        if (mappers is not Result<List<SyntaxTree>>.Success { Value: var trees })
            return mappers.PropagateFailure<ResolvePropagationResult>();

        // Reserve each override key once before checking the discovered scope
        var overrides = ReadOverrides(selection.Overrides);

        if (overrides == null)
            return new Result<ResolvePropagationResult>.Failure("Invalid or duplicate --set.");

        // Discovery requires valid declarations to identify every matching method
        if (selection.Discover && HasDeclarationErrors(project))
            return new Result<ResolvePropagationResult>.Failure("Resolve errors in declarations first.");

        var result = new ResolvePropagationResult
        {
            Models = classes,
            Properties = members,
            Mappers = trees,
            Overrides = overrides,
            Discover = selection.Discover,
            Multiple = selection.Multiple
        };

        return new Result<ResolvePropagationResult>.Success(result);
    }

    private Result<List<PropagationModel>> ResolveModels(RefactoringProject project, ParsePropagationResult selection)
    {
        var models = new List<PropagationModel>();

        foreach (var name in selection.Models)
        {
            var node = FindClass(project, name, selection.Discover);

            if (node == null)
                return new Result<List<PropagationModel>>.Failure($"Expected one C# class {name}.");

            var semantic = project.Model(node.SyntaxTree);
            var type = semantic.GetDeclaredSymbol(node);

            if (type == null || models.Any(model => model.Declaration == node))
                return new Result<List<PropagationModel>>.Failure(ParsePropagationResult.InvalidArguments);

            models.Add(new PropagationModel { Declaration = node, Type = type });
        }

        if (models is not [var first, var second])
            return new Result<List<PropagationModel>>.Failure(ParsePropagationResult.InvalidArguments);

        var generic = first.Type.IsGenericType || second.Type.IsGenericType;
        var sameName = first.Type.Name == second.Type.Name;
        var sameNamespace = SymbolEqualityComparer.Default.Equals(first.Type.ContainingNamespace, second.Type.ContainingNamespace);

        if (generic || sameName || !sameNamespace)
            return new Result<List<PropagationModel>>.Failure("Choose distinct non-generic classes in the same namespace.");

        return new Result<List<PropagationModel>>.Success(models);
    }

    private ClassDeclarationSyntax? FindClass(RefactoringProject project, string name, bool discover)
    {
        var classes = discover
            ? project
                .Owners(name)
                .SelectMany(type => type.DeclaringSyntaxReferences)
                .Select(reference => reference.GetSyntax())
                .OfType<ClassDeclarationSyntax>()
                .ToList()
            : project
                .Tree(name)
                ?.GetRoot()
                .DescendantNodes()
                .OfType<ClassDeclarationSyntax>()
                .ToList();

        if (classes is not [var node])
            return null;

        var partial = node.Modifiers.Any(SyntaxKind.PartialKeyword);
        var isStatic = node.Modifiers.Any(SyntaxKind.StaticKeyword);

        return partial || isStatic ? null : node;
    }

    private Result<Dictionary<string, VariableDeclarationSyntax>> ReadProperties(
        RefactoringProject project,
        ParsePropagationResult selection)
    {
        var properties = new Dictionary<string, VariableDeclarationSyntax>();

        foreach (var declaration in selection.Declarations)
        {
            var field = ParseProperty(declaration, selection.Multiple);

            if (field == null)
                return new Result<Dictionary<string, VariableDeclarationSyntax>>.Failure("Supply one primitive property.");

            var name = field.Variables[0].Identifier.ValueText;

            if (!project.Identifier(name) || !properties.TryAdd(name, field))
                return new Result<Dictionary<string, VariableDeclarationSyntax>>.Failure("Invalid or duplicate property.");
        }

        return new Result<Dictionary<string, VariableDeclarationSyntax>>.Success(properties);
    }

    private VariableDeclarationSyntax? ParseProperty(string declaration, bool multiple)
    {
        var field = SyntaxFactory.ParseMemberDeclaration(declaration + ";");

        if (field is not FieldDeclarationSyntax { Declaration.Variables.Count: 1, ContainsDiagnostics: false } parsed)
            return null;

        var decorated = parsed.Modifiers.Count != 0 || parsed.AttributeLists.Count != 0 || parsed.ContainsDirectives;
        var nonPrimitive = !multiple && parsed.Declaration.Type is not PredefinedTypeSyntax;

        return decorated || nonPrimitive ? null : parsed.Declaration;
    }

    private Result<List<SyntaxTree>> ResolveMappers(RefactoringProject project, ParsePropagationResult selection)
    {
        if (selection.Discover != (selection.Files.Count == 0))
            return new Result<List<SyntaxTree>>.Failure(ParsePropagationResult.InvalidArguments);

        if (selection.Discover)
        {
            var all = project.Compilation.SyntaxTrees.ToList();

            return new Result<List<SyntaxTree>>.Success(all);
        }

        var mappers = new List<SyntaxTree>();

        foreach (var file in selection.Files)
        {
            if (!file.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
                return new Result<List<SyntaxTree>>.Failure(ParsePropagationResult.InvalidArguments);

            var tree = project.Tree(file);

            if (tree == null)
                return new Result<List<SyntaxTree>>.Failure($"Could not find {file}.");

            if (mappers.Contains(tree))
                return new Result<List<SyntaxTree>>.Failure($"{file} affected by multiple steps.");

            mappers.Add(tree);
        }

        return new Result<List<SyntaxTree>>.Success(mappers);
    }

    private Dictionary<string, string>? ReadOverrides(List<string> options)
    {
        var overrides = new Dictionary<string, string>();

        while (options.Count > 0)
        {
            if (options is not ["--set", var key, var value, .. var rest])
                return null;

            if (!overrides.TryAdd(key, value))
                return null;

            options = rest;
        }

        return overrides;
    }

    private bool HasDeclarationErrors(RefactoringProject project) =>
        project.Compilation
            .GetDeclarationDiagnostics()
            .Any(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
}
