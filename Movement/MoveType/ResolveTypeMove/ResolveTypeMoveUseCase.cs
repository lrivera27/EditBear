using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Movement;

public class ResolveTypeMoveUseCase : IUseCase<ResolveTypeMoveRequest, ResolveTypeMoveResult>
{
    public Result<ResolveTypeMoveResult> Execute(ResolveTypeMoveRequest request)
    {
        // Match source and destination to distinct projects
        var move = request.Move;
        var origin = request.Projects.FirstOrDefault(project => project.Trees.ContainsKey(move.Source.Path));
        var destination = request.Projects.FirstOrDefault(project =>
            move.Target.StartsWith(project.DirectoryName + Path.DirectorySeparatorChar, SourcePaths.Comparison));

        if (origin == null || destination == null || origin == destination)
            return new Result<ResolveTypeMoveResult>.Failure("Choose separate projects.");

        // Require a standalone public class in a named namespace
        var tree = origin.Trees[move.Source.Path];
        var root = tree.GetCompilationUnitRoot();

        if (root.Members is not [BaseNamespaceDeclarationSyntax space] || space.Members is not [ClassDeclarationSyntax type])
            return new Result<ResolveTypeMoveResult>.Failure("Choose a class alone in a named namespace.");

        var partial = type.Modifiers.Any(SyntaxKind.PartialKeyword);

        if (partial || !type.Modifiers.Any(SyntaxKind.PublicKeyword))
            return new Result<ResolveTypeMoveResult>.Failure("Choose a public class without partial declarations.");

        var className = type.Identifier.ValueText;

        // Reject a type with the same name in the destination namespace
        if (HasCollision(destination, move.Namespace, className))
            return new Result<ResolveTypeMoveResult>.Failure($"Class '{className}' already exists.");

        var result = new ResolveTypeMoveResult
        {
            Origin = origin,
            Destination = destination,
            Source = tree,
            Removal = move.Source,
            Target = move.Target,
            OldNamespace = space.Name.ToString(),
            NewNamespace = move.Namespace,
            ClassName = className
        };

        return new Result<ResolveTypeMoveResult>.Success(result);
    }

    private bool HasCollision(MovementProject destination, string space, string className)
    {
        return destination.Trees.Values
            .SelectMany(tree => tree
                .GetRoot()
                .DescendantNodes()
                .OfType<TypeDeclarationSyntax>())
            .Any(item => item.Identifier.ValueText == className && item.NamespaceName() == space);
    }
}
