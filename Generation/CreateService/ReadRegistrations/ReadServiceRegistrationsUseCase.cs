using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Generation;

public class ReadServiceRegistrationsUseCase : IUseCase<LoadServiceProjectResult, ReadServiceRegistrationsResult>
{
    public Result<ReadServiceRegistrationsResult> Execute(LoadServiceProjectResult project)
    {
        // Require one service collection followed by direct registrations and a provider build
        var registrations = ReadRegistrations(project.Composition, project.Web);

        if (registrations == null)
            return new Result<ReadServiceRegistrationsResult>.Failure("Expected one direct registration and an unused class name.");

        // Include declarations in every namespace when checking proposed type names
        var declaredNames = project.Compilation.SyntaxTrees
            .Select(tree => tree.GetRoot())
            .SelectMany(root => root.DescendantNodes())
            .OfType<BaseTypeDeclarationSyntax>()
            .Select(type => type.Identifier.ValueText)
            .ToHashSet();
        var catalog = new ReadServiceRegistrationsResult
        {
            Registrations = registrations,
            DeclaredNames = declaredNames,
            SupportsConcreteInjection = !project.Web
        };

        return new Result<ReadServiceRegistrationsResult>.Success(catalog);
    }

    private Dictionary<string, ServiceRegistration>? ReadRegistrations(SemanticModel model, bool web)
    {
        var root = model.SyntaxTree.GetCompilationUnitRoot();

        if (root.ContainsDirectives)
            return null;

        if (root.Usings.Any(x => x.Alias != null))
            return null;

        var statements = root.Members
            .OfType<GlobalStatementSyntax>()
            .Select(x => x.Statement)
            .ToList();

        if (statements is not [LocalDeclarationStatementSyntax first, _, _, ..])
            return null;

        var receiver = ReadReceiver(first, model, web);

        if (receiver == null)
            return null;

        var collection = web ? receiver + ".Services" : receiver;
        var registrations = new Dictionary<string, ServiceRegistration>();
        var calls = statements
            .Skip(1)
            .TakeWhile(x => x is ExpressionStatementSyntax)
            .Cast<ExpressionStatementSyntax>();

        foreach (var statement in calls)
        {
            var registration = ParseRegistration(statement, model, collection);

            if (registration == null)
                return null;

            if (!registrations.TryAdd(registration.Service, registration))
                return null;
        }

        var following = statements
            .Skip(registrations.Count + 1)
            .FirstOrDefault();
        var provider = web ? receiver + ".Build()" : receiver + ".BuildServiceProvider()";

        if (following is not LocalDeclarationStatementSyntax creation)
            return null;

        if (creation.Declaration.Variables is not [var variable])
            return null;

        if (variable.Initializer?.Value.ToString() != provider)
            return null;

        return HasOnlyExpectedCalls(root, registrations.Count, web) ? registrations : null;
    }

    private string? ReadReceiver(LocalDeclarationStatementSyntax first, SemanticModel model, bool web)
    {
        if (first.Declaration.Variables is not [var local])
            return null;

        var initializer = local.Initializer?.Value;
        var expected = web ? "WebApplication.CreateBuilder(args)" : "new ServiceCollection()";

        if (initializer == null)
            return null;

        if (initializer.ToString() != expected)
            return null;

        if (!first.Declaration.Type.IsVar)
            return null;

        var actualType = model.GetTypeInfo(initializer).Type?.ToDisplayString();
        var expectedType = web ? "Microsoft.AspNetCore.Builder.WebApplicationBuilder" : "Microsoft.Extensions.DependencyInjection.ServiceCollection";

        return actualType == expectedType ? local.Identifier.Text : null;
    }

    private bool HasOnlyExpectedCalls(CompilationUnitSyntax root, int registrations, bool web)
    {
        var calls = root
            .DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Select(x => x.Expression)
            .OfType<MemberAccessExpressionSyntax>()
            .Select(x => x.Name.Identifier.Text)
            .ToList();

        if (calls.Count(IsRegistration) != registrations)
            return false;

        if (calls.Count(x => x is "Build" or "BuildServiceProvider") != 1)
            return false;

        return calls.Count(x => x == "CreateBuilder") == (web ? 1 : 0);
    }

    private bool IsRegistration(string name) => name is "AddScoped" or "AddTransient" or "AddSingleton";

    private ServiceRegistration? ParseRegistration(ExpressionStatementSyntax statement, SemanticModel model, string receiver)
    {
        if (statement.Expression is not InvocationExpressionSyntax call)
            return null;

        if (call.ArgumentList.Arguments.Count != 0)
            return null;

        if (call.Expression is not MemberAccessExpressionSyntax { Name: GenericNameSyntax method } access)
            return null;

        if (access.Expression.ToString() != receiver)
            return null;

        if (!IsRegistration(method.Identifier.Text))
            return null;

        var types = method.TypeArgumentList.Arguments;

        if (types.Count is not (1 or 2))
            return null;

        var location = statement
            .GetLocation()
            .GetLineSpan();

        if (location.StartLinePosition.Line != location.EndLinePosition.Line)
            return null;

        if (model.GetSymbolInfo(call).Symbol is not IMethodSymbol symbol)
            return null;

        if (symbol.ContainingType.ToDisplayString() != "Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions")
            return null;

        if (model.GetTypeInfo(types[0]).Type is not INamedTypeSymbol { DeclaredAccessibility: Accessibility.Public } service)
            return null;

        if (types.Count == 2 && service.TypeKind != TypeKind.Interface)
            return null;

        if (model.GetTypeInfo(types[^1]).Type is not INamedTypeSymbol implementation)
            return null;

        if (!IsConstructible(implementation))
            return null;

        var serviceName = service.ToDisplayString();
        var implementationName = implementation.ToDisplayString();
        var consumer = serviceName == implementationName ? model.Compilation.GetTypeByMetadataName(serviceName) : null;

        return new ServiceRegistration
        {
            Service = serviceName,
            Implementation = implementationName,
            Receiver = receiver,
            Lifetime = method.Identifier.Text,
            Statement = statement,
            ConsumerType = consumer
        };
    }

    private bool IsConstructible(INamedTypeSymbol implementation)
    {
        if (implementation is not { TypeKind: TypeKind.Class, IsAbstract: false, DeclaredAccessibility: Accessibility.Public })
            return false;

        if (implementation.DeclaringSyntaxReferences.Length != 1)
            return false;

        return implementation.InstanceConstructors is [{ DeclaredAccessibility: Accessibility.Public, Parameters.Length: 0 }];
    }
}
