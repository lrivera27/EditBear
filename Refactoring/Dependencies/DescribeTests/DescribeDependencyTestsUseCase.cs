using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class DescribeDependencyTestsUseCase
    : IUseCase<DescribeDependencyTestsRequest, DescribeDependencyTestsResult>
{
    private const int RowCount = 4;
    private const int RowLimit = 512;
    private const int LifecycleLimit = 512;
    private const int SampleLimit = 1600;
    private const int HelperLimit = 2400;

    public Result<DescribeDependencyTestsResult> Execute(DescribeDependencyTestsRequest request)
    {
        // Show each input once with its supporting setup and test statements
        var lines = Examples(request);

        // Include the original helper or the replacement fixture source
        if (request.Fixture != null)
            lines.Add(request.Fixture.Text);

        var report = new DescribeDependencyTestsResult { Messages = lines, Fixture = request.Fixture };

        return new Result<DescribeDependencyTestsResult>.Success(report);
    }

    private List<string> Examples(DescribeDependencyTestsRequest usage)
    {
        var lines = new List<string>();
        var methods = new HashSet<MethodDeclarationSyntax>();
        var shown = new HashSet<SyntaxNode>();

        foreach (var match in usage.Matches)
        {
            if (match.Value is not { } invocation)
            {
                lines.Add($"No test invocation found for {match.Key}");

                continue;
            }

            if (methods.Count == 0)
            {
                var lifecycle = Lifecycle(invocation);
                lines.AddRange(lifecycle);
            }

            if (methods.Add(invocation.Method))
            {
                var header = Header(invocation);
                lines.AddRange(header);
            }

            var excerpt = Excerpt(invocation.Method, invocation.Call, shown);
            shown.UnionWith(excerpt);
            var sample = excerpt.Select(node => node.ToString());
            lines.AddRange(sample);
        }

        if (usage.Fixture == null && usage.Helper is { } helper)
        {
            var source = HelperSource(helper);
            lines.AddRange(source);
        }

        return lines;
    }

    private IEnumerable<string> Lifecycle(TestInvocation invocation)
    {
        if (invocation.Method.Parent is not ClassDeclarationSyntax type)
            yield break;

        yield return $"Test fixture {invocation.Fixture}";

        var remaining = LifecycleLimit;

        foreach (var candidate in type.Members.OfType<MethodDeclarationSyntax>())
        {
            var lifecycle = candidate.AttributeLists
                .SelectMany(list => list.Attributes)
                .Any(attribute => attribute.Marker() is "SetUp" or "TearDown" or "TestInitialize" or "TestCleanup");

            if (!lifecycle || candidate.Span.Length > remaining)
                continue;

            remaining -= candidate.Span.Length;

            yield return candidate.ToString();
        }
    }

    private IEnumerable<string> Header(TestInvocation invocation)
    {
        var method = invocation.Method;
        var remaining = RowLimit;
        var count = 0;

        foreach (var attribute in method.AttributeLists.SelectMany(list => list.Attributes))
        {
            if (attribute.Marker() is not ("TestCase" or "TestCaseSource" or "InlineData" or "DataRow" or "MemberData"))
                continue;

            if (count >= RowCount || attribute.Span.Length > remaining)
            {
                yield return "Additional test data omitted.";

                continue;
            }

            remaining -= attribute.Span.Length;
            count++;

            yield return $"[{attribute}]";
        }

        yield return $"{invocation.Path} {method.Identifier}{method.ParameterList}";
    }

    private List<SyntaxNode> Excerpt(
        MethodDeclarationSyntax method,
        InvocationExpressionSyntax call,
        HashSet<SyntaxNode> shown)
    {
        var statement = call.FirstAncestorOrSelf<StatementSyntax>();

        if (statement == null || method.Body == null)
            return [call];

        var remaining = SampleLimit;
        var lines = new List<SyntaxNode>();
        var candidates = method.Body.Statements
            .Where(node => node.SpanStart <= statement.SpanStart)
            .Reverse();

        foreach (var node in candidates)
        {
            if (node.Span.Length > remaining || shown.Contains(node))
                continue;

            remaining -= node.Span.Length;
            lines.Insert(0, node);
        }

        return lines;
    }

    private IEnumerable<string> HelperSource(INamedTypeSymbol helper)
    {
        var declaration = helper.DeclaringSyntaxReferences
            .FirstOrDefault()
            ?.GetSyntax();

        if (declaration is ClassDeclarationSyntax node && node.Span.Length <= HelperLimit)
            yield return $"{helper}{Environment.NewLine}{node}";
    }
}
