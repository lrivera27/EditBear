using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class ReadTestUsageUseCase : IUseCase<ReadTestUsageRequest, DescribeDependencyTestsRequest>
{
    public Result<DescribeDependencyTestsRequest> Execute(ReadTestUsageRequest request)
    {
        // Skip test discovery when the command only requests dependency changes
        if (request.Inputs.Count == 0)
        {
            var empty = new DescribeDependencyTestsRequest();

            return new Result<DescribeDependencyTestsRequest>.Success(empty);
        }

        // Match literal arguments only inside tests in the original compilation
        var project = request.Project;
        var calls = FirstInvocations(project, request.Inputs);
        var matches = new Dictionary<string, TestInvocation?>();
        var helpers = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);

        // Keep the first matching invocation or a missing entry for each input
        foreach (var input in request.Inputs)
        {
            var call = calls.GetValueOrDefault(input);

            if (call?.FirstAncestorOrSelf<MethodDeclarationSyntax>() is not { } method)
            {
                matches.Add(input, null);

                continue;
            }

            var model = project.Model(call.SyntaxTree);
            var invocation = Invocation(project.Root, model, method, call);
            matches.Add(input, invocation);

            // A generated fixture requires a static method on a static helper
            if (model.GetSymbolInfo(call).Symbol is IMethodSymbol { IsStatic: true, ContainingType.IsStatic: true } helper)
            {
                helpers.Add(helper.ContainingType);

                continue;
            }

            if (request.RequireHelper)
                return new Result<DescribeDependencyTestsRequest>.Failure("Choose a single static helper.");
        }

        // Validate this batch independently of earlier refactoring steps
        var complete = helpers.Count == 1 && !matches.ContainsValue(null);

        if (request.RequireHelper && !complete)
            return new Result<DescribeDependencyTestsRequest>.Failure("All inputs must resolve to one helper.");

        var result = new DescribeDependencyTestsRequest
        {
            Matches = matches,
            Helper = helpers.FirstOrDefault()
        };

        return new Result<DescribeDependencyTestsRequest>.Success(result);
    }

    private Dictionary<string, InvocationExpressionSyntax> FirstInvocations(RefactoringProject project, List<string> inputs)
    {
        var found = new Dictionary<string, InvocationExpressionSyntax>();

        foreach (var literal in TestLiterals(project))
        {
            if (literal.Token.Value is not string value || !inputs.Contains(value))
                continue;

            // An assertion can wrap a helper call that owns the requested input
            var arguments = literal
                .Ancestors()
                .OfType<ArgumentListSyntax>()
                .FirstOrDefault(list => list.Parent is InvocationExpressionSyntax);

            if (arguments?.Parent is not InvocationExpressionSyntax call)
                continue;

            found.TryAdd(value, call);

            if (found.Count == inputs.Count)
                break;
        }

        return found;
    }

    private IEnumerable<LiteralExpressionSyntax> TestLiterals(RefactoringProject project)
    {
        return project.Compilation.SyntaxTrees
            .SelectMany(tree => tree
                .GetRoot()
                .DescendantNodes()
                .OfType<MethodDeclarationSyntax>())
            .Where(IsTest)
            .SelectMany(method => method
                .DescendantNodes()
                .OfType<LiteralExpressionSyntax>());
    }

    private bool IsTest(MethodDeclarationSyntax method)
    {
        return method.AttributeLists
            .SelectMany(list => list.Attributes)
            .Any(attribute => attribute.Marker() is "Test" or "Fact" or "TestCase" or "TestCaseSource" or "TestMethod" or "Theory" or "DataTestMethod");
    }

    private TestInvocation Invocation(
        string root,
        SemanticModel model,
        MethodDeclarationSyntax method,
        InvocationExpressionSyntax call)
    {
        return new TestInvocation
        {
            Method = method,
            Call = call,
            Path = Path.GetRelativePath(root, method.SyntaxTree.FilePath),
            Fixture = method.Parent is ClassDeclarationSyntax type ? model.GetDeclaredSymbol(type) : null
        };
    }
}
