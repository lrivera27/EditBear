using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear;

public class CompilerErrors
{
    private const int ReportLimit = 3;

    public List<Diagnostic> Ordered(CSharpCompilation compilation)
    {
        return compilation
            .GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .OrderBy(d => d.Location.SourceTree?.FilePath, StringComparer.OrdinalIgnoreCase)
            .ThenBy(d => d.Location.SourceSpan.Start)
            .ToList();
    }

    public string? Compare(CSharpCompilation original, List<Diagnostic> errors)
    {
        if (errors.Count == 0)
            return null;

        var previous = Ordered(original);
        var existing = previous
            .GroupBy(Identity)
            .ToDictionary(g => g.Key, g => g.Count());
        var missingImports = previous
            .Where(IsMissingImport)
            .Select(d => d.Location.SourceTree?.FilePath)
            .ToHashSet();
        var seen = new HashSet<string>();
        var messages = new List<string>();

        foreach (var error in errors)
        {
            var key = Identity(error);

            if (existing.GetValueOrDefault(key) > 0)
            {
                existing[key]--;

                continue;
            }

            var description = error.GetMessage();

            if (!seen.Add($"{error.Id}|{description}"))
                continue;

            var missingReference = error.Id == "CS0012" ||
                error.Id is "CS0103" or "CS0246" && missingImports.Contains(error.Location.SourceTree?.FilePath);
            var hint = missingReference ? " Supply --reference Library.dll for external types." : "";
            messages.Add($"New compiler error: {error}{hint}");

            if (messages.Count == ReportLimit)
                break;
        }

        return messages.Count == 0 ? null : string.Join(Environment.NewLine, messages);
    }

    private bool IsMissingImport(Diagnostic diagnostic)
    {
        if (diagnostic.Id is not ("CS0234" or "CS0246"))
            return false;

        var tree = diagnostic.Location.SourceTree;
        var node = tree
            ?.GetRoot()
            .FindNode(diagnostic.Location.SourceSpan);

        return node?.FirstAncestorOrSelf<UsingDirectiveSyntax>() != null;
    }

    private string Identity(Diagnostic diagnostic)
    {
        var tree = diagnostic.Location.SourceTree;
        var node = tree
            ?.GetRoot()
            .FindNode(diagnostic.Location.SourceSpan);
        var declarations = node
            ?.AncestorsAndSelf()
            .Select(Declaration)
            .OfType<string>() ?? [];

        return $"{tree?.FilePath}|{string.Join("/", declarations)}|{diagnostic.Id}|{diagnostic.GetMessage()}";
    }

    private string? Declaration(SyntaxNode node)
    {
        return node switch
        {
            BaseNamespaceDeclarationSyntax ns => ns.Name.ToString(),
            BaseTypeDeclarationSyntax type => type.Identifier.Text + (type as TypeDeclarationSyntax)?.TypeParameterList,
            MethodDeclarationSyntax method => $"{method.ExplicitInterfaceSpecifier}{method.Identifier}{method.TypeParameterList}{method.ParameterList}",
            ConstructorDeclarationSyntax constructor => constructor.Identifier.Text + constructor.ParameterList,
            LocalFunctionStatementSyntax local => $"{local.Identifier}{local.TypeParameterList}{local.ParameterList}",
            VariableDeclaratorSyntax variable => variable.Identifier.Text,
            PropertyDeclarationSyntax property => property.Identifier.Text,
            IndexerDeclarationSyntax indexer => "this" + indexer.ParameterList,
            AccessorDeclarationSyntax accessor => accessor.Keyword.Text,
            _ => null
        };
    }
}
