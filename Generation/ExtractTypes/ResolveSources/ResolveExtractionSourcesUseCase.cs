using EditBear.Writing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Generation;

public class ResolveExtractionSourcesUseCase(SourceWriter writer, GenerationRules rules)
    : IUseCase<List<ExtractionSource>, List<ExtractionSelection>>
{
    public Result<List<ExtractionSelection>> Execute(List<ExtractionSource> sources)
    {
        var selections = new List<ExtractionSelection>();
        var claimedPaths = new HashSet<string>(SourcePaths.Comparer);

        foreach (var source in sources)
        {
            // Read and validate one file at a time so later errors never mask an earlier conflict
            var document = ReadScope(source.Path);

            if (document is not Result<FileScopedNamespaceDeclarationSyntax>.Success { Value: var scope })
                return document.PropagateFailure<List<ExtractionSelection>>();

            // Resolve every requested name before checking any destination for this source
            var selection = SelectDeclarations(scope, source);

            if (selection is not Result<List<BaseTypeDeclarationSyntax>>.Success { Value: var declarations })
                return selection.PropagateFailure<List<ExtractionSelection>>();

            // An existing destination can be reused only once and never as its own source
            var path = Path.GetFullPath(source.Path);
            claimedPaths.Add(path);
            var targets = ResolveTargets(source, declarations, scope, claimedPaths);

            if (targets is not Result<ExtractionSelection>.Success { Value: var resolved })
                return targets.PropagateFailure<List<ExtractionSelection>>();

            var destinations = resolved.Targets.Select(target => Path.GetFullPath(target.Path));
            claimedPaths.UnionWith(destinations);
            selections.Add(resolved);
        }

        return new Result<List<ExtractionSelection>>.Success(selections);
    }

    private Result<FileScopedNamespaceDeclarationSyntax> ReadScope(string path)
    {
        string text;

        try
        {
            text = writer.Read(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new Result<FileScopedNamespaceDeclarationSyntax>.Failure(error.Message);
        }

        var tree = CSharpSyntaxTree.ParseText(text);
        var root = tree.GetCompilationUnitRoot();

        if (root.ContainsDiagnostics)
            return new Result<FileScopedNamespaceDeclarationSyntax>.Failure($"Unsupported syntax in {path}.");

        if (root.ContainsDirectives)
            return new Result<FileScopedNamespaceDeclarationSyntax>.Failure("Files containing preprocessor directives are unsupported.");

        if (root.Members is not [FileScopedNamespaceDeclarationSyntax scope])
            return new Result<FileScopedNamespaceDeclarationSyntax>.Failure("Expected a file-scoped namespace.");

        if (scope.Members.Any(member => member.Modifiers.Any(SyntaxKind.FileKeyword)))
            return new Result<FileScopedNamespaceDeclarationSyntax>.Failure("Cannot split a source containing file-local types.");

        return new Result<FileScopedNamespaceDeclarationSyntax>.Success(scope);
    }

    private Result<List<BaseTypeDeclarationSyntax>> SelectDeclarations(
        FileScopedNamespaceDeclarationSyntax scope,
        ExtractionSource source)
    {
        var types = scope.Members
            .OfType<BaseTypeDeclarationSyntax>()
            .ToList();
        var names = source.Names ?? AllTypeNames(types, source.Path);

        if (names.Count == 0)
            return new Result<List<BaseTypeDeclarationSyntax>>.Failure("No top-level classes or records to extract.");

        var unique = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);

        if (unique.Count != names.Count)
            return new Result<List<BaseTypeDeclarationSyntax>>.Failure("Found duplicate destination names.");

        var byName = types.ToLookup(type => type.Identifier.ValueText);
        var selected = new List<BaseTypeDeclarationSyntax>();

        foreach (var name in names)
        {
            var matches = byName[name].ToList();

            if (matches.Count > 1)
                return new Result<List<BaseTypeDeclarationSyntax>>.Failure($"Target {name} is ambiguous.");

            if (matches is not [var type] || !Eligible(type, source.Enums))
                return new Result<List<BaseTypeDeclarationSyntax>>.Failure($"Missing top-level declaration for {name}.");

            if (rules.Reserved(name))
                return new Result<List<BaseTypeDeclarationSyntax>>.Failure($"{name} is not a supported type file name.");

            if (type.Modifiers.Any(SyntaxKind.PartialKeyword))
                return new Result<List<BaseTypeDeclarationSyntax>>.Failure($"Cannot move partial declaration {name}.");

            selected.Add(type);
        }

        return new Result<List<BaseTypeDeclarationSyntax>>.Success(selected);
    }

    private List<string> AllTypeNames(List<BaseTypeDeclarationSyntax> types, string path)
    {
        var stem = Path.GetFileNameWithoutExtension(path);

        return types
            .Where(type => Eligible(type, false))
            .Select(type => type.Identifier.ValueText)
            .Where(name => name != stem)
            .ToList();
    }

    private bool Eligible(BaseTypeDeclarationSyntax type, bool enums) =>
        enums ? type is EnumDeclarationSyntax : type is ClassDeclarationSyntax or RecordDeclarationSyntax;

    private Result<ExtractionSelection> ResolveTargets(
        ExtractionSource source,
        List<BaseTypeDeclarationSyntax> declarations,
        FileScopedNamespaceDeclarationSyntax scope,
        IReadOnlySet<string> claimedPaths)
    {
        var text = scope.SyntaxTree
            .GetText()
            .ToString();
        var header = CopyHeader(scope, text);
        var directory = Path.GetDirectoryName(source.Path) ?? "";
        var folder = source.Enums ? Path.Combine(directory, "Types") : directory;
        var targets = new List<ExtractionTarget>();

        foreach (var declaration in declarations)
        {
            var destination = Path.Combine(folder, declaration.Identifier.ValueText + ".cs");
            var span = ExtractionSpan(declaration, source.Enums);

            if (source.Enums || !File.Exists(destination))
            {
                targets.Add(new ExtractionTarget { Path = destination, Span = span });

                continue;
            }

            var path = Path.GetFullPath(destination);
            var expected = header + declaration.ToFullString();
            var conflict = CheckReuse(path, expected, claimedPaths);

            if (conflict != null)
                return new Result<ExtractionSelection>.Failure(conflict);

            targets.Add(new ExtractionTarget { Path = path, Span = span, ExistingText = expected });
        }

        // Retain text and spans so the syntax tree can be released before the next file
        var selection = new ExtractionSelection
        {
            Path = source.Path,
            Text = text,
            Header = header,
            Enums = source.Enums,
            Targets = targets
        };

        return new Result<ExtractionSelection>.Success(selection);
    }

    private string CopyHeader(FileScopedNamespaceDeclarationSyntax scope, string text)
    {
        var root = scope.SyntaxTree.GetCompilationUnitRoot();
        var header = text[..scope.Members[0].FullSpan.Start];
        var omitted = root.Usings
            .Where(item => !item.GlobalKeyword.IsKind(SyntaxKind.None))
            .Cast<SyntaxNode>()
            .Concat(root.AttributeLists);

        foreach (var part in omitted.OrderByDescending(item => item.FullSpan.Start))
        {
            header = header.Remove(part.FullSpan.Start, part.FullSpan.Length);
        }

        return header;
    }

    private TextSpan ExtractionSpan(BaseTypeDeclarationSyntax declaration, bool enums)
    {
        if (!enums)
            return declaration.FullSpan;

        // Keep blank lines preceding an enum in the original file
        var leading = declaration
            .GetLeadingTrivia()
            .TakeWhile(item => item.IsKind(SyntaxKind.EndOfLineTrivia))
            .Sum(item => item.FullSpan.Length);
        var start = declaration.FullSpan.Start + leading;

        return TextSpan.FromBounds(start, declaration.FullSpan.End);
    }

    private string? CheckReuse(string path, string expected, IReadOnlySet<string> claimedPaths)
    {
        var conflict = $"'{path}' conflicts with the requested extraction.";

        if (claimedPaths.Contains(path))
            return conflict;

        try
        {
            if (new FileInfo(path).LinkTarget != null)
                return conflict;

            return writer.Read(path) == expected ? null : conflict;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return error.Message;
        }
    }
}
