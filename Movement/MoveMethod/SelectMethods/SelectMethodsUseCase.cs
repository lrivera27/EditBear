using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Movement;

public class SelectMethodsUseCase : IUseCase<SelectMethodsRequest, SelectMethodsResult>
{
    public Result<SelectMethodsResult> Execute(SelectMethodsRequest request)
    {
        // Check eligibility and name conflicts in selector order
        var selection = request.Selection;
        var destination = request.Classes.Destination;
        var methods = new List<MethodDeclarationSyntax>();
        var names = new HashSet<string>();

        foreach (var selector in selection.Selectors)
        {
            var method = Select(request.Classes.Source, selector);

            if (method == null || !Eligible(method, selection.Tests))
                return new Result<SelectMethodsResult>.Failure($"Invalid or ambiguous selection '{selector}'.");

            var invalid = CheckCompatibility(method, destination, selection.Tests);

            if (invalid != null)
                return new Result<SelectMethodsResult>.Failure(invalid);

            var name = method.Identifier.ValueText;

            if (!names.Add(name) || Conflicts(destination, name))
                return new Result<SelectMethodsResult>.Failure($"Name conflict for '{name}'.");

            methods.Add(method);
        }

        // Locate the requested anchor or append before the closing brace
        var offset = InsertionOffset(destination, selection);

        if (offset == null)
            return new Result<SelectMethodsResult>.Failure("Choose a unique anchor.");

        // Preserve source order even when selectors were reversed
        methods.Sort((left, right) => left.SpanStart.CompareTo(right.SpanStart));
        var result = new SelectMethodsResult { Methods = methods, Destination = destination, Offset = offset.Value };

        return new Result<SelectMethodsResult>.Success(result);
    }

    private MethodDeclarationSyntax? Select(ClassDeclarationSyntax owner, string selector)
    {
        var key = Compact(selector);
        var prefix = owner.Identifier.ValueText + ".";

        if (key.StartsWith(prefix, StringComparison.Ordinal))
            key = key[prefix.Length..];

        var matches = owner.Members
            .OfType<MethodDeclarationSyntax>()
            .Where(method =>
            {
                var name = method.Identifier.ValueText;
                var parameters = method.ParameterList.Parameters.Select(parameter => parameter.Type?.ToString());
                var signature = Compact($"{name}({string.Join(",", parameters)})");

                return key == name || key == signature;
            })
            .ToList();

        return matches.Count == 1 ? matches[0] : null;
    }

    private string Compact(string text)
    {
        var characters = text.Where(character => !char.IsWhiteSpace(character));

        return string.Concat(characters);
    }

    private bool Eligible(MethodDeclarationSyntax method, bool tests)
    {
        if (tests && !IsTest(method))
            return false;

        return !method.Modifiers.Any(SyntaxKind.PartialKeyword);
    }

    private bool IsTest(MethodDeclarationSyntax method)
    {
        foreach (var attribute in method.AttributeLists.SelectMany(list => list.Attributes))
        {
            var simple = attribute.Name
                .DescendantNodesAndSelf()
                .OfType<SimpleNameSyntax>()
                .FirstOrDefault(item => item.Span.End == attribute.Name.Span.End);
            var name = simple?.Identifier.ValueText ?? attribute.Name.GetLastToken().ValueText;

            if (name.EndsWith("Attribute", StringComparison.Ordinal))
                name = name[..^"Attribute".Length];

            if (name is "Test" or "TestCase" or "TestCaseSource" or "Theory" or "Fact" or "TestMethod" or "DataTestMethod")
                return true;
        }

        return false;
    }

    private string? CheckCompatibility(MethodDeclarationSyntax method, ClassDeclarationSyntax destination, bool tests)
    {
        var staticClass = destination.Modifiers.Any(SyntaxKind.StaticKeyword);

        if (staticClass && !method.Modifiers.Any(SyntaxKind.StaticKeyword))
            return "Choose a static method for a static class.";

        if (tests)
            return null;

        var multiline = method
            .DescendantTokens()
            .Any(token => token.Text.Contains('\n') || token.Text.Contains('\r'));

        return multiline ? "Cannot move a method with a multiline literal." : null;
    }

    private bool Conflicts(ClassDeclarationSyntax destination, string name)
    {
        if (destination.Identifier.ValueText == name)
            return true;

        var memberName = destination.Members.Any(member => member
            .ChildTokens()
            .Any(token => token.ValueText == name));

        if (memberName)
            return true;

        return destination.Members
            .OfType<BaseFieldDeclarationSyntax>()
            .Any(field => field.Declaration.Variables.Any(item => item.Identifier.ValueText == name));
    }

    private int? InsertionOffset(ClassDeclarationSyntax destination, MethodSelection selection)
    {
        if (selection.Anchor == null)
            return destination.CloseBraceToken.FullSpan.Start;

        var anchor = Select(destination, selection.Anchor);

        return selection.Before ? anchor?.FullSpan.Start : anchor?.FullSpan.End;
    }
}
