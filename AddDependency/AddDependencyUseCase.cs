using EditBear.EditSource;
using EditBear.FileEdits;
using EditBear.Refactor;
using EditBear.ResolveSymbol;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.AddDependency;

internal class AddDependencyUseCase
{
    public string Execute(
        RefactorProject project,
        SymbolResolution resolution,
        AddDependencyRequest request,
        out int calls)
    {
        calls = 0;
        if (resolution.Target is not INamedTypeSymbol { TypeKind: TypeKind.Class, IsAbstract: false, IsGenericType: false } type
            || type.DeclaringSyntaxReferences is not [var declaration] || declaration.GetSyntax() is not ClassDeclarationSyntax target
            || target.Modifiers.Any(SyntaxKind.PartialKeyword) || type.IsFileLocal || type.ContainingType != null
            || !IsName(request.Argument))
        {
            return "Choose one concrete, nonpartial class and one existing argument name.";
        }

        var compilation = project.Compilation;
        var model = compilation.GetSemanticModel(target.SyntaxTree);
        var requested = SyntaxFactory.ParseTypeName(request.Dependency);
        if (requested.ContainsDiagnostics || requested is not NameSyntax)
        {
            return "Choose a named dependency type.";
        }

        var dependency = model.GetSpeculativeTypeInfo(target.OpenBraceToken.Span.End,
            requested, SpeculativeBindingOption.BindAsTypeOrNamespace).Type;
        if (dependency is not INamedTypeSymbol { TypeKind: TypeKind.Interface or TypeKind.Class } contract
            || contract.IsStatic || contract.IsGenericType || contract.IsFileLocal || !IsName(contract.Name)
            || SymbolEqualityComparer.Default.Equals(type, contract)
            || type.InstanceConstructors.Any(ctor => ctor.Parameters.Any(parameter => SymbolEqualityComparer.Default.Equals(parameter.Type, contract))))
        {
            return "Use a distinct dependency type visible to the target, qualifying the namespace when needed.";
        }

        var parameter = CSharpMembers.DependencyParameter(contract.Name);
        var edits = new SourceChanges();
        foreach (var tree in compilation.SyntaxTrees)
        {
            var caller = compilation.GetSemanticModel(tree);
            foreach (var creation in tree.GetRoot().DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>())
            {
                var receiver = caller.GetTypeInfo(creation).Type;
                if (!SymbolEqualityComparer.Default.Equals(receiver, type))
                {
                    continue;
                }

                if (caller.GetSymbolInfo(creation).Symbol is not IMethodSymbol
                    || !CanForward(caller, creation, contract, request.Argument))
                {
                    var line = creation.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                    return $"Cannot forward '{request.Argument}' to '{type.Name}' at {tree.FilePath}:{line}.";
                }

                if (creation.ArgumentList is { } list)
                {
                    var name = list.Arguments.Any(argument => argument.NameColon != null) ? parameter + ": " : string.Empty;
                    var separator = list.Arguments.Count == 0 ? string.Empty : ", ";
                    edits.Insert(tree, list.CloseParenToken.GetPreviousToken().Span.End, separator + name + request.Argument);
                }
                else if (creation is ObjectCreationExpressionSyntax explicitCreation)
                {
                    edits.Insert(tree, explicitCreation.Type.Span.End, $"({request.Argument})");
                }

                calls++;
            }
        }

        var error = project.Change(edits);
        if (error.Length > 0)
        {
            return error;
        }

        var treeWithCalls = project.Find(target.SyntaxTree.FilePath)!;
        var updatedTargets = treeWithCalls.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Where(item => item.Identifier.ValueText == type.Name && item.Parent is BaseNamespaceDeclarationSyntax or CompilationUnitSyntax).ToList();
        if (updatedTargets is not [var updatedTarget])
        {
            return "Choose a single top-level declaration in the target file.";
        }

        var source = treeWithCalls.GetText().ToString();
        var writtenType = contract.ToMinimalDisplayString(model, target.OpenBraceToken.Span.End);
        var content = CSharpMembers.InsertDependency(source, updatedTarget, writtenType, parameter, FileContent.GetLineBreak(source));
        if (content.Error.Length > 0)
        {
            return content.Error;
        }

        var constructorEdit = new SourceChanges();
        constructorEdit.Replace(treeWithCalls, content.RemainingSource);
        return project.Change(constructorEdit);
    }

    private static bool CanForward(
        SemanticModel model,
        SyntaxNode creation,
        INamedTypeSymbol contract,
        string argument)
    {
        var reference = SyntaxFactory.IdentifierName(argument);
        var symbol = model.GetSpeculativeSymbolInfo(creation.SpanStart, reference, SpeculativeBindingOption.BindAsExpression).Symbol;
        var type = symbol switch
        {
            IParameterSymbol parameter => parameter.Type,
            ILocalSymbol local => local.Type,
            IFieldSymbol field => field.Type,
            _ => null,
        };
        if (type == null || type.TypeKind is TypeKind.Dynamic or TypeKind.Error)
        {
            return false;
        }

        var conversion = model.Compilation.ClassifyConversion(type, contract);
        return conversion.IsImplicit && !conversion.IsUserDefined;
    }

    private static bool IsName(string name)
    {
        return SyntaxFacts.IsValidIdentifier(name) && SyntaxFactory.ParseToken(name).ValueText == name
            && SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None && SyntaxFacts.GetContextualKeywordKind(name) == SyntaxKind.None;
    }
}
