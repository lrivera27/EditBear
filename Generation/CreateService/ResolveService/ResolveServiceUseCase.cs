using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Generation;

public class ResolveServiceUseCase(GenerationRules rules) : IUseCase<ResolveServiceRequest, ResolveServiceResult>
{
    public Result<ResolveServiceResult> Execute(ResolveServiceRequest request)
    {
        var catalog = request.Catalog;
        var selection = request.Selection;

        // Require an unambiguous example and an unused implementation name
        var example = FindExample(catalog, selection);

        if (example == null)
            return new Result<ResolveServiceResult>.Failure("Expected one direct registration and an unused class name.");

        // Concrete injection is supported only for standalone service collections
        if (selection.Dependencies is { } dependencies && catalog.SupportsConcreteInjection)
            return ResolveDependencies(catalog, example, dependencies);

        // Interface injection also needs a consumer that can accept a constructor
        if (selection is { Contract: { } contract, Consumer: { } consumer })
            return ResolveConsumer(catalog, example, contract, consumer);

        return new Result<ResolveServiceResult>.Failure("Expected --inject dependencies or --interface Name --into Consumer.");
    }

    private ServiceRegistration? FindExample(ReadServiceRegistrationsResult catalog, ServiceSelection selection)
    {
        if (!catalog.Registrations.TryGetValue(selection.Example, out var example))
            return null;

        return catalog.DeclaredNames.Contains(selection.ServiceName) ? null : example;
    }

    private Result<ResolveServiceResult> ResolveDependencies(
        ReadServiceRegistrationsResult catalog,
        ServiceRegistration example,
        List<string> dependencies)
    {
        if (!HasConcreteDependencies(catalog, example, dependencies))
            return new Result<ResolveServiceResult>.Failure("Use distinct registered concrete dependencies.");

        var service = new ResolveServiceResult { Example = example, Dependencies = dependencies };

        return new Result<ResolveServiceResult>.Success(service);
    }

    private bool HasConcreteDependencies(
        ReadServiceRegistrationsResult catalog,
        ServiceRegistration example,
        List<string> dependencies)
    {
        if (example.Implementation != example.Service)
            return false;

        var distinct = dependencies.ToHashSet();

        if (distinct.Count != dependencies.Count)
            return false;

        return dependencies.All(name =>
            catalog.Registrations.TryGetValue(name, out var registration) && registration.Implementation == name);
    }

    private Result<ResolveServiceResult> ResolveConsumer(
        ReadServiceRegistrationsResult catalog,
        ServiceRegistration example,
        string contract,
        string consumer)
    {
        var registration = MatchConsumer(catalog, example, contract, consumer);

        if (registration == null)
            return new Result<ResolveServiceResult>.Failure("Expected a fresh interface and a registered consumer with the same lifetime.");

        var target = FindConsumer(registration.ConsumerType, example.Statement.SyntaxTree);

        if (target == null)
            return new Result<ResolveServiceResult>.Failure("Choose a nonpartial consumer with an implicit parameterless constructor in a separate file.");

        var service = new ResolveServiceResult { Example = example, Contract = contract, Consumer = target };

        return new Result<ResolveServiceResult>.Success(service);
    }

    private ServiceRegistration? MatchConsumer(
        ReadServiceRegistrationsResult catalog,
        ServiceRegistration example,
        string contract,
        string consumer)
    {
        if (example.Service == example.Implementation)
            return null;

        if (!rules.ClassName(contract))
            return null;

        if (catalog.DeclaredNames.Contains(contract))
            return null;

        if (!catalog.Registrations.TryGetValue(consumer, out var registration))
            return null;

        if (registration.Implementation != consumer)
            return null;

        return registration.Lifetime == example.Lifetime ? registration : null;
    }

    private ClassDeclarationSyntax? FindConsumer(INamedTypeSymbol? type, SyntaxTree composition)
    {
        if (type?.DeclaringSyntaxReferences is not [var reference])
            return null;

        if (reference.GetSyntax() is not ClassDeclarationSyntax target)
            return null;

        if (target.Modifiers.Any(SyntaxKind.PartialKeyword))
            return null;

        if (target.SyntaxTree == composition)
            return null;

        if (target.ParameterList != null)
            return null;

        var hasConstructor = target.Members
            .OfType<ConstructorDeclarationSyntax>()
            .Any();

        return hasConstructor ? null : target;
    }
}
