using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class TestUsage(FixtureTemplate template)
{
    private const int RowCount = 4;
    private const int RowLimit = 512;
    private const int LifecycleLimit = 512;
    private const int SampleLimit = 1600;
    private const int HelperLimit = 2400;

    public string? Append(RefactoringPlan plan, DependencyRequest request)
    {
        var methods = plan.Compilation.SyntaxTrees.SelectMany(tree => tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>())
            .Where(IsTest).ToList();
        var shown = new HashSet<MethodDeclarationSyntax>();
        var statements = new HashSet<StatementSyntax>();
        var helpers = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
        foreach (var input in request.Inputs)
        {
            var call = methods.SelectMany(m => m.DescendantNodes().OfType<InvocationExpressionSyntax>())
                .FirstOrDefault(i => i.ArgumentList.DescendantNodes().OfType<LiteralExpressionSyntax>().Any(l => l.Token.Value as string == input));
            var method = call?.FirstAncestorOrSelf<MethodDeclarationSyntax>();
            if (call == null || method == null)
            {
                plan.Messages.Add($"No test invocation found for {input}");
                continue;
            }

            var model = plan.Model(call.SyntaxTree);
            if (shown.Count == 0)
            {
                Lifecycle(plan, model, method);
            }

            if (shown.Add(method))
            {
                Header(plan, method);
            }

            Excerpt(plan, method, call, statements);
            if (model.GetSymbolInfo(call).Symbol is IMethodSymbol { IsStatic: true, ContainingType.IsStatic: true } helper)
            {
                helpers.Add(helper.ContainingType);
                continue;
            }

            if (request.Fixture != null)
            {
                return "Choose a single static helper.";
            }
        }

        var first = helpers.FirstOrDefault();
        if (request.Fixture != null)
        {
            return first != null && helpers.Count == 1 && !plan.Messages.Any(s => s.StartsWith("No test invocation"))
                ? template.Generate(plan, request, first) : "All inputs must resolve to one helper.";
        }

        if (first?.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() is ClassDeclarationSyntax node && node.Span.Length <= HelperLimit)
        {
            plan.Messages.Add($"{first}{Environment.NewLine}{node}");
        }

        return null;
    }

    private bool IsTest(MethodDeclarationSyntax method)
    {
        return method.AttributeLists.SelectMany(a => a.Attributes).Any(a => Marker(a) is "Test" or "Fact" or "TestCase" or "TestCaseSource" or "TestMethod" or "Theory" or "DataTestMethod");
    }

    private string Marker(AttributeSyntax attribute)
    {
        return attribute.Name.ToString().Split('.').Last().Replace("Attribute", "");
    }

    private void Lifecycle(RefactoringPlan plan, SemanticModel model, MethodDeclarationSyntax method)
    {
        if (method.Parent is not ClassDeclarationSyntax type)
        {
            return;
        }

        var symbol = model.GetDeclaredSymbol(type);
        plan.Messages.Add($"Test fixture {symbol}");
        var remaining = LifecycleLimit;
        foreach (var candidate in type.Members.OfType<MethodDeclarationSyntax>())
        {
            var lifecycle = candidate.AttributeLists.SelectMany(a => a.Attributes).Any(a => Marker(a) is "SetUp" or "TearDown" or "TestInitialize" or "TestCleanup");
            if (!lifecycle || candidate.Span.Length > remaining)
            {
                continue;
            }

            remaining -= candidate.Span.Length;
            plan.Messages.Add(candidate.ToString());
        }
    }

    private void Header(RefactoringPlan plan, MethodDeclarationSyntax method)
    {
        var path = Path.GetRelativePath(plan.Root, method.SyntaxTree.FilePath);
        var remaining = RowLimit;
        var count = 0;
        foreach (var attribute in method.AttributeLists.SelectMany(a => a.Attributes))
        {
            if (Marker(attribute) is not ("TestCase" or "TestCaseSource" or "InlineData" or "DataRow" or "MemberData"))
            {
                continue;
            }

            if (count >= RowCount || attribute.Span.Length > remaining)
            {
                plan.Messages.Add("Additional test data omitted.");
                continue;
            }

            remaining -= attribute.Span.Length;
            count++;
            plan.Messages.Add($"[{attribute}]");
        }

        plan.Messages.Add($"{path} {method.Identifier}{method.ParameterList}");
    }

    private void Excerpt(RefactoringPlan plan, MethodDeclarationSyntax method, InvocationExpressionSyntax call, HashSet<StatementSyntax> statements)
    {
        var statement = call.FirstAncestorOrSelf<StatementSyntax>();
        if (statement == null || method.Body == null)
        {
            plan.Messages.Add(call.ToString());
            return;
        }

        var remaining = SampleLimit;
        var lines = new List<string>();
        foreach (var node in method.Body.Statements.Where(n => n.SpanStart <= statement.SpanStart).Reverse())
        {
            if (node.Span.Length > remaining || !statements.Add(node))
            {
                continue;
            }

            remaining -= node.Span.Length;
            lines.Insert(0, node.ToString());
        }

        plan.Messages.AddRange(lines);
    }
}
