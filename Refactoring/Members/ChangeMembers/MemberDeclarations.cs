using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Refactoring;

public class MemberDeclarations
{
    public Result<DeclarationChanges> Plan(MemberTarget target)
    {
        var changes = new DeclarationChanges
        {
            Messages = target.Family
                .Where(symbol => symbol.ContainingType?.TypeKind == TypeKind.Interface)
                .Select(symbol => $"Scope includes {symbol.ContainingType.Name} callers.")
                .ToList()
        };

        if (target.Options.Operation == null && target.Destination == null)
            return new Result<DeclarationChanges>.Success(changes);

        foreach (var reference in target.Family.SelectMany(Declarations))
        {
            var node = reference.GetSyntax();
            var identifier = Identifier(node);

            if (identifier == default)
                return new Result<DeclarationChanges>.Failure("Unsupported declaration.");

            changes.Count++;

            if (target.Destination != null)
            {
                var rename = RefactoringEdit.Replace(node.SyntaxTree, identifier.Span, target.Destination);
                changes.Edits.Add(rename);
            }

            if (node is TypeDeclarationSyntax type && target.Destination != null)
            {
                var constructors = RenameConstructors(type, target.Destination);
                changes.Edits.AddRange(constructors);
                changes.Count += constructors.Count;
            }

            if (node is not MethodDeclarationSyntax method || target.Member is not IMethodSymbol selected)
                continue;

            if (target.Options.Operation == null)
                continue;

            var parameters = Parameters(target, selected, method);

            if (parameters is not Result<List<RefactoringEdit>>.Success { Value: var edits })
                return parameters.PropagateFailure<DeclarationChanges>();

            changes.Edits.AddRange(edits);
        }

        return new Result<DeclarationChanges>.Success(changes);
    }

    private IEnumerable<SyntaxReference> Declarations(ISymbol symbol)
    {
        var implementation = symbol switch
        {
            IMethodSymbol { PartialImplementationPart: { } method } => method.DeclaringSyntaxReferences,
            IPropertySymbol { PartialImplementationPart: { } property } => property.DeclaringSyntaxReferences,
            _ => []
        };

        return symbol.DeclaringSyntaxReferences.Concat(implementation);
    }

    private SyntaxToken Identifier(SyntaxNode node)
    {
        return node switch
        {
            MethodDeclarationSyntax method => method.Identifier,
            BaseTypeDeclarationSyntax type => type.Identifier,
            PropertyDeclarationSyntax property => property.Identifier,
            VariableDeclaratorSyntax variable => variable.Identifier,
            _ => default
        };
    }

    private List<RefactoringEdit> RenameConstructors(TypeDeclarationSyntax type, string destination)
    {
        var constructors = type.Members
            .OfType<ConstructorDeclarationSyntax>()
            .Select(c => c.Identifier);
        var destructors = type.Members
            .OfType<DestructorDeclarationSyntax>()
            .Select(d => d.Identifier);

        return constructors
            .Concat(destructors)
            .Select(token => RefactoringEdit.Replace(type.SyntaxTree, token.Span, destination))
            .ToList();
    }

    private Result<List<RefactoringEdit>> Parameters(
        MemberTarget target,
        IMethodSymbol selected,
        MethodDeclarationSyntax method)
    {
        var options = target.Options;
        var newName = options.Operation switch
        {
            "--add" => options.Value.Split(' ')[1],
            "--rename" => options.Argument,
            _ => null
        };

        if (newName != null && method
            .DescendantTokens()
            .Any(t => t.ValueText == newName))
            return new Result<List<RefactoringEdit>>.Failure("Conflict with existing identifier.");

        if (options.Operation == "--add")
        {
            var prefix = method.ParameterList.Parameters.Count > 0 ? ", " : "";
            var edit = RefactoringEdit.Insert(method, method.ParameterList.CloseParenToken.SpanStart, prefix + options.Value);

            return new Result<List<RefactoringEdit>>.Success([edit]);
        }

        if (options.Operation == "--reorder")
            return Reorder(method, selected, options.Value);

        var ordinal = selected.Parameters.Single(p => p.Name == options.Value).Ordinal;
        var model = target.Project.Model(method.SyntaxTree);

        return ChangeParameter(method, model, ordinal, options);
    }

    private Result<List<RefactoringEdit>> Reorder(MethodDeclarationSyntax method, IMethodSymbol selected, string order)
    {
        var parameters = method.ParameterList.Parameters;
        var comments = method.ParameterList
            .DescendantTrivia()
            .Any(trivia =>
                trivia.IsKind(SyntaxKind.MultiLineCommentTrivia) || trivia.IsKind(SyntaxKind.SingleLineCommentTrivia));

        if (parameters.Count == 0 || comments)
            return new Result<List<RefactoringEdit>>.Failure("Choose a nonempty parameter list without embedded comments.");

        var reordered = order
            .Split(',')
            .Select(name => parameters[selected.Parameters.Single(p => p.Name == name).Ordinal]);
        var span = TextSpan.FromBounds(parameters.First().SpanStart, parameters.Last().Span.End);
        var edit = RefactoringEdit.Replace(method.SyntaxTree, span, string.Join(", ", reordered));

        return new Result<List<RefactoringEdit>>.Success([edit]);
    }

    private Result<List<RefactoringEdit>> ChangeParameter(
        MethodDeclarationSyntax method,
        SemanticModel model,
        int ordinal,
        MemberArguments options)
    {
        var parameters = method.ParameterList.Parameters;
        var target = model.GetDeclaredSymbol(parameters[ordinal]);
        var edits = new List<RefactoringEdit>();

        foreach (var name in method
            .DescendantNodes()
            .OfType<IdentifierNameSyntax>())
        {
            if (name.Parent is NameColonSyntax || model.GetSymbolInfo(name).Symbol is not IParameterSymbol symbol)
                continue;

            if (!SymbolEqualityComparer.Default.Equals(symbol, target))
                continue;

            if (options.Operation == "--remove")
                return new Result<List<RefactoringEdit>>.Failure("Cannot remove a used parameter.");

            var rename = RefactoringEdit.Replace(name, options.Argument);
            edits.Add(rename);
        }

        var declaration = options.Operation == "--remove"
            ? parameters.RemoveItem(ordinal)
            : RefactoringEdit.Replace(method.SyntaxTree, parameters[ordinal].Identifier.Span, options.Argument);
        edits.Add(declaration);

        return new Result<List<RefactoringEdit>>.Success(edits);
    }
}
