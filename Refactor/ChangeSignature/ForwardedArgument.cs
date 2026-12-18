using EditBear.ResolveSymbol;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace EditBear.Refactor;

internal class ForwardedArgument(ExpressionSyntax expression, INamedTypeSymbol type)
{
    public ExpressionSyntax Expression { get; } = expression;
    public INamedTypeSymbol Type { get; } = type;

    public static ForwardedArgument? Find(SymbolResolution entry, string text)
    {
        var candidates = entry.Declarations
            .Where(item => SymbolEqualityComparer.Default.Equals(item.Value, entry.Target))
            .Select(item => item.Key.Parent)
            .OfType<MethodDeclarationSyntax>()
            .SelectMany(method => method.DescendantNodes())
            .OfType<ArgumentSyntax>()
            .Where(argument => argument.Expression.Span.Length == text.Length && argument.Expression.ToString() == text)
            .Take(2)
            .ToList();
        if (candidates is not [var selected] || selected.Parent is not ArgumentListSyntax)
        {
            return null;
        }

        var model = entry.Snapshot.GetSemanticModel(selected.SyntaxTree);
        var value = selected.Expression;
        if (model.GetEnclosingSymbol(value.SpanStart) is not IMethodSymbol owner)
        {
            return null;
        }

        var definition = MemberFamily.Definition(owner);
        if (!entry.Family.Contains(definition) || !IsDefaultValue(value, model))
        {
            return null;
        }

        // A variable need not have the implicit conversions available to a literal
        if (model.GetOperation(selected) is not IArgumentOperation
            {
                Parameter: { RefKind: RefKind.None, Type: INamedTypeSymbol parameterType },
                InConversion.IsIdentity: true,
            }
            || parameterType.TypeKind == TypeKind.Error || parameterType.IsGenericType
            || parameterType.IsAnonymousType || parameterType.NullableAnnotation == NullableAnnotation.Annotated)
        {
            return null;
        }

        var valueType = model.GetTypeInfo(value).Type;
        if (!SymbolEqualityComparer.Default.Equals(valueType, parameterType))
        {
            return null;
        }

        return new ForwardedArgument(value, parameterType);
    }

    private static bool IsDefaultValue(ExpressionSyntax value, SemanticModel model)
    {
        if (value is DefaultExpressionSyntax or LiteralExpressionSyntax)
        {
            return true;
        }

        var symbol = model.GetSymbolInfo(value).Symbol;
        return symbol is IFieldSymbol { IsStatic: true } or IPropertySymbol { IsStatic: true };
    }
}
