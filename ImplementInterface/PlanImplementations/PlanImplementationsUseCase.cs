using System.Text;
using System.Text.RegularExpressions;
using EditBear.EditSource;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.ImplementInterface;

internal class PlanImplementationsUseCase
{
    public ImplementationPlan Execute(ImplementInterfaceRequest request)
    {
        if (!Path.GetExtension(request.ContractPath).Equals(".cs", StringComparison.OrdinalIgnoreCase)
            || request.OutputPaths.Count == 0)
        {
            return Failure("Provide a C# interface and at least one new .cs or .vb file.");
        }

        try
        {
            var encoding = new UTF8Encoding(false, true);
            var source = File.ReadAllText(request.ContractPath, encoding);
            var root = CSharpSyntaxTree.ParseText(source).GetCompilationUnitRoot();
            if (root.ContainsDiagnostics || root.ContainsDirectives
                || root.Members is not [BaseNamespaceDeclarationSyntax { Members: [InterfaceDeclarationSyntax contract] } scope]
                || contract.Modifiers is not [var visibility] || !visibility.IsKind(SyntaxKind.PublicKeyword)
                || contract.TypeParameterList != null || contract.BaseList != null || contract.Members.Count == 0)
            {
                return Failure("Use one public, non-generic interface in a namespace, without inheritance or directives.");
            }

            if (root.DescendantTokens().Any(token => token.IsKind(SyntaxKind.IdentifierToken)
                && !Regex.IsMatch(token.Text, @"\A@?[A-Za-z][A-Za-z0-9_]*\z")))
            {
                return Failure("Use ASCII identifiers starting with a letter.");
            }

            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { contract.Identifier.ValueText };
            var properties = new List<PropertyDeclarationSyntax>();
            foreach (var member in contract.Members)
            {
                if (member is not PropertyDeclarationSyntax property || !PropertyTypes.SupportsInterfaceProperty(property)
                    || !names.Add(property.Identifier.ValueText))
                {
                    return Failure("Use distinct primitive auto-properties with get or get/set only.");
                }

                properties.Add(property);
            }

            var implementation = new Implementation(scope, contract, properties, request.Constructor);
            return PlanOutputs(request.OutputPaths, source, implementation, names);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return Failure($"Could not plan implementations. {exception.Message}");
        }
    }

    private static ImplementationPlan PlanOutputs(
        List<string> paths,
        string source,
        Implementation implementation,
        HashSet<string> reservedNames)
    {
        var plan = new ImplementationPlan
        {
            ContractSource = source,
            PropertiesPerClass = implementation.PropertyCount,
            HasConstructor = implementation.HasConstructor,
        };
        var classes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in paths)
        {
            var name = Path.GetFileNameWithoutExtension(path);
            var extension = Path.GetExtension(path).ToLowerInvariant();
            if (extension is not (".cs" or ".vb") || !Regex.IsMatch(name, @"\A[A-Z][A-Za-z0-9]*\z")
                || reservedNames.Contains(name) || !classes.Add(name))
            {
                return Failure($"Choose a distinct class name and .cs or .vb extension for '{path}'.");
            }

            var code = extension == ".vb" ? implementation.VisualBasic(name) : implementation.CSharp(name);
            var destination = Path.GetFullPath(path);
            plan.Sources.Add(destination, code);
        }

        return plan;
    }

    private static ImplementationPlan Failure(string error)
    {
        return new ImplementationPlan { Error = error };
    }
}
