using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Text.RegularExpressions;

namespace EditBear.Refactoring;

public class ParseDependencyUseCase
{
    private const string Invalid = "Invalid dependency parameters.";

    public Result<DependencyRequest> Execute(RefactoringPlan plan, List<string> args)
    {
        var request = new DependencyRequest();
        var shared = args.IndexOf("--shared");
        request.Shared = shared >= 2;
        if (args.Count < 4 || shared >= args.Count - 1)
        {
            return new Result<DependencyRequest>.Failure(Invalid);
        }

        var type = request.Shared ? args[shared + 1] : args[2];
        var names = request.Shared ? args[1..shared] : args[1..2];
        var error = request.Shared ? Shared(plan, args[(shared + 2)..], request) : Ordinary(plan, args[3..], request);
        if (error != null)
        {
            return new Result<DependencyRequest>.Failure(error);
        }

        foreach (var name in names)
        {
            var matches = plan.Owners(name);
            if (matches is not [var target] || target.IsStatic || target.IsAbstract || target.IsGenericType ||
                target.DeclaringSyntaxReferences.Length != 1 || target.DeclaringSyntaxReferences[0].GetSyntax() is not ClassDeclarationSyntax node ||
                node.Modifiers.Any(SyntaxKind.PartialKeyword) || target.InstanceConstructors.Length != 1 ||
                target.InstanceConstructors[0].Parameters.Any(p => p.IsOptional || p.IsParams || p.RefKind != RefKind.None) ||
                request.Shared != (node.ParameterList != null) || plan.PossibleVisualBasicUse(target.Name) ||
                !request.Targets.TryAdd(target, node))
            {
                return new Result<DependencyRequest>.Failure($"Expected one simple concrete class for {name}.");
            }
        }

        var dependency = plan.Owners(type);
        if (request.Create)
        {
            return Result<DependencyRequest>.FromValidation(request, Create(plan, request, type, dependency));
        }

        if (dependency is not [var symbol] || symbol.IsStatic || symbol.IsGenericType || symbol.IsFileLocal ||
            request.Shared && (symbol.TypeKind != TypeKind.Class || symbol.IsAbstract || !symbol.InstanceConstructors.Any(c => c.Parameters.Length == 0)))
        {
            return new Result<DependencyRequest>.Failure($"Expected a resolvable dependency {type}.");
        }

        request.Type = request.Shared ? symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat) : type;
        var simple = !request.Shared && symbol.TypeKind == TypeKind.Interface && symbol.Name.Length > 1 && symbol.Name[0] == 'I' && char.IsUpper(symbol.Name[1])
            ? symbol.Name[1..] : symbol.Name;
        request.Name = char.ToLowerInvariant(simple[0]) + simple[1..];
        return Result<DependencyRequest>.FromValidation(request, plan.Identifier(request.Name) ? null : Invalid);
    }

    private string? Ordinary(RefactoringPlan plan, List<string> options, DependencyRequest request)
    {
        if (options is not ["--argument", var expression, .. var extras] || expression.Split('.').Length > 2 ||
            expression.Split('.').Any(part => !plan.Identifier(part)))
        {
            return Invalid;
        }

        request.Argument = expression;
        while (extras.Count > 0)
        {
            switch (extras)
            {
                case ["--position", var number, .. var rest] when request.Position == null && int.TryParse(number, out var ordinal) && ordinal > 0:
                    request.Position = ordinal - 1;
                    extras = rest;
                    break;
                case ["--param-doc", var doc, .. var rest] when request.Documentation == null && !string.IsNullOrWhiteSpace(doc) && !doc.Any(char.IsControl):
                    request.Documentation = doc;
                    extras = rest;
                    break;
                default:
                    return Invalid;
            }
        }

        return null;
    }

    private string? Shared(RefactoringPlan plan, List<string> options, DependencyRequest request)
    {
        if (options is ["--create", .. var tail])
        {
            request.Create = true;
            options = tail;
        }

        if (options.Count == 0)
        {
            return null;
        }

        request.Context = options[0] == "--context";
        if (options is ["--context"])
        {
            return null;
        }

        if (options is not ["--context", "--test-usage", .. var inputs])
        {
            return Invalid;
        }

        if (inputs is [.. var values, "--fixture", var fixture, var key])
        {
            if (!plan.Identifier(fixture) || !Regex.IsMatch(key, @"^[a-zA-Z_][a-zA-Z_0-9]*\z") || plan.Owners(fixture).Count != 0)
            {
                return Invalid;
            }

            request.Fixture = fixture;
            request.Key = key;
            inputs = values;
        }

        if (inputs.Count is < 1 or > 2 || inputs.Distinct().Count() != inputs.Count || inputs.Any(s => s.StartsWith("--") || s.Length == 0))
        {
            return Invalid;
        }

        request.Inputs = inputs;
        return null;
    }

    private string? Create(RefactoringPlan plan, DependencyRequest request, string type, List<INamedTypeSymbol> matches)
    {
        if (matches.Count > 0 || !plan.Identifier(type))
        {
            return Invalid;
        }

        var first = request.Targets.Keys.First();
        var node = request.Targets[first];
        var directory = Path.GetDirectoryName(node.SyntaxTree.FilePath) ?? plan.Root;
        var ns = first.ContainingNamespace;
        var newline = plan.Newline(node);
        var header = ns.IsGlobalNamespace ? "" : $"namespace {ns};{newline}{newline}";
        var text = $"{header}public class {type}{newline}{{{newline}}}{newline}";
        request.Type = ns.IsGlobalNamespace ? $"global::{type}" : $"global::{ns}.{type}";
        request.Name = char.ToLowerInvariant(type[0]) + type[1..];
        request.CreatedFile = Path.Combine(directory, type + ".cs");
        return plan.Create(request.CreatedFile, text, node.SyntaxTree.FilePath);
    }
}
