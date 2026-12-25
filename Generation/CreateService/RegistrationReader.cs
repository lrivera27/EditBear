using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Generation;

public class RegistrationReader
{
    public List<ServiceRegistration> Read(SemanticModel model, bool web)
    {
        var root = model.SyntaxTree.GetCompilationUnitRoot();
        var statements = root.Members.OfType<GlobalStatementSyntax>().Select(x => x.Statement).ToList();
        if (root.ContainsDirectives || root.Usings.Any(x => x.Alias != null) || statements.Count < 3
            || statements[0] is not LocalDeclarationStatementSyntax first || first.Declaration.Variables.Count != 1)
        {
            return [];
        }

        var local = first.Declaration.Variables[0];
        var initializer = local.Initializer?.Value;
        var receiver = local.Identifier.Text;
        var expected = web ? "WebApplication.CreateBuilder(args)" : "new ServiceCollection()";
        if (initializer == null || initializer.ToString() != expected || !first.Declaration.Type.IsVar)
        {
            return [];
        }

        var actualType = model.GetTypeInfo(initializer).Type?.ToDisplayString();
        var expectedType = web ? "Microsoft.AspNetCore.Builder.WebApplicationBuilder" : "Microsoft.Extensions.DependencyInjection.ServiceCollection";
        if (actualType != expectedType)
        {
            return [];
        }

        var registrations = new List<ServiceRegistration>();
        var keys = new HashSet<string>();
        var collection = web ? receiver + ".Services" : receiver;
        foreach (var statement in statements.Skip(1).TakeWhile(x => x is ExpressionStatementSyntax))
        {
            var registration = ParseRegistration((ExpressionStatementSyntax)statement, model, collection);
            if (registration == null || !keys.Add(registration.Service))
            {
                return [];
            }

            registrations.Add(registration);
        }

        var following = statements.Skip(registrations.Count + 1).FirstOrDefault();
        var provider = web ? receiver + ".Build()" : receiver + ".BuildServiceProvider()";
        if (following is not LocalDeclarationStatementSyntax creation || creation.Declaration.Variables.Count != 1
            || creation.Declaration.Variables[0].Initializer?.Value.ToString() != provider)
        {
            return [];
        }

        var calls = root.DescendantNodes().OfType<InvocationExpressionSyntax>()
            .Select(x => x.Expression).OfType<MemberAccessExpressionSyntax>().Select(x => x.Name.Identifier.Text).ToList();
        if (calls.Count(IsRegistration) != registrations.Count || calls.Count(x => x is "Build" or "BuildServiceProvider") != 1
            || calls.Count(x => x == "CreateBuilder") != (web ? 1 : 0))
        {
            return [];
        }

        return registrations;
    }

    private bool IsRegistration(string name) => name is "AddScoped" or "AddTransient" or "AddSingleton";

    private ServiceRegistration? ParseRegistration(ExpressionStatementSyntax statement, SemanticModel model, string receiver)
    {
        if (statement.Expression is not InvocationExpressionSyntax call || call.ArgumentList.Arguments.Count != 0
            || call.Expression is not MemberAccessExpressionSyntax { Name: GenericNameSyntax method } access
            || access.Expression.ToString() != receiver || !IsRegistration(method.Identifier.Text))
        {
            return null;
        }

        var location = statement.GetLocation().GetLineSpan();
        var types = method.TypeArgumentList.Arguments;
        if (types.Count is not (1 or 2) || location.StartLinePosition.Line != location.EndLinePosition.Line
            || model.GetSymbolInfo(call).Symbol is not IMethodSymbol symbol
            || symbol.ContainingType.ToDisplayString() != "Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions")
        {
            return null;
        }

        var service = model.GetTypeInfo(types[0]).Type as INamedTypeSymbol;
        var implementation = model.GetTypeInfo(types[^1]).Type as INamedTypeSymbol;
        if (service == null || service.DeclaredAccessibility != Accessibility.Public
            || types.Count == 2 && service.TypeKind != TypeKind.Interface
            || implementation == null || implementation.TypeKind != TypeKind.Class || implementation.IsAbstract
            || implementation.DeclaredAccessibility != Accessibility.Public || implementation.DeclaringSyntaxReferences.Length != 1
            || implementation.InstanceConstructors is not [{ DeclaredAccessibility: Accessibility.Public, Parameters.Length: 0 }])
        {
            return null;
        }

        return new ServiceRegistration
        {
            Service = service.ToDisplayString(),
            Implementation = implementation.ToDisplayString(),
            Receiver = receiver,
            Lifetime = method.Identifier.Text,
            Statement = statement
        };
    }
}
