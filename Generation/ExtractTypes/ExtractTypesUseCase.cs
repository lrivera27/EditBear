using EditBear.Writing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Generation;

public class ExtractTypesUseCase(SourceWriter writer, GenerationRules rules) : IUseCase<ExtractTypesRequest, GenerationPlan>
{
    private const string MissingNamespace = "Expected a file-scoped namespace.";

    public Result<GenerationPlan> Execute(ExtractTypesRequest request)
    {
        var plan = new GenerationPlan();

        try
        {
            var error = Plan(request, plan);

            return Result<GenerationPlan>.FromValidation(plan, error);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new Result<GenerationPlan>.Failure(exception.Message);
        }
    }

    private string? Plan(ExtractTypesRequest request, GenerationPlan plan)
    {
        foreach (var source in request.Sources)
        {
            var document = ReadAndValidateSource(source.Path);
            if (document.Scope == null)
            {
                return document.Error ?? MissingNamespace;
            }

            var selection = SelectDeclarations(document.Scope, source, request.Enums);
            if (selection.Error != null)
            {
                return selection.Error;
            }

            var remaining = PlanRemainingSource(document, selection.Declarations, request.Enums);
            plan.Changes.Add(remaining);

            var header = CopyHeader(document.Scope, document.Text);
            var conflict = PlanDestinations(document, header, selection.Declarations, request.Enums, plan);
            if (conflict != null)
            {
                return conflict;
            }
        }

        plan.Action = DescribeExtraction(plan, request.Enums);
        return null;
    }

    private ReadExtractionSourceResult ReadAndValidateSource(string path)
    {
        var text = writer.Read(path);
        var tree = CSharpSyntaxTree.ParseText(text);
        var root = tree.GetCompilationUnitRoot();
        if (root.ContainsDiagnostics)
        {
            return new() { Error = $"Unsupported syntax in {path}." };
        }

        if (root.ContainsDirectives)
        {
            return new() { Error = "Files containing preprocessor directives are unsupported." };
        }

        if (root.Members is not [FileScopedNamespaceDeclarationSyntax scope])
        {
            return new() { Error = MissingNamespace };
        }

        if (scope.Members.Any(x => x.Modifiers.Any(SyntaxKind.FileKeyword)))
        {
            return new() { Error = "Cannot split a source containing file-local types." };
        }

        return new() { Path = path, Text = text, Scope = scope };
    }

    private ExtractionSelection SelectDeclarations(
        FileScopedNamespaceDeclarationSyntax scope,
        ExtractionSource source,
        bool enums)
    {
        var types = scope.Members.OfType<BaseTypeDeclarationSyntax>().ToList();
        var stem = Path.GetFileNameWithoutExtension(source.Path);
        var names = source.Names ?? types.Where(x => x is ClassDeclarationSyntax or RecordDeclarationSyntax)
            .Select(x => x.Identifier.ValueText).Where(name => name != stem).ToList();
        if (names.Count == 0)
        {
            return new() { Error = "No top-level classes or records to extract." };
        }

        if (names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Count)
        {
            return new() { Error = "Found duplicate destination names." };
        }

        var selected = new List<BaseTypeDeclarationSyntax>();
        foreach (var name in names)
        {
            var matches = types.Where(x => x.Identifier.ValueText == name).ToList();
            if (matches.Count > 1)
            {
                return new() { Error = $"Target {name} is ambiguous." };
            }

            if (matches.Count == 0 || !Eligible(matches[0], enums))
            {
                return new() { Error = $"Missing top-level declaration for {name}." };
            }

            if (rules.Reserved(name))
            {
                return new() { Error = $"{name} is not a supported type file name." };
            }

            if (matches[0].Modifiers.Any(SyntaxKind.PartialKeyword))
            {
                return new() { Error = $"Cannot move partial declaration {name}." };
            }

            selected.Add(matches[0]);
        }

        return new() { Declarations = selected };
    }

    private SourceChange PlanRemainingSource(
        ReadExtractionSourceResult document,
        List<BaseTypeDeclarationSyntax> selected,
        bool enums)
    {
        var remaining = document.Text;
        foreach (var type in selected.OrderByDescending(x => x.FullSpan.Start))
        {
            var start = type.FullSpan.Start;
            if (enums)
            {
                var trivia = type.GetLeadingTrivia().TakeWhile(item => item.IsKind(SyntaxKind.EndOfLineTrivia));
                start += trivia.Sum(item => item.FullSpan.Length);
            }

            remaining = remaining.Remove(start, type.FullSpan.End - start);
        }

        return new SourceChange { Path = document.Path, Original = document.Text, Text = remaining };
    }

    private string? PlanDestinations(
        ReadExtractionSourceResult document,
        string header,
        List<BaseTypeDeclarationSyntax> selected,
        bool enums,
        GenerationPlan plan)
    {
        var directory = Path.GetDirectoryName(document.Path) ?? "";
        var folder = enums ? Path.Combine(directory, "Types") : directory;
        foreach (var type in selected)
        {
            var destination = Path.Combine(folder, type.Identifier.ValueText + ".cs");
            var text = RenderDeclaration(type, header, document.Text, enums);
            var fullPath = Path.GetFullPath(destination);
            if (!File.Exists(destination) || enums)
            {
                plan.Changes.Add(new SourceChange { Path = destination, Text = text, EncodingSource = document.Path });
                continue;
            }

            var conflict = CheckExisting(plan, fullPath, text);
            if (conflict != null)
            {
                return conflict;
            }
        }

        return null;
    }

    private string RenderDeclaration(BaseTypeDeclarationSyntax type, string header, string source, bool enums)
    {
        var declaration = type.ToFullString();
        if (!enums)
        {
            return header + declaration;
        }

        var newline = rules.Newline(source);
        return header.TrimEnd() + newline + newline + declaration.TrimStart('\r', '\n');
    }

    private string DescribeExtraction(GenerationPlan plan, bool enums)
    {
        var noun = enums ? "enum" : "type";
        var count = plan.Changes.Count(x => x.Original == null) + plan.Reused.Count;
        return count == 1 ? $"extracted 1 {noun}" : $"extracted {count} {noun}s";
    }

    private string? CheckExisting(GenerationPlan plan, string path, string text)
    {
        var isSource = plan.Changes.Any(change => Path.GetFullPath(change.Path).Equals(path, StringComparison.OrdinalIgnoreCase));
        if (isSource || new FileInfo(path).LinkTarget != null || writer.Read(path) != text || !plan.Reused.TryAdd(path, text))
        {
            return $"'{path}' conflicts with the requested extraction.";
        }

        return null;
    }

    private bool Eligible(BaseTypeDeclarationSyntax type, bool enums) =>
        enums ? type is EnumDeclarationSyntax : type is ClassDeclarationSyntax or RecordDeclarationSyntax;

    private string CopyHeader(FileScopedNamespaceDeclarationSyntax scope, string source)
    {
        var root = scope.SyntaxTree.GetCompilationUnitRoot();
        var header = source[..scope.Members[0].FullSpan.Start];
        var omitted = root.Usings.Where(x => !x.GlobalKeyword.IsKind(SyntaxKind.None))
            .Cast<SyntaxNode>().Concat(root.AttributeLists);
        foreach (var part in omitted.OrderByDescending(x => x.FullSpan.Start))
        {
            header = header.Remove(part.FullSpan.Start, part.FullSpan.Length);
        }

        return header;
    }
}
