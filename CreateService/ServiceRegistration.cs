using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.CreateService;

internal class ServiceRegistration
{
    private const string Extensions = "Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions";

    public string Lifetime { get; set; } = string.Empty;
    public string? Implementation { get; set; }
    private string Receiver { get; set; } = string.Empty;
    private int Position { get; set; }
    private string Indent { get; set; } = string.Empty;

    public static ServiceRegistration? Find(SemanticModel model, string example, CreateServiceRequest request)
    {
        var tree = model.SyntaxTree;
        var root = tree.GetCompilationUnitRoot();
        var first = root.Members.FirstOrDefault();
        if (first is not GlobalStatementSyntax { Statement: LocalDeclarationStatementSyntax local }
            || local.Declaration.Variables is not [var variable]
            || variable.Initializer?.Value is not { } initializer)
        {
            return null;
        }

        if (request.Web)
        {
            if (root.Usings.Any(item => item.Alias != null) || !IsWebBuilder(model, root, initializer))
            {
                return null;
            }
        }
        else if (initializer is not ObjectCreationExpressionSyntax { Initializer: null, ArgumentList.Arguments.Count: 0 } creation
            || model.GetTypeInfo(creation).Type is not INamedTypeSymbol collection
            || collection.ToDisplayString() != "Microsoft.Extensions.DependencyInjection.ServiceCollection"
            || !IsFrameworkAssembly(collection.ContainingAssembly))
        {
            return null;
        }

        // Only a contiguous block of direct registrations on this local, before building a provider
        var receiver = model.GetDeclaredSymbol(variable);
        var registrations = new Dictionary<string, ServiceRegistration>(StringComparer.Ordinal);
        var next = 1;
        var built = false;
        foreach (var use in root.DescendantNodes().OfType<IdentifierNameSyntax>())
        {
            if (use.Identifier.ValueText != variable.Identifier.ValueText
                || !SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(use).Symbol, receiver))
            {
                continue;
            }

            if (built || use.Parent is not MemberAccessExpressionSyntax member || member.Expression != use)
            {
                return null;
            }

            var services = request.Web && member.Name.Identifier.ValueText == "Services";
            if (services)
            {
                if (member.Parent is not MemberAccessExpressionSyntax registrationCall || registrationCall.Expression != member)
                {
                    return null;
                }

                member = registrationCall;
            }

            if (member.Parent is not InvocationExpressionSyntax call || call.ArgumentList.Arguments.Count != 0
                || model.GetSymbolInfo(call).Symbol is not IMethodSymbol invoked)
            {
                return null;
            }

            var method = invoked.ReducedFrom ?? invoked;
            var buildProvider = request.Web
                ? !services && method.Name == "Build" && method.ContainingType.ToDisplayString() == "Microsoft.AspNetCore.Builder.WebApplicationBuilder"
                    && IsFrameworkAssembly(method.ContainingAssembly, "Microsoft.AspNetCore")
                : method.Name == "BuildServiceProvider"
                    && method.ContainingType.ToDisplayString() == "Microsoft.Extensions.DependencyInjection.ServiceCollectionContainerBuilderExtensions"
                    && IsFrameworkAssembly(method.ContainingAssembly, "Microsoft.Extensions.DependencyInjection");
            if (buildProvider)
            {
                if (request.Interface != null && (call.Parent is not EqualsValueClauseSyntax
                    { Parent.Parent.Parent: LocalDeclarationStatementSyntax { Parent: GlobalStatementSyntax build } }
                    || build != root.Members[next]
                    || root.DescendantNodes().OfType<IdentifierNameSyntax>().Count(name => name.Identifier.ValueText == method.Name) != 1))
                {
                    return null;
                }

                built = true;
                continue;
            }

            if ((request.Web && !services) || invoked.ReducedFrom == null
                || method.Name is not ("AddScoped" or "AddTransient" or "AddSingleton")
                || method.ContainingType.ToDisplayString() != Extensions || !IsFrameworkAssembly(method.ContainingAssembly)
                || call.Parent is not ExpressionStatementSyntax { Parent: GlobalStatementSyntax statement }
                || statement != root.Members[next] || member.Name is not GenericNameSyntax generic)
            {
                return null;
            }

            next++;
            var arguments = generic.TypeArgumentList.Arguments;
            if (model.GetTypeInfo(arguments[0]).Type is not INamedTypeSymbol
                { IsGenericType: false, IsFileLocal: false, ContainingType: null } service)
            {
                return null;
            }

            string? implementation = null;
            if (arguments.Count == 2 && request.Interface != null)
            {
                if (service is not { TypeKind: TypeKind.Interface, DeclaredAccessibility: Accessibility.Public }
                    || model.GetTypeInfo(arguments[1]).Type is not INamedTypeSymbol
                        { TypeKind: TypeKind.Class, IsAbstract: false, IsGenericType: false, IsFileLocal: false,
                            ContainingType: null, DeclaredAccessibility: Accessibility.Public } concrete
                    || !concrete.AllInterfaces.Contains(service, SymbolEqualityComparer.Default)
                    || concrete.InstanceConstructors is not [{ DeclaredAccessibility: Accessibility.Public, Parameters.Length: 0 }])
                {
                    return null;
                }

                implementation = concrete.ToDisplayString();
            }
            else if (arguments.Count != 1 || service is not { TypeKind: TypeKind.Class, IsAbstract: false })
            {
                return null;
            }

            var name = service.ToDisplayString();
            if (request.Dependencies.Contains(name) && (service.DeclaredAccessibility != Accessibility.Public
                || !service.InstanceConstructors.Any(ctor => ctor.DeclaredAccessibility == Accessibility.Public && ctor.Parameters.Length == 0)))
            {
                return null;
            }

            var text = tree.GetText();
            var line = text.Lines.GetLineFromPosition(statement.SpanStart);
            var indent = text.ToString()[line.Start..statement.SpanStart];
            if (statement.Span.End > line.End || !string.IsNullOrWhiteSpace(indent)
                || statement.FullSpan.End != line.EndIncludingLineBreak)
            {
                return null;
            }

            var registration = new ServiceRegistration
            {
                Lifetime = method.Name,
                Implementation = implementation,
                Receiver = services ? use.Identifier.Text + ".Services" : use.Identifier.Text,
                Position = line.End,
                Indent = indent,
            };
            if (!registrations.TryAdd(name, registration))
            {
                return null;
            }
        }

        if (!registrations.TryGetValue(example, out var selected) || !UniqueExample(model, example))
        {
            return null;
        }

        if (request.Consumer is { } consumer && (!built || selected.Implementation == null
            || !registrations.TryGetValue(consumer, out var client) || client.Implementation != null
            || client.Lifetime != selected.Lifetime || !UniqueExample(model, consumer)))
        {
            return null;
        }

        foreach (var dependency in request.Dependencies)
        {
            if (!registrations.TryGetValue(dependency, out var registered)
                || selected.Lifetime == "AddSingleton" && registered.Lifetime == "AddScoped")
            {
                return null;
            }
        }

        return selected;
    }

    public string Insert(string source, string qualified, string? contract, string newline)
    {
        var types = contract == null ? $"global::{qualified}" : $"global::{contract}, global::{qualified}";
        return source.Insert(Position, $"{newline}{Indent}{Receiver}.{Lifetime}<{types}>();");
    }

    private static bool IsWebBuilder(SemanticModel model, CompilationUnitSyntax root, ExpressionSyntax initializer)
    {
        if (initializer is not InvocationExpressionSyntax
            {
                Expression: MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax { Identifier.ValueText: "WebApplication" } type },
                ArgumentList.Arguments: [{ Expression: IdentifierNameSyntax { Identifier.ValueText: "args" } }],
            } call || model.GetAliasInfo(type) != null
            || model.GetSymbolInfo(call).Symbol is not IMethodSymbol { IsStatic: true, Name: "CreateBuilder" } factory
            || factory.ContainingType.ToDisplayString() != "Microsoft.AspNetCore.Builder.WebApplication"
            || !IsFrameworkAssembly(factory.ContainingAssembly, "Microsoft.AspNetCore"))
        {
            return false;
        }

        var names = root.DescendantNodes().OfType<IdentifierNameSyntax>();
        return names.Count(name => name.Identifier.ValueText == "CreateBuilder") == 1
            && !names.Any(name => name.Identifier.ValueText == "BuildServiceProvider");
    }

    private static bool UniqueExample(SemanticModel model, string example)
    {
        // A second receiver or factory in this file would make --like ambiguous
        var root = model.SyntaxTree.GetRoot();
        var matches = root.DescendantNodes().OfType<GenericNameSyntax>()
            .Where(name => name.Identifier.ValueText is "AddScoped" or "AddSingleton" or "AddTransient")
            .Select(name => name.TypeArgumentList.Arguments[0])
            .Count(argument => model.GetTypeInfo(argument).Type?.ToDisplayString() == example);
        return matches == 1;
    }

    private static bool IsFrameworkAssembly(IAssemblySymbol assembly, string name = "Microsoft.Extensions.DependencyInjection.Abstractions")
    {
        return assembly.Name == name
            && Convert.ToHexString(assembly.Identity.PublicKeyToken.AsSpan()) == "ADB9793829DDAE60";
    }
}
