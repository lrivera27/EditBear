using EditBear.EditSource;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Refactor;

internal class SharedDependencyTestUsage(List<string> inputs, bool createFixture)
{
    private const int MaximumCaseCharacters = 1_600;
    private const int MaximumDataCharacters = 512;
    private const int MaximumFixtureCharacters = 512;
    private const int MaximumRows = 4;
    private const int MaximumHelperCharacters = 2_400;

    private readonly HashSet<string> _remaining = new(inputs, StringComparer.Ordinal);
    private readonly List<string> _examples = [];
    private readonly List<string> _helper = [];
    private INamedTypeSymbol? _launcher;
    private bool _incompatible;

    public INamedTypeSymbol? Launcher => _incompatible || _remaining.Count > 0 ? null : _launcher;

    public void Collect(BaseMethodDeclarationSyntax method, SemanticModel model)
    {
        if (_remaining.Count == 0 || method is not MethodDeclarationSyntax { AttributeLists.Count: > 0 } test
            || !CSharpMethod.HasTestAttribute(test))
        {
            return;
        }

        var first = test.Body?.OpenBraceToken.Span.End ?? test.ParameterList.Span.End;
        var start = first;
        foreach (var call in test.DescendantNodes().OfType<InvocationExpressionSyntax>())
        {
            if (call.SpanStart < test.ParameterList.Span.End || !Matches(call))
            {
                continue;
            }

            if (!createFixture && _examples.Count == 0)
            {
                AddFixture(test, model);
            }

            if (call.SpanStart >= start)
            {
                start = AddCase(test, call, start, start == first);
            }

            if (createFixture)
            {
                RecordLauncher(call, model);
            }
            else if (_helper.Count == 0)
            {
                AddHelper(call, model);
            }

            if (_remaining.Count == 0)
            {
                return;
            }
        }
    }

    public void AppendTo(List<string> lines)
    {
        lines.AddRange(_examples);
        lines.AddRange(_helper);

        if (_remaining.Count > 0)
        {
            var missing = inputs.Where(_remaining.Contains);
            lines.Add($"No test invocation found for {string.Join(", ", missing)}.");
        }
    }

    private void AddFixture(MethodDeclarationSyntax test, SemanticModel model)
    {
        if (test.Parent is not TypeDeclarationSyntax fixture || model.GetDeclaredSymbol(fixture) is not { } type)
        {
            return;
        }

        // One fixture is enough to show how the project prepares and cleans up test resources
        _examples.Add($"Test fixture before wiring  {type}");
        var remaining = MaximumFixtureCharacters;
        foreach (var method in fixture.Members.OfType<MethodDeclarationSyntax>())
        {
            if (method.Span.Length > remaining)
            {
                continue;
            }

            var attributes = method.AttributeLists.SelectMany(list => list.Attributes).Select(CSharpMethod.AttributeName);
            if (attributes.Any(name => name is "SetUp" or "TearDown" or "TestInitialize" or "TestCleanup"))
            {
                var source = method.ToString();
                _examples.Add(source);
                remaining -= source.Length;
            }
        }
    }

    private void RecordLauncher(InvocationExpressionSyntax call, SemanticModel model)
    {
        if (model.GetSymbolInfo(call).Symbol is not IMethodSymbol { IsStatic: true } method
            || _launcher != null && !SymbolEqualityComparer.Default.Equals(_launcher, method.ContainingType))
        {
            _incompatible = true;
            return;
        }

        _launcher = method.ContainingType;
    }

    private void AddHelper(InvocationExpressionSyntax call, SemanticModel model)
    {
        if (model.GetSymbolInfo(call).Symbol is not IMethodSymbol { ContainingType.IsStatic: true } member
            || member.ContainingType.DeclaringSyntaxReferences is not [var syntax]
            || syntax.Span.Length > MaximumHelperCharacters
            || syntax.GetSyntax() is not ClassDeclarationSyntax helper)
        {
            return;
        }

        var path = Path.GetRelativePath(Environment.CurrentDirectory, helper.SyntaxTree.FilePath);
        var source = helper.ToString();
        _helper.Add($"Test helper before wiring  {path}  {member.ContainingType}");
        _helper.Add(source);
    }

    private bool Matches(InvocationExpressionSyntax call)
    {
        // Match direct arguments and collection elements without consuming nested calls
        var literals = call.ArgumentList.DescendantNodes(node => node is not InvocationExpressionSyntax)
            .OfType<LiteralExpressionSyntax>();
        var found = false;
        foreach (var literal in literals)
        {
            if (literal.Token.Value is string value && _remaining.Remove(value))
            {
                found = true;
            }
        }

        return found;
    }

    private void AddData(MethodDeclarationSyntax test, string heading)
    {
        // Keep each row intact so positional values can be read against the original parameters
        var parameters = test.ParameterList;
        var remaining = MaximumDataCharacters;
        if (parameters.Span.Length > remaining)
        {
            _examples.Add($"{heading} (parameter list and test data omitted)");
            return;
        }

        _examples.Add($"{heading}{parameters}");
        remaining -= parameters.Span.Length;
        var count = 0;
        var omitted = false;
        var attributes = test.AttributeLists.SelectMany(list => list.Attributes);
        foreach (var attribute in attributes)
        {
            var name = CSharpMethod.AttributeName(attribute);
            if (name is not ("TestCase" or "InlineData" or "DataRow" or "TestCaseSource" or "MemberData" or "DynamicData" or "ClassData"))
            {
                continue;
            }

            var length = attribute.Span.Length + 2;
            if (count >= MaximumRows || length > remaining)
            {
                omitted = true;
                continue;
            }

            _examples.Add($"[{attribute}]");
            remaining -= length;
            count++;
        }

        if (omitted)
        {
            _examples.Add("Some test data omitted. Inspect the fixture for all cases.");
        }
    }

    private int AddCase(
        MethodDeclarationSyntax test,
        InvocationExpressionSyntax call,
        int first,
        bool firstUse)
    {
        var tree = test.SyntaxTree;
        var path = Path.GetRelativePath(Environment.CurrentDirectory, tree.FilePath);
        var text = tree.GetText();
        var line = text.Lines.GetLineFromPosition(call.SpanStart);
        var heading = $"Test input before wiring  {path}:{line.LineNumber + 1}  {test.Identifier.ValueText}";
        if (firstUse && test.ParameterList.Parameters.Count > 0)
        {
            AddData(test, heading);
        }
        else
        {
            _examples.Add(heading);
        }

        // Keep test setup through the invocation when it fits. Avoid unrelated assertions and later cases
        var statement = call.FirstAncestorOrSelf<StatementSyntax>();
        var end = statement?.Span.End ?? call.Span.End;
        if (end - first > MaximumCaseCharacters)
        {
            first = call.SpanStart;
            end = call.Span.End;
        }

        if (end - first > MaximumCaseCharacters)
        {
            var sample = SharedDependencyContext.Location(call);
            _examples.Add(sample);
            return end;
        }

        var span = TextSpan.FromBounds(first, end);
        var example = text.ToString(span).Trim();
        _examples.Add(example);
        return end;
    }
}
