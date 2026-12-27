using System.Xml.Linq;
using EditBear.Writing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Editing;

public class CheckEditProjectUseCase(EditCompilation metadata) : IUseCase<CheckEditProjectRequest, Unit>
{
    private const int MaxSymbols = 4;
    private const string Invalid = "Could not verify restored inputs. Use --reference Library.dll or see edit --help project-references.";

    public Result<Unit> Execute(CheckEditProjectRequest request)
    {
        try
        {
            // Add explicit imports to a private compilation input list
            var inputs = request.Libraries;
            var sources = SourcesWithImports(request.Project.Sources, inputs.Imports);

            // Reuse assembly references across the projects in this command
            var resolved = metadata.Resolve(sources, inputs);

            // Preserve original and proposed references for sibling projects
            var included = IncludeSiblings(inputs, resolved, request.Project.Changes);

            if (included is not Result<ProjectMetadata>.Success { Value: var libraries })
                return included.PropagateFailure<Unit>();

            // Check all reachable compilation branches against the same source snapshot
            var error = Verify(sources, libraries, request.Project.Strict);

            return Result<Unit>.FromValidation(Unit.Value, error);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or BadImageFormatException or System.Xml.XmlException)
        {
            return new Result<Unit>.Failure(exception.Message);
        }
    }

    private List<SourceChange> SourcesWithImports(List<SourceChange> sources, List<string> imports)
    {
        if (imports.Count == 0)
            return sources;

        var text = string.Join(Environment.NewLine, imports);
        var generated = new SourceChange { Path = "Imports.g.cs", Original = text, Text = text };

        return [.. sources, generated];
    }

    private Result<ProjectMetadata> IncludeSiblings(
        ProjectLibraries inputs,
        List<MetadataReference> resolved,
        List<SourceChange> changes)
    {
        var result = new ProjectMetadata { Current = [.. resolved], Original = [.. resolved] };
        var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary);

        foreach (var project in inputs.Siblings)
        {
            var settings = XDocument.Load(project);
            var directory = new FileInfo(project).Directory;
            var framework = settings
                .Descendants("TargetFramework")
                .FirstOrDefault()?.Value;
            var conditional = settings
                .Descendants()
                .Attributes("Condition")
                .Any();
            var hasReferences = settings
                .Descendants()
                .Any(element => element.Name == "ProjectReference" || element.Name == "PackageReference");

            var unsupportedOutput = settings
                .Descendants("OutputType")
                .Select(element => element.Value.Trim())
                .Any(kind => !kind.Equals("Library", StringComparison.OrdinalIgnoreCase));

            if (directory == null || hasReferences || conditional || unsupportedOutput || framework != inputs.Framework)
                return new Result<ProjectMetadata>.Failure(Invalid);

            var files = new ProjectFiles().ReadFiles(directory, changes);
            var trees = files.Select(f => CSharpSyntaxTree.ParseText(f.Text, path: f.Path));
            var old = files.Select(f => CSharpSyntaxTree.ParseText(f.Original ?? f.Text, path: f.Path));
            var name = Path.GetFileNameWithoutExtension(project);
            var frameworkOnly = new ProjectLibraries { Framework = inputs.Framework };
            var libraries = metadata.Resolve(files, frameworkOnly);
            var compilation = CSharpCompilation.Create(name, trees, libraries, options);
            var original = CSharpCompilation.Create(name, old, libraries, options);
            var error = compilation
                .GetDiagnostics()
                .FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);

            if (error != null)
                return new Result<ProjectMetadata>.Failure($"compiler error {error}");

            var currentReference = compilation.ToMetadataReference();
            var originalReference = original.ToMetadataReference();
            result.Current.Add(currentReference);
            result.Original.Add(originalReference);
        }

        return new Result<ProjectMetadata>.Success(result);
    }

    private string? Verify(List<SourceChange> files, ProjectMetadata metadata, bool strict)
    {
        var conditional = files
            .Where(f => f.Text.Contains('#'))
            .Select(f => CSharpSyntaxTree.ParseText(f.Text, path: f.Path))
            .ToList();
        var directives = conditional
            .SelectMany(Branches)
            .ToList();
        var symbols = directives
            .OfType<ConditionalDirectiveTriviaSyntax>()
            .SelectMany(d => d.Condition
                    .DescendantNodesAndSelf()
                    .OfType<IdentifierNameSyntax>())
            .Select(i => i.Identifier.ValueText)
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToList();

        if (symbols.Count > MaxSymbols)
            return "Cannot verify conditional compilation with more than four symbols.";

        var changed = files
            .Where(f => f.Text != f.Original)
            .Select(f => f.Path)
            .ToHashSet();
        var pending = directives
            .Where(d => changed.Contains(d.SyntaxTree.FilePath))
            .Select(Key)
            .ToHashSet();

        for (var mask = 0; mask < 1 << symbols.Count; mask++)
        {
            var active = symbols
                .Where((s, i) => (mask & 1 << i) != 0)
                .ToList();
            var options = new CSharpParseOptions(preprocessorSymbols: active);
            var trees = files
                .Select(f => CSharpSyntaxTree.ParseText(f.Text, options, f.Path))
                .ToList();
            var taken = trees
                .SelectMany(Branches)
                .Where(b => b.BranchTaken)
                .Select(Key);
            pending.ExceptWith(taken);
            var issue = Compare(files, trees, options, metadata, strict);

            if (issue != null)
                return symbols.Count == 0 ? issue : $"Failed compiler check during conditional compilation with {string.Join(", ", active)} defined. {issue}";
        }

        return pending.Count == 0 ? null : "Cannot verify conditional compilation. An edited branch is unreachable.";
    }

    private IEnumerable<BranchingDirectiveTriviaSyntax> Branches(SyntaxTree tree)
    {
        return tree
            .GetRoot()
            .DescendantTrivia()
            .Where(t => t.IsDirective)
            .Select(t => t.GetStructure())
            .OfType<BranchingDirectiveTriviaSyntax>();
    }

    private string Key(SyntaxNode node) => $"{node.SyntaxTree.FilePath}:{node.SpanStart}";

    private string? Compare(
        List<SourceChange> files,
        List<SyntaxTree> trees,
        CSharpParseOptions parseOptions,
        ProjectMetadata metadata,
        bool strict)
    {
        var syntax = trees
            .SelectMany(t => t.GetDiagnostics())
            .FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);

        if (syntax != null)
            return $"Invalid C# edit. syntax error {syntax}";

        var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true);
        var compilation = CSharpCompilation.Create("EditCheck", trees, metadata.Current, options);
        var diagnostics = new CompilerErrors();
        var errors = diagnostics.Ordered(compilation);

        if (errors.Count == 0)
            return null;

        if (strict)
            return $"compiler error {errors[0]}";

        var previous = compilation.WithReferences(metadata.Original);

        for (var i = 0; i < files.Count; i++)
        {
            var file = files[i];

            if (file.Text == file.Original || file.Original == null)
                continue;

            var old = CSharpSyntaxTree.ParseText(file.Original, parseOptions, file.Path);
            previous = previous.ReplaceSyntaxTree(trees[i], old);
        }

        return diagnostics.Compare(previous, errors);
    }
}
