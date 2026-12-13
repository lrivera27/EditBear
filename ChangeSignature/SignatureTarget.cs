using EditBear.EditSource;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.ChangeSignature;

internal class SignatureTarget
{
    private readonly MethodDeclarationSyntax _method;
    private readonly ClassDeclarationSyntax _owner;
    private readonly string _contract;

    private SignatureTarget(MethodDeclarationSyntax method, ClassDeclarationSyntax owner, string contract)
    {
        _method = method;
        _owner = owner;
        _contract = contract;
    }

    public static SignatureTarget? Resolve(
        List<MethodDeclarationSyntax> methods,
        MethodSelector selector,
        string parameterName,
        List<SyntaxToken> types)
    {
        // Implicit calls and inherited object methods are invisible to a name scan
        if (selector.Method is "Main" or "Equals" or "ReferenceEquals" or "ToString" or "GetHashCode" or "GetType"
            or "GetEnumerator" or "GetAsyncEnumerator" or "MoveNext" or "MoveNextAsync" or "Dispose" or "DisposeAsync"
            or "GetAwaiter" or "GetResult" or "Add" or "Deconstruct" or "GetPinnableReference")
        {
            return null;
        }

        var implementations = methods.Where(method => method.Parent is ClassDeclarationSyntax).ToList();
        if (implementations is not [var target] || target.Parent is not ClassDeclarationSyntax owner
            || owner.Identifier.ValueText != selector.Owner || !IsSimpleType(owner)
            || types.Count(token => token.ValueText == selector.Owner) != 1
            || !selector.MatchesSignature(CSharpMethod.Signature(target))
            || target.Body == null && target.ExpressionBody == null)
        {
            return null;
        }

        foreach (var method in methods)
        {
            if (method.TypeParameterList != null || method.ExplicitInterfaceSpecifier != null
                || method.Modifiers.Any(token => token.Kind() is SyntaxKind.VirtualKeyword or SyntaxKind.OverrideKeyword or SyntaxKind.PartialKeyword)
                || method.ParameterList.Parameters.Any(parameter => parameter.Type == null || parameter.Type.ToString() == "dynamic"
                    || parameter.Default != null || parameter.Modifiers.Count > 0)
                || method.DescendantTokens().Any(token => token.IsKind(SyntaxKind.IdentifierToken) && token.ValueText == parameterName))
            {
                return null;
            }
        }

        if (methods.Count == 1 && owner.BaseList == null)
        {
            return new SignatureTarget(target, owner, string.Empty);
        }

        // Accept only one directly implemented, source-visible contract
        var contracts = methods.Where(method => method.Parent is InterfaceDeclarationSyntax).ToList();
        if (methods.Count != 2 || contracts is not [var contract]
            || contract.Parent is not InterfaceDeclarationSyntax type || !IsSimpleType(type)
            || owner.BaseList?.Types is not [var baseType] || baseType.Type.ToString() != type.Identifier.Text
            || type.BaseList != null || !SameNamespace(owner, type))
        {
            return null;
        }

        var otherBindings = types.Any(token => token.ValueText == type.Identifier.ValueText
            && token != type.Identifier && token.Parent != baseType.Type);
        if (otherBindings || contract.Modifiers.Any(SyntaxKind.StaticKeyword)
            || contract.Body != null || contract.ExpressionBody != null
            || !target.Modifiers.Any(SyntaxKind.PublicKeyword) || target.Modifiers.Any(SyntaxKind.StaticKeyword)
            || !selector.MatchesSignature(CSharpMethod.Signature(contract))
            || contract.ReturnType.ToString() != target.ReturnType.ToString())
        {
            return null;
        }

        return new SignatureTarget(target, owner, type.Identifier.Text);
    }

    private static bool IsSimpleType(TypeDeclarationSyntax type)
    {
        return type.Parent is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax
            && type.TypeParameterList == null && !type.Modifiers.Any(SyntaxKind.PartialKeyword);
    }

    private static bool SameNamespace(SyntaxNode first, SyntaxNode second)
    {
        static IEnumerable<string> Names(SyntaxNode node) =>
            node.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Select(item => item.Name.ToString());

        return Names(first).SequenceEqual(Names(second));
    }

    public InvocationExpressionSyntax? ResolveCall(SyntaxToken token)
    {
        if (token.Parent is not IdentifierNameSyntax name || !SameNamespace(_owner, name))
        {
            return null;
        }

        var access = name.Parent as MemberAccessExpressionSyntax;
        var expression = access?.Name == name ? (ExpressionSyntax)access : name;
        if (expression.Parent is not InvocationExpressionSyntax call || call.Expression != expression
            || call.ArgumentList.Arguments.Count != _method.ParameterList.Parameters.Count
            || call.ArgumentList.Arguments.Any(argument => argument.NameColon != null || argument.RefKindKeyword.RawKind != 0))
        {
            return null;
        }

        var scope = name.Ancestors().FirstOrDefault(node => node is MethodDeclarationSyntax
            or AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax);
        var caller = scope as MethodDeclarationSyntax;
        for (var index = 0; index < call.ArgumentList.Arguments.Count; index++)
        {
            var typeName = _method.ParameterList.Parameters[index].Type!.ToString();
            if (!SignatureArgument.Matches(typeName, call.ArgumentList.Arguments[index].Expression, caller))
            {
                return null;
            }
        }

        var receiver = access?.Expression;
        if (receiver == null || receiver is ThisExpressionSyntax)
        {
            return name.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault() == _owner ? call : null;
        }

        if (_method.Modifiers.Any(SyntaxKind.StaticKeyword))
        {
            var container = name.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
            return receiver is IdentifierNameSyntax && receiver.ToString() == _owner.Identifier.Text
                && container != null && IsSimpleType(container) && container.BaseList == null ? call : null;
        }

        if (receiver is ObjectCreationExpressionSyntax creation)
        {
            return creation.Type.ToString() == _owner.Identifier.Text ? call : null;
        }

        // A bare receiver must be a typed parameter in the immediate method
        if (receiver is not IdentifierNameSyntax variable || caller == null)
        {
            return null;
        }

        var parameter = caller.ParameterList.Parameters.FirstOrDefault(item => item.Identifier.ValueText == variable.Identifier.ValueText);
        var type = parameter?.Type?.ToString();
        return type == _owner.Identifier.Text || type == _contract ? call : null;
    }
}
