using EditBear.EditSource;
using EditBear.FileEdits;
using EditBear.ResolveSymbol;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace EditBear.Refactor;

internal class SharedDependencyCalls(string type, string name, SourceChanges changes)
{
    private const int MaximumExamples = 8;
    private readonly List<BaseObjectCreationExpressionSyntax> _examples = [];

    public int FactoryBlocks { get; private set; }

    public string Apply(CompilationSnapshot snapshot, HashSet<INamedTypeSymbol> targets, SignaturePlan plan)
    {
        var wired = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
        foreach (var tree in snapshot.Compilation.SyntaxTrees)
        {
            var model = snapshot.GetSemanticModel(tree);
            var blocks = new HashSet<BlockSyntax>();
            foreach (var creation in tree.GetRoot().DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>())
            {
                if (model.GetTypeInfo(creation).Type is not INamedTypeSymbol target || !targets.Contains(target))
                {
                    continue;
                }

                var error = Wire(model, creation, blocks);
                if (error.Length > 0)
                {
                    return error;
                }

                if (_examples.Count < MaximumExamples)
                {
                    _examples.Add(creation);
                }

                wired.Add(target);
                plan.Calls++;
            }

            FactoryBlocks += blocks.Count;
        }

        return wired.SetEquals(targets) ? string.Empty : "Include at least one direct construction of each target.";
    }

    public IEnumerable<StatementSyntax> PlannedStatements(RefactorProject project)
    {
        // Translate the original sites so earlier constructor and local insertions are included
        foreach (var group in _examples.GroupBy(call => call.SyntaxTree))
        {
            var tree = project.Find(group.Key.FilePath);
            if (tree == null)
            {
                continue;
            }

            var edits = changes.Files[group.Key];
            var positions = new PositionMap(edits);
            var root = tree.GetRoot();
            foreach (var call in group)
            {
                var position = positions.Translate(call.SpanStart);
                var keyword = root.FindToken(position);
                if (keyword.Parent is BaseObjectCreationExpressionSyntax updated
                    && updated.FirstAncestorOrSelf<StatementSyntax>() is { } statement)
                {
                    yield return statement;
                }
            }
        }
    }

    private string Wire(SemanticModel model, BaseObjectCreationExpressionSyntax creation, HashSet<BlockSyntax> blocks)
    {
        var statement = creation.FirstAncestorOrSelf<StatementSyntax>();
        if (statement?.Parent is not BlockSyntax { Parent: BaseMethodDeclarationSyntax or LocalFunctionStatementSyntax } block
            || !DirectCreation(statement, creation) || creation.ArgumentList is not { } list
            || model.GetOperation(creation) is not IObjectCreationOperation { Constructor: not null }
            || block.ContainsDirectives)
        {
            return $"Choose direct local or return constructions in a method block. Review '{creation.SyntaxTree.FilePath}'.";
        }

        if (blocks.Add(block))
        {
            if (block.DescendantTokens().Any(token => token.ValueText == name)
                || model.LookupSymbols(statement.SpanStart, name: name).Length > 0)
            {
                return $"Choose a composition block without an existing '{name}' name.";
            }

            var text = statement.SyntaxTree.GetText();
            var line = text.Lines.GetLineFromPosition(statement.SpanStart);
            var indent = SourceIndentation.Leading(line);
            var newline = FileContent.GetLineBreak(text.ToString());
            var local = $"var {name} = new {type}();{newline}{indent}";
            changes.Insert(statement.SyntaxTree, statement.SpanStart, local);
        }

        var named = list.Arguments.Any(item => item.NameColon != null);
        var argument = named ? $"{name}: {name}" : name;
        var last = list.Arguments.LastOrDefault();
        var suffix = CSharpMembers.ParameterSuffix(last, argument);
        var position = list.CloseParenToken.GetPreviousToken().Span.End;
        changes.Insert(creation.SyntaxTree, position, suffix);
        return string.Empty;
    }

    private static bool DirectCreation(StatementSyntax statement, BaseObjectCreationExpressionSyntax creation)
    {
        return statement switch
        {
            LocalDeclarationStatementSyntax { Declaration.Variables: [var variable] } => variable.Initializer?.Value == creation,
            ReturnStatementSyntax returned => returned.Expression == creation,
            _ => false,
        };
    }
}
