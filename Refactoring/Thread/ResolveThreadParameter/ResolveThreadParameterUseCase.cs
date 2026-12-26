using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class ResolveThreadParameterUseCase : IUseCase<MemberChangeRequest, ThreadParameter>
{
    private const string InvalidTarget = "Choose an ordinary method and valid identifier.";

    public Result<ThreadParameter> Execute(MemberChangeRequest request)
    {
        // Require a single declaration and a valid name for the new parameter
        var project = request.Selection.Project;
        var options = request.Options;

        if (request.Selection.Members is not [IMethodSymbol method] || !project.Identifier(options.Value))
            return new Result<ThreadParameter>.Failure(InvalidTarget);

        if (method.DeclaringSyntaxReferences
            .SingleOrDefault()
            ?.GetSyntax() is not MethodDeclarationSyntax declaration)
            return new Result<ThreadParameter>.Failure(InvalidTarget);

        // Find exactly one matching argument outside callbacks
        var placeholders = declaration
            .DescendantNodes()
            .OfType<ArgumentSyntax>()
            .Where(a => a.Expression.ToString() == options.From)
            .ToList();

        if (placeholders is not [var argument] || argument.WithinCallback())
            return new Result<ThreadParameter>.Failure("Choose one literal, default or static argument.");

        var model = project.Model(declaration.SyntaxTree);

        // Infer the converted type of a replaceable expression
        if (!SupportedPlaceholder(model, argument.Expression))
            return new Result<ThreadParameter>.Failure("Unsupported placeholder.");

        var type = model.GetTypeInfo(argument.Expression).ConvertedType;

        if (type is not INamedTypeSymbol { IsGenericType: false } named || named.TypeKind == TypeKind.Error)
            return new Result<ThreadParameter>.Failure("Unresolved placeholder type.");

        var parameter = new ThreadParameter
        {
            Method = method,
            Selector = options.Selector.Text,
            Name = options.Value,
            Type = named,
            Placeholder = argument.Expression
        };

        return new Result<ThreadParameter>.Success(parameter);
    }

    private bool SupportedPlaceholder(SemanticModel model, ExpressionSyntax expression)
    {
        if (expression is LiteralExpressionSyntax or DefaultExpressionSyntax)
            return true;

        var symbol = model.GetSymbolInfo(expression).Symbol;

        return symbol is IFieldSymbol { IsStatic: true } or IPropertySymbol { IsStatic: true };
    }
}
