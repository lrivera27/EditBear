using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Text.RegularExpressions;

namespace EditBear.Refactoring;

public class AddUsingUseCase(TextReader input, MemberRelations relations)
{
    public Result<RefactoringPlan> Execute(RefactoringPlan plan, List<string> args, List<BindingCheck> checks)
    {
        try
        {
            var error = AddUsing(plan, args, checks);

            return Result<RefactoringPlan>.FromValidation(plan, error);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new Result<RefactoringPlan>.Failure(exception.Message);
        }
    }

    private string? AddUsing(RefactoringPlan plan, List<string> args, List<BindingCheck> checks)
    {
        foreach (var project in Directory.GetFiles(plan.Root, "*.csproj"))
        {
            var match = Regex.Match(File.ReadAllText(project), @"<\s*(ProjectReference|Compile)\b");
            if (match.Success)
            {
                return $"Unsupported {match.Groups[1].Value} project input.";
            }
        }

        var errors = plan.Compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        if (args is ["add-using", "--from-build"] && errors is [var current] && current.Location.SourceTree != null && MatchesLog(plan, current))
        {
            var token = current.Location.SourceTree.GetRoot().FindToken(current.Location.SourceSpan.Start);
            args = ["add-using", current.Location.SourceTree.FilePath, token.ValueText];
        }

        if (args.Count != 3 || errors.Count == 0 || plan.Tree(args[1]) is not SyntaxTree tree)
        {
            return "Expected a current missing type diagnostic.";
        }

        var name = args[2];
        if (!plan.Identifier(name))
        {
            return "Choose a valid bare type name.";
        }
        var root = tree.GetCompilationUnitRoot();
        var arities = new HashSet<int>();
        foreach (var diagnostic in errors)
        {
            var node = diagnostic.Location.SourceTree?.GetRoot().FindToken(diagnostic.Location.SourceSpan.Start).Parent;
            if (diagnostic.Id != "CS0246" || diagnostic.Location.SourceTree != tree || node is not SimpleNameSyntax missing ||
                missing.Identifier.ValueText != name || missing.Ancestors().Any(n => n is UsingDirectiveSyntax or QualifiedNameSyntax))
            {
                return "Choose a single missing bare type.";
            }

            arities.Add(missing.Arity);
        }

        var matches = Candidates(plan.Compilation.GlobalNamespace, name)
            .Where(t => arities.SetEquals([t.Arity]) && plan.Compilation.IsSymbolAccessibleWithin(t, plan.Compilation.Assembly))
            .Select(t => t.ContainingNamespace.ToDisplayString() + "." + name).Distinct().ToList();
        if (matches.Count != 1)
        {
            return $"Expected one accessible type. Matches: {string.Join(", ", matches)}";
        }

        var model = plan.Model(tree);
        foreach (var identifier in root.DescendantNodes().OfType<SimpleNameSyntax>())
        {
            var symbol = relations.Resolve(model, identifier);
            if (symbol != null)
            {
                checks.Add(new BindingCheck { Name = identifier, Symbol = symbol });
            }
        }

        var ns = matches[0][..^(name.Length + 1)];
        var import = $"using {ns};";
        var position = root.Usings.LastOrDefault()?.FullSpan.End ?? Header(root);
        var newline = plan.Newline(root);
        plan.Insert(root, position, import + newline);
        plan.Messages.Add(import);
        plan.Summary.Add($"added {import}");
        return null;
    }

    private int Header(CompilationUnitSyntax root)
    {
        foreach (var trivia in root.GetLeadingTrivia())
        {
            if (trivia.GetStructure() is DocumentationCommentTriviaSyntax)
            {
                return trivia.FullSpan.Start;
            }
        }

        return root.SpanStart;
    }

    private bool MatchesLog(RefactoringPlan plan, Diagnostic diagnostic)
    {
        var lines = input.ReadToEnd().Split('\n').Select(line => Regex.Replace(line.Trim(), @" \[.*?\]$", ""))
            .Where(line => line.Contains(": error ")).Distinct().ToList();
        var expected = diagnostic.ToString();
        var relative = Path.GetRelativePath(plan.Root, diagnostic.Location.GetLineSpan().Path);
        var local = relative + expected[diagnostic.Location.GetLineSpan().Path.Length..];
        return lines.Count == 1 && (lines[0] == expected || lines[0] == local);
    }

    private IEnumerable<INamedTypeSymbol> Candidates(INamespaceSymbol ns, string name)
    {
        return ns.GetTypeMembers(name).Concat(ns.GetNamespaceMembers().SelectMany(child => Candidates(child, name)));
    }
}
