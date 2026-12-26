using EditBear.Writing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Generation;

public class ImplementMethodUseCase(GenerationCompilation project, GenerationRules rules)
{
    public Result<GenerationPlan> Execute(List<string> args)
    {
        var plan = new GenerationPlan();

        try
        {
            var error = Plan(args, plan);

            return Result<GenerationPlan>.FromValidation(plan, error);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
            or BadImageFormatException or System.Xml.XmlException)
        {
            return new Result<GenerationPlan>.Failure(exception.Message);
        }
    }

    private string? Plan(List<string> args, GenerationPlan plan)
    {
        if (args is not [var contractPath, var targetPath, "--method", var selector, "--body", var body])
        {
            return "Usage: implement Interface.cs Class.cs --method Name --body statements --preview|--apply";
        }

        if (string.IsNullOrWhiteSpace(body))
        {
            return "Expected nonblank statements.";
        }

        var statements = SyntaxFactory.ParseStatement("{\n" + body + "\n}");
        if (statements.ContainsDiagnostics || statements.ContainsDirectives || statements is not BlockSyntax { Statements.Count: > 0 })
        {
            return "Expected valid statements.";
        }

        var compilation = project.Load(false, false, false);
        var contract = Root(compilation, contractPath)?.DescendantNodes().OfType<InterfaceDeclarationSyntax>().ToList();
        var targets = Root(compilation, targetPath)?.DescendantNodes().OfType<ClassDeclarationSyntax>().ToList();
        var name = Path.GetFileNameWithoutExtension(targetPath);
        if (contract is not [var declaration] || declaration.BaseList != null || declaration.TypeParameterList != null
            || targets is not [var target] || target.Identifier.ValueText != name
            || target.Modifiers.Any(x => x.Kind() is SyntaxKind.PartialKeyword or SyntaxKind.AbstractKeyword or SyntaxKind.StaticKeyword)
            || target.TypeParameterList != null || target.BaseList?.Types.Count != 1)
        {
            return $"Expected a concrete nonpartial class named '{name}' implementing only the selected interface.";
        }

        var contractModel = compilation.GetSemanticModel(declaration.SyntaxTree);
        var targetModel = compilation.GetSemanticModel(target.SyntaxTree);
        var symbol = targetModel.GetDeclaredSymbol(target);
        var expected = contractModel.GetDeclaredSymbol(declaration);
        if (symbol == null || expected == null || !symbol.Interfaces.Contains(expected, SymbolEqualityComparer.Default))
        {
            return "Expected a class implementing only the selected interface.";
        }

        var methods = declaration.Members.OfType<MethodDeclarationSyntax>()
            .Where(x => Matches(x, selector, declaration.Identifier.ValueText)).ToList();
        if (methods is not [var method])
        {
            return "Method is missing or ambiguous.";
        }

        var methodSymbol = contractModel.GetDeclaredSymbol(method);
        if (methodSymbol == null || method.TypeParameterList != null || method.ReturnType is not PredefinedTypeSyntax
            || method.Modifiers.Count > 0 || method.Body != null || method.ExpressionBody != null
            || method.ParameterList.Parameters.Any(x => x.Type is not PredefinedTypeSyntax || x.Modifiers.Count > 0 || x.Default != null))
        {
            return "Expected built-in types and ordinary parameters.";
        }

        if (symbol.FindImplementationForInterfaceMember(methodSymbol) != null)
        {
            return $"Class already implements {selector}.";
        }

        var source = target.SyntaxTree.ToString();
        var changed = Insert(target, method, source, body);
        plan.Changes.Add(new SourceChange { Path = targetPath, Original = source, Text = changed });
        plan.Action = $"implemented {selector}";
        return project.Check(compilation, plan);
    }

    private CompilationUnitSyntax? Root(CSharpCompilation compilation, string path)
    {
        var fullPath = Path.GetFullPath(path);
        return compilation.SyntaxTrees.FirstOrDefault(x => x.FilePath.Equals(fullPath, StringComparison.OrdinalIgnoreCase))
            ?.GetCompilationUnitRoot();
    }

    private bool Matches(MethodDeclarationSyntax method, string selector, string contract)
    {
        var name = method.Identifier.ValueText;
        var types = method.ParameterList.Parameters.Select(x => x.Type?.ToString());
        var signature = $"{name}({string.Join(",", types)})";
        return selector == name || selector == signature || selector == $"{contract}.{name}" || selector == $"{contract}.{signature}";
    }

    private string Insert(ClassDeclarationSyntax target, MethodDeclarationSyntax method, string source, string body)
    {
        var newline = rules.Newline(source);
        var close = target.CloseBraceToken.SpanStart;
        var line = source.LastIndexOf('\n', close) + 1;
        var ownLine = string.IsNullOrWhiteSpace(source[line..close]);
        var indent = ownLine ? source[line..close] : "";
        var prefix = ownLine ? "" : newline;
        var member = indent + "    ";
        var lines = body.ReplaceLineEndings("\n").Split('\n').Select(x => member + "    " + x);
        var header = $"{member}public {method.ReturnType} {method.Identifier}{method.ParameterList}";
        var text = $"{prefix}{header}{newline}{member}{{{newline}{string.Join(newline, lines)}{newline}{member}}}{newline}";
        return source.Insert(ownLine ? line : close, text);
    }
}
