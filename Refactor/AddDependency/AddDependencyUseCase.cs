using EditBear.EditSource;
using EditBear.FileEdits;
using EditBear.ResolveSymbol;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace EditBear.Refactor;

internal class AddDependencyUseCase
{
    public SignaturePlan Execute(
        RefactorProject project,
        SymbolResolution resolution,
        AddDependencyRequest request)
    {
        if (resolution.Target is not INamedTypeSymbol { TypeKind: TypeKind.Class, IsAbstract: false, IsGenericType: false } type
            || type.DeclaringSyntaxReferences is not [var declaration] || declaration.GetSyntax() is not ClassDeclarationSyntax target
            || target.Modifiers.Any(SyntaxKind.PartialKeyword) || type.IsFileLocal || type.ContainingType != null)
        {
            return new SignaturePlan { Error = "Choose one concrete, nonpartial class." };
        }

        var names = request.Argument.Split('.', 3);
        if (names.Length > 2 || !names.All(IsName))
        {
            return new SignaturePlan { Error = "Use an existing argument name or one instance property such as context.Clock." };
        }

        var snapshot = project.Snapshot;
        var model = snapshot.GetSemanticModel(target.SyntaxTree);
        var requested = SyntaxFactory.ParseTypeName(request.Dependency);
        if (requested.ContainsDiagnostics || requested is not NameSyntax)
        {
            return new SignaturePlan { Error = "Choose a named dependency type." };
        }

        var dependency = model.GetSpeculativeTypeInfo(target.OpenBraceToken.Span.End,
            requested, SpeculativeBindingOption.BindAsTypeOrNamespace).Type;
        if (dependency is not INamedTypeSymbol { TypeKind: TypeKind.Interface or TypeKind.Class } contract
            || contract.IsStatic || contract.IsGenericType || contract.IsFileLocal || !IsName(contract.Name)
            || SymbolEqualityComparer.Default.Equals(type, contract)
            || type.InstanceConstructors.Any(ctor => ctor.Parameters.Any(parameter => SymbolEqualityComparer.Default.Equals(parameter.Type, contract))))
        {
            return new SignaturePlan { Error = "Use a distinct dependency type visible to the target, qualifying the namespace when needed." };
        }

        var parameter = CSharpMembers.DependencyParameter(contract.Name);
        var edits = new SourceChanges();
        var plan = PlanCalls(snapshot, type, contract, request, parameter, edits);
        if (plan.Error.Length > 0)
        {
            return plan;
        }

        plan.Error = project.Change(edits);
        if (plan.Error.Length > 0)
        {
            return plan;
        }

        var writtenType = contract.ToMinimalDisplayString(model, target.OpenBraceToken.Span.End);
        plan.Error = AddConstructorParameter(project, target.SyntaxTree.FilePath, type.Name, writtenType, parameter, request);
        return plan;
    }

    private static SignaturePlan PlanCalls(
        CompilationSnapshot snapshot,
        INamedTypeSymbol type,
        INamedTypeSymbol contract,
        AddDependencyRequest request,
        string parameter,
        SourceChanges edits)
    {
        var argument = request.Argument;
        var reference = SyntaxFactory.ParseExpression(argument);
        var plan = new SignaturePlan();
        foreach (var tree in snapshot.Compilation.SyntaxTrees)
        {
            var caller = snapshot.GetSemanticModel(tree);
            foreach (var creation in tree.GetRoot().DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>())
            {
                var receiver = caller.GetTypeInfo(creation).Type;
                if (!SymbolEqualityComparer.Default.Equals(receiver, type))
                {
                    continue;
                }

                if (caller.GetOperation(creation) is not IObjectCreationOperation { Constructor: not null }
                    || !CanForward(caller, creation, contract, reference))
                {
                    var line = creation.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                    plan.Error = $"Cannot forward '{argument}' to '{type.Name}' at {tree.FilePath}:{line}.";
                    return plan;
                }

                if (creation.ArgumentList is { } list)
                {
                    var name = list.Arguments.Any(item => item.NameColon != null) ? parameter + ": " : string.Empty;
                    if (request.Position is int ordinal && ordinal <= list.Arguments.Count)
                    {
                        var next = list.Arguments[ordinal - 1];
                        var insertion = CSharpMembers.BeforeParameter(next, name + argument);
                        edits.Insert(tree, next.SpanStart, insertion);
                        plan.Calls++;
                        continue;
                    }

                    var separator = list.Arguments.Count == 0 ? string.Empty : ", ";
                    var position = list.CloseParenToken.GetPreviousToken().Span.End;
                    edits.Insert(tree, position, separator + name + argument);
                }
                else if (creation is ObjectCreationExpressionSyntax explicitCreation)
                {
                    edits.Insert(tree, explicitCreation.Type.Span.End, $"({argument})");
                }

                plan.Calls++;
            }
        }

        return plan;
    }

    private static string AddConstructorParameter(
        RefactorProject project,
        string path,
        string className,
        string writtenType,
        string parameter,
        AddDependencyRequest request)
    {
        var treeWithCalls = project.Find(path);
        if (treeWithCalls == null)
        {
            return "Choose a single top-level declaration in the target file.";
        }

        var updatedTargets = treeWithCalls.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Where(item => item.Identifier.ValueText == className && item.Parent is BaseNamespaceDeclarationSyntax or CompilationUnitSyntax).ToList();
        if (updatedTargets is not [var updatedTarget])
        {
            return "Choose a single top-level declaration in the target file.";
        }

        var source = treeWithCalls.GetText().ToString();
        var newline = FileContent.GetLineBreak(source);
        var content = CSharpMembers.InsertDependency(source, updatedTarget, writtenType, parameter, newline, request.Position, request.ParameterDoc);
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
        ExpressionSyntax reference)
    {
        if (reference is MemberAccessExpressionSyntax member)
        {
            var receiver = model.GetSpeculativeSymbolInfo(creation.SpanStart, member.Expression, SpeculativeBindingOption.BindAsExpression).Symbol;
            if (receiver is not (IParameterSymbol or ILocalSymbol or IFieldSymbol))
            {
                return false;
            }
        }

        var symbol = model.GetSpeculativeSymbolInfo(creation.SpanStart, reference, SpeculativeBindingOption.BindAsExpression).Symbol;
        var type = symbol switch
        {
            IParameterSymbol parameter => parameter.Type,
            ILocalSymbol local => local.Type,
            IFieldSymbol field when reference is IdentifierNameSyntax => field.Type,
            IPropertySymbol { IsStatic: false, GetMethod: { } getter, RefKind: RefKind.None } property
                when reference is MemberAccessExpressionSyntax && model.IsAccessible(creation.SpanStart, getter) => property.Type,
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
