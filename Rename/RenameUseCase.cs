using EditBear.EditSource;
using EditBear.Refactor;
using EditBear.ResolveSymbol;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Rename;

internal class RenameUseCase
{
    public string Execute(RefactorProject project, SymbolResolution resolution, string newName)
    {
        var target = resolution.Target;
        if (!SyntaxFacts.IsValidIdentifier(newName) || SyntaxFactory.ParseToken(newName).ValueText != newName
            || SyntaxFacts.GetKeywordKind(newName) != SyntaxKind.None || SyntaxFacts.GetContextualKeywordKind(newName) != SyntaxKind.None
            || target.Name == newName
            || target is not INamedTypeSymbol && (CSharpMethod.IsImplicitName(newName) || CSharpMethod.IsImplicitName(target.Name)))
        {
            return "Choose non-special C# member names and a valid new identifier.";
        }

        if (target is INamedTypeSymbol && (target.Name.EndsWith("Attribute", StringComparison.Ordinal)
            || newName.EndsWith("Attribute", StringComparison.Ordinal)))
        {
            return "Attribute shorthand is outside the supported rename scope.";
        }

        if (target is IPropertySymbol or IFieldSymbol && (IsPatternMember(target.Name) || IsPatternMember(newName)))
        {
            return "Review potential implicit uses of this member before renaming.";
        }

        // Inferred names would silently change the shape of the caller's result
        if (target is IPropertySymbol or IFieldSymbol && resolution.References.Keys.Any(InfersName))
        {
            return "Give projected properties and tuple elements explicit names before renaming.";
        }

        foreach (var member in resolution.Declarations.Values)
        {
            var owner = member.ContainingType;
            if (owner != null && (owner.Name == newName || owner.GetMembers(newName).Length > 0))
            {
                return $"Review existing identifier '{newName}' in '{owner}'.";
            }
        }

        var changes = new SourceChanges();
        foreach (var token in resolution.Declarations.Keys.Concat(resolution.References.Keys))
        {
            changes.Replace(token, newName);
        }

        var error = project.Change(changes);
        if (error.Length > 0)
        {
            return error;
        }

        return BindingCheck.Verify(resolution.Compilation, project, changes, [target.Name, newName]);
    }

    private static bool IsPatternMember(string name)
    {
        return name is "Length" or "Count" or "Current" or "IsCompleted";
    }

    private static bool InfersName(SyntaxToken token)
    {
        var name = token.Parent;
        var expression = name?.Parent is MemberAccessExpressionSyntax access && access.Name == name ? access : name;
        return expression?.Parent is AnonymousObjectMemberDeclaratorSyntax { NameEquals: null }
            or ArgumentSyntax { NameColon: null, Parent: TupleExpressionSyntax };
    }
}
