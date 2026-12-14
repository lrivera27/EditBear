using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.CreateService;

internal class ServiceRegistration
{
    private const string Extensions = "Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions";

    public string Lifetime { get; set; } = string.Empty;
    private string Receiver { get; set; } = string.Empty;
    private int Position { get; set; }
    private string Indent { get; set; } = string.Empty;

    public static ServiceRegistration? Find(SemanticModel model, string example, List<string> dependencies)
    {
        var tree = model.SyntaxTree;
        var root = tree.GetCompilationUnitRoot();
        var first = root.Members.FirstOrDefault();
        if (first is not GlobalStatementSyntax { Statement: LocalDeclarationStatementSyntax local }
            || local.Declaration.Variables is not [var variable]
            || variable.Initializer?.Value is not ObjectCreationExpressionSyntax { Initializer: null, ArgumentList.Arguments.Count: 0 } creation
            || model.GetTypeInfo(creation).Type is not INamedTypeSymbol collection
            || collection.ToDisplayString() != "Microsoft.Extensions.DependencyInjection.ServiceCollection"
            || !IsDiAssembly(collection.ContainingAssembly))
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

            if (built || use.Parent is not MemberAccessExpressionSyntax member || member.Expression != use
                || member.Parent is not InvocationExpressionSyntax call || call.ArgumentList.Arguments.Count != 0
                || model.GetSymbolInfo(call).Symbol is not IMethodSymbol { ReducedFrom: { } method })
            {
                return null;
            }

            if (method.Name == "BuildServiceProvider"
                && method.ContainingType.ToDisplayString() == "Microsoft.Extensions.DependencyInjection.ServiceCollectionContainerBuilderExtensions"
                && method.ContainingAssembly.Name == "Microsoft.Extensions.DependencyInjection")
            {
                built = true;
                continue;
            }

            if (method.Name is not ("AddScoped" or "AddTransient" or "AddSingleton")
                || method.ContainingType.ToDisplayString() != Extensions || !IsDiAssembly(method.ContainingAssembly)
                || call.Parent is not ExpressionStatementSyntax { Parent: GlobalStatementSyntax statement }
                || statement != root.Members[next] || member.Name is not GenericNameSyntax { TypeArgumentList.Arguments: [var argument] }
                || model.GetTypeInfo(argument).Type is not INamedTypeSymbol
                    { TypeKind: TypeKind.Class, IsAbstract: false, IsGenericType: false, IsFileLocal: false, ContainingType: null } service)
            {
                return null;
            }

            next++;
            var name = service.ToDisplayString();
            if (dependencies.Contains(name) && (service.DeclaredAccessibility != Accessibility.Public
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
                Receiver = use.Identifier.Text,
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

        foreach (var dependency in dependencies)
        {
            if (!registrations.TryGetValue(dependency, out var registered)
                || selected.Lifetime == "AddSingleton" && registered.Lifetime == "AddScoped")
            {
                return null;
            }
        }

        return selected;
    }

    public string Insert(string source, string qualified, string newline)
    {
        return source.Insert(Position, $"{newline}{Indent}{Receiver}.{Lifetime}<global::{qualified}>();");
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

    private static bool IsDiAssembly(IAssemblySymbol assembly)
    {
        return assembly.Name == "Microsoft.Extensions.DependencyInjection.Abstractions"
            && Convert.ToHexString(assembly.Identity.PublicKeyToken.AsSpan()) == "ADB9793829DDAE60";
    }
}
