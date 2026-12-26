using EditBear.Writing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Text.RegularExpressions;

namespace EditBear.Editing;

public class CheckEditingUseCase(List<string> references)
{
    private const int MaxSymbols = 4;
    private const string Imports = "global using System; global using System.IO; global using System.Linq; global using System.Collections.Generic; global using System.Threading; global using System.Threading.Tasks; global using System.Net.Http;";

    public Result<List<SourceChange>> Execute(EditingRequest request, List<SourceChange> changes)
    {
        try
        {
            var error = Check(request, changes);

            return error == null ? new Result<List<SourceChange>>.Success(changes) : new Result<List<SourceChange>>.Failure(error);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or BadImageFormatException
            or System.Xml.XmlException or System.Text.Json.JsonException)
        {
            return new Result<List<SourceChange>>.Failure(exception.Message);
        }
    }

    private string? Check(EditingRequest request, List<SourceChange> changes)
    {
        if (request.Format)
        {
            var error = new FormattingCheck().Validate(changes);
            if (error != null)
            {
                return error;
            }

            request.Messages.Add("Checked changed XML doc gaps and C# block spacing.");
        }

        var targets = changes.Where(c => request.CheckedPaths.Contains(c.Path)).ToList();
        var groups = targets.GroupBy(c => ProjectScope.Find(c.Path) ?? new FileInfo(c.Path).DirectoryName, StringComparer.OrdinalIgnoreCase).ToList();
        if (request.ProjectReferences && (references.Count != 0 || groups.Count != 1))
        {
            return "Use --project-references for one project without --reference.";
        }

        if (targets.Count == 0)
        {
            return null;
        }

        var metadata = new CompilationReferences();
        foreach (var group in groups)
        {
            var project = ProjectScope.Find(group.First().Path);
            var directory = new FileInfo(project ?? group.First().Path).Directory;
            if (directory == null)
            {
                return "Missing source folder.";
            }

            var sources = new ProjectFiles().ReadFiles(directory, changes);
            var options = project == null ? "" : File.ReadAllText(project);
            if (Regex.IsMatch(options, @"<ImplicitUsings>\s*(?:enable|true)\s*</ImplicitUsings>", RegexOptions.IgnoreCase))
            {
                sources.Add(new SourceChange { Path = "ImplicitUsings.g.cs", Original = Imports, Text = Imports });
            }

            var libraries = new List<string>(references);
            var restored = new RestoredReferences();
            if (request.ProjectReferences && project == null)
            {
                return "Expected one project for --project-references.";
            }

            if (project != null && references.Count == 0)
            {
                var failure = restored.Read(project, libraries, request.ProjectReferences);
                if (failure != null)
                {
                    return failure;
                }
            }

            if (restored.Imports.Count > 0)
            {
                var imports = string.Join(Environment.NewLine, restored.Imports);
                sources.Add(new SourceChange { Path = "Imports.g.cs", Original = imports, Text = imports });
            }

            var resolved = metadata.Resolve(sources, libraries, restored.Framework);
            var original = resolved.ToList();
            var invalid = restored.IncludeSiblings(resolved, changes, original);
            if (invalid != null)
            {
                return invalid;
            }

            var error = Verify(sources, resolved, original, request.ProjectReferences);
            if (error != null)
            {
                return error;
            }
        }

        return null;
    }

    private string? Verify(
        List<SourceChange> files,
        List<MetadataReference> metadata,
        List<MetadataReference> baseline,
        bool strict)
    {
        var conditional = files.Where(f => f.Text.Contains('#')).Select(f => CSharpSyntaxTree.ParseText(f.Text, path: f.Path)).ToList();
        var directives = conditional.SelectMany(Branches).ToList();
        var symbols = directives.OfType<ConditionalDirectiveTriviaSyntax>()
            .SelectMany(d => d.Condition.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>())
            .Select(i => i.Identifier.ValueText).Distinct().Order(StringComparer.Ordinal).ToList();
        if (symbols.Count > MaxSymbols)
        {
            return "Cannot verify conditional compilation with more than four symbols.";
        }

        var changed = files.Where(f => f.Text != f.Original).Select(f => f.Path).ToHashSet();
        var pending = directives.Where(d => changed.Contains(d.SyntaxTree.FilePath)).Select(Key).ToHashSet();
        for (var mask = 0; mask < 1 << symbols.Count; mask++)
        {
            var active = symbols.Where((s, i) => (mask & 1 << i) != 0).ToList();
            var options = new CSharpParseOptions(preprocessorSymbols: active);
            var trees = files.Select(f => CSharpSyntaxTree.ParseText(f.Text, options, f.Path)).ToList();
            var taken = trees.SelectMany(Branches).Where(b => b.BranchTaken).Select(Key);
            pending.ExceptWith(taken);
            var issue = Compare(files, trees, metadata, baseline, strict);
            if (issue != null)
            {
                return symbols.Count == 0 ? issue : $"Failed compiler check during conditional compilation with {string.Join(", ", active)} defined. {issue}";
            }
        }

        return pending.Count == 0 ? null : "Cannot verify conditional compilation. An edited branch is unreachable.";
    }

    private IEnumerable<BranchingDirectiveTriviaSyntax> Branches(SyntaxTree tree)
    {
        return tree.GetRoot().DescendantTrivia().Where(t => t.IsDirective)
            .Select(t => t.GetStructure()).OfType<BranchingDirectiveTriviaSyntax>();
    }

    private string Key(SyntaxNode node) => $"{node.SyntaxTree.FilePath}:{node.SpanStart}";

    private string? Compare(
        List<SourceChange> files,
        List<SyntaxTree> trees,
        List<MetadataReference> metadata,
        List<MetadataReference> baseline,
        bool strict)
    {
        var syntax = trees.SelectMany(t => t.GetDiagnostics()).FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
        if (syntax != null)
        {
            return $"Invalid C# edit. syntax error {syntax}";
        }

        var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true);
        var compilation = CSharpCompilation.Create("EditCheck", trees, metadata, options);
        var diagnostics = new CompilerErrors();
        var errors = diagnostics.Ordered(compilation);
        if (errors.Count == 0)
        {
            return null;
        }

        if (strict)
        {
            return $"compiler error {errors[0]}";
        }

        var previous = compilation.WithReferences(baseline);
        for (var i = 0; i < files.Count; i++)
        {
            var file = files[i];
            if (file.Text == file.Original || file.Original == null)
            {
                continue;
            }

            var old = CSharpSyntaxTree.ParseText(file.Original, (CSharpParseOptions)trees[i].Options, file.Path);
            previous = previous.ReplaceSyntaxTree(trees[i], old);
        }

        return diagnostics.Compare(previous, errors);
    }
}
