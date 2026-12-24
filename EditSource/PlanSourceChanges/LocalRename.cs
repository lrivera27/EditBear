using System.Runtime.ExceptionServices;
using EditBear.FileEdits;
using EditBear.Refactor;
using EditBear.ResolveSymbol;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.EditSource;

internal class LocalRename(SyntaxTree tree, List<SourceChange> group, int start = 0)
{
    private readonly SourceChanges _edits = new();
    private readonly List<string> _names = [];

    public int NextChangeIndex => start + group.Count;
    public string CollectionError { get; private set; } = string.Empty;

    public static string Plan(RefactorProject project, List<LocalRename> files)
    {
        // Local scopes in distinct methods cannot share declarations or captures
        var original = project.Snapshot;
        original.PrepareDeclarations(files.Count);
        var failures = SourceFiles.AnalyzeInParallel(files.Count, index =>
        {
            var file = files[index];
            file.CollectionError = file.Collect(original);
        });

        var edits = new SourceChanges();
        var names = new List<string>();
        for (var index = 0; index < files.Count; index++)
        {
            if (failures[index] is { } failure)
            {
                ExceptionDispatchInfo.Throw(failure);
            }

            var file = files[index];
            if (file.CollectionError.Length > 0)
            {
                return file.CollectionError;
            }

            var changes = file._edits.Files.Single();
            edits.Files.Add(changes.Key, changes.Value);
            names.AddRange(file._names);
        }

        var changeError = project.Change(edits);
        if (changeError.Length > 0)
        {
            return changeError;
        }

        return BindingCheck.Verify(original, project, edits, names);
    }

    private string Collect(CompilationSnapshot original)
    {
        var methods = new MethodSelection(isVisualBasic: false);
        var root = tree.GetCompilationUnitRoot();
        var selected = methods.Select(root, group);
        var targets = selected.ToLookup(item => item.Value, item => (MethodDeclarationSyntax)item.Key);
        var model = original.GetSemanticModel(tree);
        for (var index = 0; index < group.Count; index++)
        {
            var change = group[index];
            var matches = targets[change].ToList();
            var error = PlanMatches(model, root, change, matches, _edits);
            if (error.Length > 0)
            {
                return $"'{tree.FilePath}': {change.ChangeLabel(start + index)} --rename in '{change.Scope}'. {error}";
            }

            _names.Add(change.Find);
            _names.Add(change.Text);
        }

        return string.Empty;
    }

    private static string PlanMatches(
        SemanticModel model,
        CompilationUnitSyntax root,
        SourceChange change,
        List<MethodDeclarationSyntax> matches,
        SourceChanges edits)
    {
        if (!change.HasPattern && matches.Count != 1)
        {
            // Preserve exact selector diagnostics, including overload suggestions
            var lookup = CSharpMethod.Find(root, change.Scope);
            return lookup.Error.Length > 0 ? lookup.Error : "Choose one unambiguous method.";
        }

        var error = MethodSelection.PatternError(change, matches.Count);
        if (error != null)
        {
            return error;
        }

        foreach (var target in matches)
        {
            var failure = PlanMethod(model, target, change, edits);
            if (failure.Length > 0)
            {
                return change.HasPattern ? $"Method {MethodSelection.Location(target)}. {failure}" : failure;
            }
        }

        if (change.HasPattern)
        {
            change.MatchedMethods = matches.Select(MethodSelection.Location).ToList();
        }

        return string.Empty;
    }

    private static string PlanMethod(
        SemanticModel model,
        MethodDeclarationSyntax method,
        SourceChange change,
        SourceChanges changes)
    {
        if (method.Body == null && method.ExpressionBody == null)
        {
            return $"Method '{change.Scope}' has no body.";
        }

        if (model.GetDiagnostics(method.Span).Any(item => item.Severity == DiagnosticSeverity.Error))
        {
            return "Fix the method's compiler errors before renaming a local.";
        }

        if (!CSharpRefactor.IsUnusedName(method, change.Text))
        {
            return "Choose a valid local name unused in the method.";
        }

        var declarations = method.DescendantNodes().Where(node => node is VariableDeclaratorSyntax or ForEachStatementSyntax
            or SingleVariableDesignationSyntax or CatchDeclarationSyntax)
            .Select(node => model.GetDeclaredSymbol(node)).OfType<ILocalSymbol>()
            .Where(local => local.Name == change.Find).ToList();
        if (declarations is not [var local] || local.Locations is not [var location])
        {
            return $"Choose one unambiguous local named '{change.Find}' in '{change.Scope}'.";
        }

        changes.Add(method.SyntaxTree, location.SourceSpan, change.Text);
        foreach (var name in method.DescendantNodes().OfType<IdentifierNameSyntax>())
        {
            if (name.Identifier.ValueText != change.Find)
            {
                continue;
            }

            var symbol = model.GetSymbolInfo(name).Symbol;
            if (symbol == null)
            {
                return $"Review unresolved reference to '{change.Find}'.";
            }

            if (!SymbolEqualityComparer.Default.Equals(symbol, local))
            {
                continue;
            }

            if (name.Parent is AnonymousObjectMemberDeclaratorSyntax { NameEquals: null }
                or ArgumentSyntax { NameColon: null, Parent: TupleExpressionSyntax }
                || name.Ancestors().OfType<InvocationExpressionSyntax>().Any(call => call.Expression.ToString() == "nameof"))
            {
                return "Review inferred names and nameof before renaming a local.";
            }

            changes.Replace(name.Identifier, change.Text);
        }

        return string.Empty;
    }
}
