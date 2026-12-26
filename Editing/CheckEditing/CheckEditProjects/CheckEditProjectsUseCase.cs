using EditBear.Writing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Text.RegularExpressions;

namespace EditBear.Editing;

public class CheckEditProjectsUseCase(List<string> references) : IUseCase<CheckEditProjectsRequest, Unit>
{
    private const int MaxSymbols = 4;
    private const string Imports = "global using System; global using System.IO; global using System.Linq; global using System.Collections.Generic; global using System.Threading; global using System.Threading.Tasks; global using System.Net.Http;";

    public Result<Unit> Execute(CheckEditProjectsRequest request)
    {
        // Reuse metadata while checking each project in first-use order
        var metadata = new CompilationReferences();

        foreach (var project in request.Projects)
        {
            // Compile one project at a time so later read errors cannot hide earlier diagnostics
            var error = CheckProject(project, request.Changes, metadata);

            if (error != null)
                return new Result<Unit>.Failure(error);
        }

        return new Result<Unit>.Success(Unit.Value);
    }

    private string? CheckProject(EditProject target, List<SourceChange> changes, CompilationReferences metadata)
    {
        var project = target.Project;

        try
        {
            var sources = new ProjectFiles().ReadFiles(target.Directory, changes, target.Targets);
            var options = project == null ? "" : File.ReadAllText(project);

            if (Regex.IsMatch(options, @"<ImplicitUsings>\s*(?:enable|true)\s*</ImplicitUsings>", RegexOptions.IgnoreCase))
                sources.Add(new SourceChange { Path = "ImplicitUsings.g.cs", Original = Imports, Text = Imports });

            var restored = new RestoredReferences();
            var loaded = restored.Read(target, references);

            if (loaded is not Result<ProjectLibraries>.Success { Value: var inputs })
                return loaded.PropagateFailure<Unit>().Error;

            if (inputs.Imports.Count > 0)
            {
                var imports = string.Join(Environment.NewLine, inputs.Imports);
                sources.Add(new SourceChange { Path = "Imports.g.cs", Original = imports, Text = imports });
            }

            var resolved = metadata.Resolve(sources, inputs.Libraries, inputs.Framework);
            var included = restored.IncludeSiblings(inputs, resolved, changes);

            if (included is not Result<ProjectMetadata>.Success { Value: var libraries })
                return included.PropagateFailure<Unit>().Error;

            return Verify(sources, libraries, target.RequireRestoredReferences);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or BadImageFormatException
            or System.Xml.XmlException or System.Text.Json.JsonException)
        {
            return exception.Message;
        }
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
