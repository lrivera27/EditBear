using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class ResolveMissingTypeUseCase(TextReader input) : IUseCase<RefactoringStepRequest, ResolveMissingTypeResult>
{
    private const string Expected = "Expected a current missing type diagnostic.";

    public Result<ResolveMissingTypeResult> Execute(RefactoringStepRequest request)
    {
        var project = request.Project;
        string path;
        string name;
        List<Diagnostic> errors;

        try
        {
            // Reject project inputs that the in-memory compilation cannot reproduce
            var unsupported = UnsupportedProjectInput(project.Root);

            if (unsupported != null)
                return new Result<ResolveMissingTypeResult>.Failure(unsupported);

            // Collect the compiler errors before interpreting the requested import
            errors = project.Compilation
                .GetDiagnostics()
                .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
                .ToList();

            // Match a saved diagnostic only when the caller requested build input
            var fromBuild = request.Arguments is ["add-using", "--from-build"];
            var token = fromBuild ? FromBuild(project.Root, errors) : null;

            if (request.Arguments is [_, var file, var typeName])
            {
                path = file;
                name = typeName;
            }
            else if (token is { SyntaxTree: { } source } missing)
            {
                path = source.FilePath;
                name = missing.ValueText;
            }
            else
            {
                return new Result<ResolveMissingTypeResult>.Failure(Expected);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new Result<ResolveMissingTypeResult>.Failure(exception.Message);
        }

        // Require one bare name in one source file
        if (errors.Count == 0 || project.Tree(path) is not SyntaxTree tree)
            return new Result<ResolveMissingTypeResult>.Failure(Expected);

        if (!project.Identifier(name))
            return new Result<ResolveMissingTypeResult>.Failure("Choose a valid bare type name.");

        // Every error must refer to this type in the same file
        var arities = MissingArities(errors, tree, name);

        if (arities == null)
            return new Result<ResolveMissingTypeResult>.Failure("Choose a single missing bare type.");

        // Match the type name and generic arity across accessible namespaces
        var compilation = project.Compilation;
        var matches = Candidates(compilation.GlobalNamespace, name)
            .Where(type => arities.SetEquals([type.Arity]) && compilation.IsSymbolAccessibleWithin(type, compilation.Assembly))
            .Select(type => type.ContainingNamespace.ToDisplayString())
            .Distinct()
            .ToList();

        if (matches.Count != 1)
        {
            var candidates = matches.Select(space => $"{space}.{name}");

            return new Result<ResolveMissingTypeResult>.Failure($"Expected one accessible type. Matches: {string.Join(", ", candidates)}");
        }

        var result = new ResolveMissingTypeResult { Tree = tree, Namespace = matches[0] };

        return new Result<ResolveMissingTypeResult>.Success(result);
    }

    private string? UnsupportedProjectInput(string root)
    {
        foreach (var project in Directory.GetFiles(root, "*.csproj"))
        {
            var settings = File.ReadAllText(project);
            var match = Regex.Match(settings, @"<\s*(ProjectReference|Compile)\b");

            if (match.Success)
                return $"Unsupported {match.Groups[1].Value} project input.";
        }

        return null;
    }

    private SyntaxToken? FromBuild(string root, List<Diagnostic> errors)
    {
        if (errors is not [var current] || current.Location.SourceTree is not SyntaxTree tree)
            return null;

        var lines = input
            .ReadToEnd()
            .Split('\n')
            .Select(line =>
            {
                var message = line.Trim();

                return Regex.Replace(message, @" \[.*?\]$", "");
            })
            .Where(line => line.Contains(": error "))
            .Distinct()
            .ToList();
        var expected = current.ToString();
        var location = current.Location.GetLineSpan();
        var relative = Path.GetRelativePath(root, location.Path);
        var local = relative + expected[location.Path.Length..];

        if (lines is not [var line] || line != expected && line != local)
            return null;

        var token = tree
            .GetRoot()
            .FindToken(current.Location.SourceSpan.Start);

        return token;
    }

    private HashSet<int>? MissingArities(List<Diagnostic> errors, SyntaxTree tree, string name)
    {
        var arities = new HashSet<int>();

        foreach (var diagnostic in errors)
        {
            if (diagnostic.Id != "CS0246" || diagnostic.Location.SourceTree != tree)
                return null;

            var node = tree
                .GetRoot()
                .FindToken(diagnostic.Location.SourceSpan.Start).Parent;

            if (node is not SimpleNameSyntax missing || missing.Identifier.ValueText != name)
                return null;

            var qualified = missing
                .Ancestors()
                .Any(parent => parent is UsingDirectiveSyntax or QualifiedNameSyntax);

            if (qualified)
                return null;

            arities.Add(missing.Arity);
        }

        return arities;
    }

    private IEnumerable<INamedTypeSymbol> Candidates(INamespaceSymbol scope, string name)
    {
        var nested = scope
            .GetNamespaceMembers()
            .SelectMany(child => Candidates(child, name));

        return scope
            .GetTypeMembers(name)
            .Concat(nested);
    }
}
