using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class PlanDependencyCallsUseCase : IUseCase<PlanDependencyCallsRequest, PlanDependencyCallsResult>
{
    public Result<PlanDependencyCallsResult> Execute(PlanDependencyCallsRequest request)
    {
        // Parse the forwarded expression once and bind it at each construction
        var expression = request.Argument == null ? null : SyntaxFactory.ParseExpression(request.Argument);
        var edits = new List<RefactoringEdit>();
        var statements = new List<StatementSyntax>();
        var blocks = new HashSet<BlockSyntax>();
        var count = 0;

        // Bind each call in source order and stop at the first invalid construction
        foreach (var creation in Constructions(request))
        {
            var model = request.Project.Model(creation.SyntaxTree);

            if (creation.ArgumentList is not { } list || !Resolved(model, creation, list))
                return new Result<PlanDependencyCallsResult>.Failure("Unresolved construction.");

            // Validate the forwarded value or locate the direct factory statement
            var source = expression == null
                ? SharedSource(request, creation, blocks)
                : ForwardedSource(model, expression, creation.SpanStart);

            if (source is not Result<DependencyArgument>.Success { Value: var argument })
                return source.PropagateFailure<PlanDependencyCallsResult>();

            // Introduce each shared local immediately before the first use in its block
            if (argument.Block != null && argument.Statement != null)
            {
                blocks.Add(argument.Block);
                var local = SharedLocal(request, argument.Statement);
                edits.Add(local);
            }

            if (request.IncludeContext && argument.Statement != null)
                statements.Add(argument.Statement);

            // Match the new constructor parameter at every call site
            var insertion = Argument(request, list, argument.Value);
            edits.Add(insertion);
            count++;
        }

        // Return call edits and the requested factory samples in source order
        var result = new PlanDependencyCallsResult
        {
            Edits = edits,
            Statements = statements,
            Count = count,
            FactoryBlocks = blocks.Count
        };

        return new Result<PlanDependencyCallsResult>.Success(result);
    }

    private IEnumerable<BaseObjectCreationExpressionSyntax> Constructions(PlanDependencyCallsRequest request)
    {
        return request.Project.Compilation.SyntaxTrees
            .SelectMany(tree => tree
                .GetRoot()
                .DescendantNodes()
                .OfType<BaseObjectCreationExpressionSyntax>())
            .Where(creation =>
            {
                var model = request.Project.Model(creation.SyntaxTree);
                var type = model.GetTypeInfo(creation).Type;

                return type is INamedTypeSymbol named && request.Targets.Contains(named);
            });
    }

    private bool Resolved(SemanticModel model, BaseObjectCreationExpressionSyntax creation, ArgumentListSyntax list)
    {
        if (model.GetSymbolInfo(creation).Symbol is not IMethodSymbol)
            return false;

        return !list.Arguments.Any(argument => model.GetTypeInfo(argument.Expression).Type?.TypeKind == TypeKind.Dynamic);
    }

    private Result<DependencyArgument> ForwardedSource(SemanticModel model, ExpressionSyntax expression, int position)
    {
        var receiver = expression is MemberAccessExpressionSyntax member ? member.Expression : expression;
        var source = model.GetSpeculativeSymbolInfo(position, receiver, SpeculativeBindingOption.BindAsExpression).Symbol;

        if (source is not (IFieldSymbol or IParameterSymbol or ILocalSymbol))
            return new Result<DependencyArgument>.Failure("Expected a parameter, field or local.");

        var symbol = model.GetSpeculativeSymbolInfo(position, expression, SpeculativeBindingOption.BindAsExpression).Symbol;

        if (expression != receiver && symbol is not IPropertySymbol { IsStatic: false, GetMethod: not null, RefKind: RefKind.None })
            return new Result<DependencyArgument>.Failure("Expected a readable instance property.");

        var type = model.GetSpeculativeTypeInfo(position, expression, SpeculativeBindingOption.BindAsExpression).Type;

        if (type == null || type.TypeKind is TypeKind.Dynamic or TypeKind.Error)
            return new Result<DependencyArgument>.Failure("Unresolved forwarded value.");

        var argument = new DependencyArgument { Value = expression.ToString() };

        return new Result<DependencyArgument>.Success(argument);
    }

    private Result<DependencyArgument> SharedSource(
        PlanDependencyCallsRequest request,
        BaseObjectCreationExpressionSyntax creation,
        IReadOnlySet<BlockSyntax> blocks)
    {
        var statement = FactoryStatement(creation);

        if (statement?.Parent is not BlockSyntax { Parent: BaseMethodDeclarationSyntax method } block)
            return new Result<DependencyArgument>.Failure("Choose direct constructions in a method or constructor block.");

        var first = !blocks.Contains(block);

        if (first && method
            .DescendantTokens()
            .Any(token => token.ValueText == request.Name))
            return new Result<DependencyArgument>.Failure("Shared local name conflict.");

        var argument = new DependencyArgument { Value = request.Name, Statement = statement, Block = first ? block : null };

        return new Result<DependencyArgument>.Success(argument);
    }

    private StatementSyntax? FactoryStatement(BaseObjectCreationExpressionSyntax creation)
    {
        var directReturn = creation.Parent is ReturnStatementSyntax;
        var directLocal = creation.Parent is EqualsValueClauseSyntax { Parent.Parent.Parent: LocalDeclarationStatementSyntax };

        if (!directReturn && !directLocal)
            return null;

        return creation.FirstAncestorOrSelf<StatementSyntax>();
    }

    private RefactoringEdit SharedLocal(PlanDependencyCallsRequest request, StatementSyntax statement)
    {
        var indent = statement.Indentation();
        var suffix = indent.Length == 0 ? " " : request.Project.Newline(statement) + indent;
        var text = $"var {request.Name} = new {request.Type}();{suffix}";

        return RefactoringEdit.Insert(statement, statement.SpanStart, text);
    }

    private RefactoringEdit Argument(PlanDependencyCallsRequest request, ArgumentListSyntax list, string value)
    {
        var position = request.Position ?? list.Arguments.Count;
        var label = list.Arguments.Any(argument => argument.NameColon != null) ? request.Name + ": " : "";

        return list.InsertItem(list.Arguments, position, label + value);
    }
}
