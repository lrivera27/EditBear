using System.Text;
using EditBear.FileEdits;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.ExtractTypes;

internal class CSharpTypeExtractor
{
    public SourceEditContent Plan(string source, FileExtractionRequest request)
    {
        var root = CSharpSyntaxTree.ParseText(source).GetCompilationUnitRoot();
        var syntaxError = root.GetDiagnostics().FirstOrDefault(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error);
        if (syntaxError is not null)
        {
            return Failure($"Fix the C# syntax error before extracting types. {syntaxError}");
        }

        if (root.ContainsDirectives)
        {
            return Failure("Type extraction requires a source file without preprocessor directives.");
        }

        if (root.Members.Count != 1 || root.Members[0] is not FileScopedNamespaceDeclarationSyntax scope)
        {
            return Failure("Type extraction requires a single file-scoped namespace.");
        }

        var hasFileLocalTypes = scope.Members.Any(member => member.Modifiers.Any(SyntaxKind.FileKeyword));
        if (hasFileLocalTypes)
        {
            return Failure("Type extraction requires a source file without file-local types.");
        }

        var names = request.DiscoverNames ? DiscoverTypes(scope, request.SourcePath) : request.Names;
        if (request.DiscoverNames && names.Count == 0)
        {
            return Failure("No top-level classes or records need a separate file.");
        }

        var requestedNames = names.ToHashSet(StringComparer.Ordinal);
        var selected = new Dictionary<string, MemberDeclarationSyntax>(StringComparer.Ordinal);
        foreach (var member in scope.Members)
        {
            var name = member switch
            {
                BaseTypeDeclarationSyntax type => type.Identifier.ValueText,
                DelegateDeclarationSyntax type => type.Identifier.ValueText,
                _ => string.Empty,
            };
            if (requestedNames.Contains(name) && !selected.TryAdd(name, member))
            {
                return Failure($"'{name}' is ambiguous. More than one top-level type has that name.");
            }
        }

        foreach (var name in names)
        {
            if (!selected.TryGetValue(name, out var declaration)
                || declaration is not (ClassDeclarationSyntax or RecordDeclarationSyntax))
            {
                return Failure($"Could not find a top-level class or record named '{name}'.");
            }

            if (declaration.Modifiers.Any(SyntaxKind.PartialKeyword))
            {
                return Failure($"'{name}' is partial. Type extraction supports non-partial classes and records.");
            }
        }

        var header = CopyHeader(source, root, scope);
        return SplitSource(source, header, selected);
    }

    private static List<string> DiscoverTypes(FileScopedNamespaceDeclarationSyntax scope, string path)
    {
        var sourceName = Path.GetFileNameWithoutExtension(path);
        return scope.Members.OfType<TypeDeclarationSyntax>()
            .Where(type => type is ClassDeclarationSyntax or RecordDeclarationSyntax)
            .Select(type => type.Identifier.ValueText)
            .Where(name => !string.Equals(name, sourceName, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    private static SourceEditContent SplitSource(
        string source,
        string header,
        Dictionary<string, MemberDeclarationSyntax> selected)
    {
        var lineBreak = "\n";
        var firstLineFeed = source.IndexOf('\n');
        if (firstLineFeed > 0 && source[firstLineFeed - 1] == '\r')
        {
            lineBreak = "\r\n";
        }

        var result = new SourceEditContent();
        foreach (var entry in selected)
        {
            var span = entry.Value.FullSpan;
            var declarationSource = source[span.Start..span.End].Trim('\r', '\n');
            result.Sources.Add(entry.Key, header + lineBreak + lineBreak + declarationSource + lineBreak);
        }

        var remaining = new StringBuilder(source);
        foreach (var declaration in selected.Values.OrderByDescending(declaration => declaration.FullSpan.Start))
        {
            var span = declaration.FullSpan;
            remaining.Remove(span.Start, span.Length);
        }

        result.RemainingSource = remaining.ToString();
        return result;
    }

    private static string CopyHeader(
        string source,
        CompilationUnitSyntax root,
        FileScopedNamespaceDeclarationSyntax scope)
    {
        var headerEnd = scope.Usings.LastOrDefault()?.FullSpan.End
            ?? scope.Externs.LastOrDefault()?.FullSpan.End
            ?? scope.SemicolonToken.FullSpan.End;
        var header = new StringBuilder(source[..headerEnd]);

        // Global usings and assembly or module attributes already apply across the compilation
        var globalUsings = root.Usings.Where(directive => directive.GlobalKeyword.RawKind != 0);
        var compilationWideDeclarations = globalUsings.Cast<SyntaxNode>().Concat(root.AttributeLists);
        foreach (var declaration in compilationWideDeclarations.OrderByDescending(declaration => declaration.SpanStart))
        {
            header.Remove(declaration.SpanStart, declaration.FullSpan.End - declaration.SpanStart);
        }

        return header.ToString().TrimEnd();
    }

    private static SourceEditContent Failure(string error)
    {
        return new SourceEditContent { Error = error };
    }
}
