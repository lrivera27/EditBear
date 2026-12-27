using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class ResolveDependencyTargetsUseCase : IUseCase<ResolveDependencyTargetsRequest, ResolveDependencyTargetsResult>
{
    private const string Invalid = "Invalid dependency parameters.";

    public Result<ResolveDependencyTargetsResult> Execute(ResolveDependencyTargetsRequest request)
    {
        // Reject existing fixture names before resolving the target declarations
        if (request.FixtureName != null && request.Project.Owners(request.FixtureName).Count != 0)
            return new Result<ResolveDependencyTargetsResult>.Failure(Invalid);

        // Resolve the classes in argument order and reject repeated targets
        var targets = new Dictionary<INamedTypeSymbol, ClassDeclarationSyntax>(SymbolEqualityComparer.Default);

        foreach (var name in request.Names)
        {
            var matches = request.Project.Owners(name);

            if (matches is not [var target])
                return new Result<ResolveDependencyTargetsResult>.Failure($"Expected one simple concrete class for {name}.");

            var declaration = EligibleDeclaration(target, request);

            if (declaration == null || !targets.TryAdd(target, declaration))
                return new Result<ResolveDependencyTargetsResult>.Failure($"Expected one simple concrete class for {name}.");
        }

        var result = new ResolveDependencyTargetsResult { Targets = targets };

        return new Result<ResolveDependencyTargetsResult>.Success(result);
    }

    private ClassDeclarationSyntax? EligibleDeclaration(INamedTypeSymbol target, ResolveDependencyTargetsRequest request)
    {
        if (target.IsStatic || target.IsAbstract || target.IsGenericType)
            return null;

        if (target.DeclaringSyntaxReferences is not [var reference] || reference.GetSyntax() is not ClassDeclarationSyntax node)
            return null;

        if (node.Modifiers.Any(SyntaxKind.PartialKeyword) || target.InstanceConstructors is not [var constructor])
            return null;

        if (constructor.Parameters.Any(parameter => parameter.IsOptional || parameter.IsParams || parameter.RefKind != RefKind.None))
            return null;

        var primary = node.ParameterList != null;

        if (request.Shared != primary || request.Project.PossibleVisualBasicUse(target.Name))
            return null;

        return node;
    }
}
