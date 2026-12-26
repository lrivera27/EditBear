using EditBear.Writing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Movement;

public class PlanCallerUpdatesUseCase(MethodInsertion insertion) : IUseCase<PlanCallerUpdatesRequest, PlanCallerUpdatesResult>
{
    public Result<PlanCallerUpdatesResult> Execute(PlanCallerUpdatesRequest request)
    {
        var destination = request.Selection.Destination;
        var method = request.Selection.Methods.Single();
        var project = request.Project;

        // Qualify calls for the destination namespace
        var owner = OwnerName(destination, project.Method);

        // Plan each file against the original compilation, destination first and source last
        var changes = new List<SourceChange>();
        var callNamePositions = new Dictionary<SyntaxTree, List<int>>();
        var updated = project.Compilation;
        var trees = updated.SyntaxTrees.OrderBy(tree => tree == destination.SyntaxTree ? 0 : tree == method.SyntaxTree ? 2 : 1);

        foreach (var tree in trees)
        {
            var model = project.Compilation.GetSemanticModel(tree);
            var calls = UpdateCalls(model, project.Method, owner);

            if (calls is not Result<List<TextChange>>.Success { Value: var replacements })
                return calls.PropagateFailure<PlanCallerUpdatesResult>();

            var edits = IncludeDeclaration(tree, request, replacements);

            if (edits.Count == 0)
                continue;

            var replacement = Replace(tree, edits);
            var original = tree.ToString();
            var text = replacement.ToString();

            if (original != text)
                changes.Add(new SourceChange { Path = tree.FilePath, Original = original, Text = text });

            if (replacements.Count > 0)
            {
                var positions = RewrittenCallPositions(edits, replacements);
                callNamePositions.Add(replacement, positions);
            }

            updated = updated.ReplaceSyntaxTree(tree, replacement);
        }

        // Identify the destination class for the final binding check
        var result = new PlanCallerUpdatesResult
        {
            Compilation = updated,
            Changes = changes,
            CallNamePositions = callNamePositions,
            DestinationPath = destination.SyntaxTree.FilePath,
            DestinationClass = destination.Identifier.Text
        };

        return new Result<PlanCallerUpdatesResult>.Success(result);
    }

    private string OwnerName(ClassDeclarationSyntax destination, IMethodSymbol method)
    {
        var name = destination.Identifier.Text;
        var space = destination.NamespaceName();
        var original = method.ContainingNamespace.IsGlobalNamespace ? "" : method.ContainingNamespace.ToDisplayString();

        if (space == original)
            return name;

        return space == "" ? $"global::{name}" : $"global::{space}.{name}";
    }

    private Result<List<TextChange>> UpdateCalls(SemanticModel model, IMethodSymbol selected, string owner)
    {
        var changes = new List<TextChange>();
        var root = model.SyntaxTree.GetRoot();
        var names = root
            .DescendantNodes()
            .OfType<SimpleNameSyntax>()
            .Where(item => item.Identifier.ValueText == selected.Name);

        foreach (var name in names)
        {
            var info = model.GetSymbolInfo(name);
            var expression = CallExpression(name);
            var call = DirectCall(expression);
            var candidates = info.CandidateSymbols.Any(symbol => SymbolEqualityComparer.Default.Equals(symbol.OriginalDefinition, selected));

            if (candidates)
            {
                var dynamicCall = call != null && model.GetTypeInfo(call).Type?.TypeKind == TypeKind.Dynamic;
                var message = dynamicCall ? "Cannot update dynamic calls." : "Cannot update ambiguous references.";

                return new Result<List<TextChange>>.Failure(message);
            }

            if (!SymbolEqualityComparer.Default.Equals(info.Symbol?.OriginalDefinition, selected))
                continue;

            if (call == null || InsideMethod(name, selected))
                return new Result<List<TextChange>>.Failure("Only direct external calls are supported.");

            var span = TextSpan.FromBounds(expression.SpanStart, name.SpanStart);
            var prefix = root.SyntaxTree
                .GetText()
                .ToString(span);

            if (prefix.Contains('/'))
                return new Result<List<TextChange>>.Failure("Cannot replace a comment inside a qualifier.");

            changes.Add(new TextChange(span, owner + "."));
        }

        return new Result<List<TextChange>>.Success(changes);
    }

    private ExpressionSyntax CallExpression(SimpleNameSyntax name)
    {
        return name.Parent is MemberAccessExpressionSyntax access && access.Name == name ? access : name;
    }

    private InvocationExpressionSyntax? DirectCall(ExpressionSyntax expression)
    {
        return expression.Parent is InvocationExpressionSyntax call && call.Expression == expression ? call : null;
    }

    private bool InsideMethod(SimpleNameSyntax name, IMethodSymbol selected)
    {
        var declaration = selected.DeclaringSyntaxReferences[0].GetSyntax();

        return name
            .Ancestors()
            .OfType<MethodDeclarationSyntax>()
            .Any(item => item == declaration);
    }

    private List<TextChange> IncludeDeclaration(SyntaxTree tree, PlanCallerUpdatesRequest request, List<TextChange> calls)
    {
        var selection = request.Selection;
        var method = selection.Methods.Single();

        if (tree == method.SyntaxTree)
            return [.. calls, new TextChange(method.FullSpan, "")];

        if (tree != selection.Destination.SyntaxTree)
            return calls;

        var space = selection.Destination.NamespaceName();
        var prefix = RequiredImports(tree, request.Project.Imports, space);
        var start = new TextSpan(0, 0);
        var insert = insertion.Create(selection);

        return [.. calls, new TextChange(start, prefix), insert];
    }

    private string RequiredImports(SyntaxTree tree, HashSet<string> imports, string space)
    {
        var existing = tree
            .GetRoot()
            .DescendantNodes()
            .OfType<UsingDirectiveSyntax>()
            .Where(item => item.Alias == null)
            .Select(item => item.Name?.ToString());
        var newline = tree.Newline();
        var required = imports
            .Where(item => item != space && !existing.Contains(item))
            .Select(item => $"using {item};{newline}");

        return string.Concat(required);
    }

    private SyntaxTree Replace(SyntaxTree tree, List<TextChange> edits)
    {
        var text = tree
            .GetText()
            .WithChanges(edits);

        return tree.WithChangedText(text);
    }

    private List<int> RewrittenCallPositions(List<TextChange> edits, List<TextChange> calls)
    {
        // Each method name starts just after its qualifier. Earlier edits also shift that position
        var qualifiers = calls.ToHashSet();
        var positions = new List<int>();
        var shift = 0;

        foreach (var edit in edits.OrderBy(change => change.Span.Start))
        {
            var replacementLength = edit.NewText?.Length ?? 0;
            shift += replacementLength - edit.Span.Length;

            if (qualifiers.Contains(edit))
                positions.Add(edit.Span.End + shift);
        }

        return positions;
    }
}
