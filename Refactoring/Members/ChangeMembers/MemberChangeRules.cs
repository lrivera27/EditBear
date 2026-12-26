using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class MemberChangeRules
{
    public string? Validate(MemberTarget target)
    {
        var project = target.Project;
        var member = target.Member;

        if (project.PossibleVisualBasicUse(member.Name))
            return "A possible VB reference requires review.";

        var contractError = ValidateContracts(target);

        if (contractError != null)
            return contractError;

        if (member.Name is "GetEnumerator" or "Equals" or "Dispose" or "GetAwaiter" or "MoveNext")
            return "Implicit method use requires review.";

        var destinationError = ValidateDestination(target);

        if (destinationError != null)
            return destinationError;

        return member is IMethodSymbol method ? ValidateParameters(target, method) : null;
    }

    private string? ValidateContracts(MemberTarget target)
    {
        var unsafeDeclaration = target.Project.Compilation
            .GetDeclarationDiagnostics()
            .FirstOrDefault(d =>
                d.Severity == DiagnosticSeverity.Error && d.Id is "CS0101" or "CS0260" or "CS0263" or "CS0262");

        if (unsafeDeclaration != null)
            return unsafeDeclaration.ToString();

        var unresolved = target.Project
            .Types()
            .Any(type =>
                type.BaseType?.TypeKind == TypeKind.Error || type.Interfaces.Any(i => i.TypeKind == TypeKind.Error));

        if (unresolved)
            return "An unresolved base class or interface prevents contract discovery.";

        var name = target.Member.Name;
        var external = target.Family.Any(symbol =>
        {
            if (symbol.DeclaringSyntaxReferences.Length == 0)
                return true;

            return symbol.Name != name && !symbol.Name.EndsWith("." + name, StringComparison.Ordinal);
        });

        return external ? "Unsupported external contract." : null;
    }

    private string? ValidateDestination(MemberTarget target)
    {
        if (target.Destination is not { } destination)
            return null;

        var implicitMember = destination is "Dispose" or "GetEnumerator";
        var accessor = destination.StartsWith("get_") || destination.StartsWith("set_");

        if (!target.Project.Identifier(destination) || implicitMember || accessor)
            return "Choose a valid new identifier.";

        var conflict = target.Family.Any(symbol =>
        {
            var owner = symbol.ContainingType;

            return owner?.Name == destination || owner
                ?.GetMembers(destination)
                .Any() == true || symbol.Name == destination;
        });

        return conflict ? "Conflict with an existing identifier." : null;
    }

    private string? ValidateParameters(MemberTarget target, IMethodSymbol method)
    {
        var options = target.Options;

        if (options.Verb != "rename" && target.Family
            .OfType<IMethodSymbol>()
            .Any(UnsupportedSignature))
            return "Unsupported optional or indirect parameter.";

        if (options.Position >= method.Parameters.Length)
            return "Choose a one-based argument position.";

        if (options.Position is int position && !Replacement(options, method.Parameters[position]))
            return "Choose distinct literals matching the parameter type.";

        if (options.Operation == "--add")
        {
            var parts = options.Value.Split(' ');
            var valid = parts.Length == 2 && target.Project.Identifier(parts[1]) && Literal(parts[0], options.Argument);

            return valid ? null : "Expected a parameter and matching literal.";
        }

        if (options.Operation == "--reorder")
        {
            var names = options.Value
                .Split(',')
                .Order();
            var existing = method.Parameters
                .Select(p => p.Name)
                .Order();

            return names.SequenceEqual(existing) ? null : "Supply all parameter names.";
        }

        if (options.Operation is not ("--remove" or "--rename"))
            return null;

        var parameter = method.Parameters.FirstOrDefault(p => p.Name == options.Value);

        if (parameter == null || options.Operation == "--rename" && !target.Project.Identifier(options.Argument))
            return "Invalid parameter.";

        return options.Operation == "--remove" && parameter.Ordinal == options.Position ? "Cannot replace removed parameter." : null;
    }

    private bool UnsupportedSignature(IMethodSymbol method)
    {
        if (method.IsVararg || method.IsExtensionMethod)
            return true;

        return method.Parameters.Any(p => p.IsOptional || p.IsParams || p.RefKind != RefKind.None);
    }

    private bool Replacement(MemberArguments request, IParameterSymbol parameter)
    {
        var type = parameter.Type.ToDisplayString();

        return request.From != request.To && Literal(type, request.From) && Literal(type, request.To);
    }

    private bool Literal(string type, string text)
    {
        var expression = SyntaxFactory.ParseExpression(text);

        if (expression.ContainsDiagnostics || expression.ToString() != text)
            return false;

        return expression is LiteralExpressionSyntax literal && literal.Token.Value switch
        {
            int => type == "int",
            string => type == "string",
            bool => type == "bool",
            _ => false
        };
    }
}
