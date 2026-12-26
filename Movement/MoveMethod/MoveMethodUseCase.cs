using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.Movement;

public class MoveMethodUseCase(MovementFiles files, MovementCompiler compiler)
{
    public Result<MovementPlan> Execute(List<string> request)
    {
        var plan = new MovementPlan();

        try
        {
            var error = Plan(request, plan);

            return Result<MovementPlan>.FromValidation(plan, error);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException
            or BadImageFormatException or System.Xml.XmlException)
        {
            return new Result<MovementPlan>.Failure(exception.Message);
        }
    }

    private string? Plan(List<string> request, MovementPlan plan)
    {
        var tests = request[0] == "move-tests";
        var callers = !tests && request[^1] == "--update-callers";
        var placement = request.Count >= 6 && request[^2] is "--before" or "--after";
        var end = request.Count - (placement ? 2 : callers ? 1 : 0);
        if (end < 4 || !tests && end != 4)
        {
            return "Specify source, method selection and destination.";
        }

        var sourcePath = request[1];
        var destinationPath = request[end - 1];
        var invalid = files.Validate(sourcePath) ?? files.Validate(destinationPath);
        if (invalid != null)
        {
            return invalid;
        }

        var source = compiler.Read(Path.GetFullPath(sourcePath));
        var target = compiler.Read(Path.GetFullPath(destinationPath));
        if (StringComparer.OrdinalIgnoreCase.Equals(source.FilePath, target.FilePath))
        {
            return "Choose different files.";
        }

        var origin = Owner(source);
        var destination = Owner(target);
        if (origin == null || destination == null)
        {
            return "Choose one nonpartial class per file without directives or syntax errors.";
        }

        var selection = new List<MethodDeclarationSyntax>();
        foreach (var selector in request[2..(end - 1)])
        {
            var method = Select(origin, selector);
            if (method == null || tests && !IsTest(method) || method.Modifiers.Any(SyntaxKind.PartialKeyword))
            {
                return $"Invalid or ambiguous selection '{selector}'.";
            }

            if (destination.Modifiers.Any(SyntaxKind.StaticKeyword) && !method.Modifiers.Any(SyntaxKind.StaticKeyword))
            {
                return "Choose a static method for a static class.";
            }

            if (!tests && method.DescendantTokens().Any(token => token.Text.Contains('\n') || token.Text.Contains('\r')))
            {
                return "Cannot move a method with a multiline literal.";
            }

            var name = method.Identifier.ValueText;
            if (selection.Any(item => item.Identifier.ValueText == name)
                || destination.Identifier.ValueText == name
                || destination.Members.Any(member => member.ChildTokens().Any(token => token.ValueText == name))
                || destination.Members.OfType<BaseFieldDeclarationSyntax>().Any(field => field.Declaration.Variables.Any(item => item.Identifier.ValueText == name)))
            {
                return $"Name conflict for '{name}'.";
            }

            selection.Add(method);
        }

        selection.Sort((left, right) => left.SpanStart.CompareTo(right.SpanStart));
        var offset = destination.CloseBraceToken.FullSpan.Start;
        if (placement)
        {
            var anchor = Select(destination, request[^1]);
            if (anchor == null)
            {
                return "Choose a unique anchor.";
            }

            offset = request[^2] == "--before" ? anchor.FullSpan.Start : anchor.FullSpan.End;
        }

        var newline = compiler.Newline(target.ToString());
        var indent = Indentation(destination.Members.FirstOrDefault()) ?? (Indentation(destination) ?? "") + "    ";
        var group = selection.Select(method => Format(method, newline, indent));
        var insertion = string.Join(newline, group);
        var placed = Place(destination, offset, insertion, newline);
        var insert = new TextChange(new TextSpan(offset, 0), placed);
        var removals = selection.Select(method => new TextChange(method.FullSpan, "")).ToList();

        var suffix = selection.Count == 1 ? "" : "s";
        plan.Action = tests ? $"moved {selection.Count} test method{suffix}" : $"moved method {selection[0].Identifier.ValueText}";
        if (callers)
        {
            var move = new CallerUpdates(compiler);
            return move.Plan(selection[0], destination, insert, plan);
        }

        var targetError = Replace(plan, target, [insert]);
        if (targetError != null)
        {
            return targetError;
        }

        return Replace(plan, source, removals);
    }

    private string Place(ClassDeclarationSyntax destination, int offset, string text, string newline)
    {
        var members = destination.Members;
        var separated = members.Skip(1).Any(member =>
            member.GetLeadingTrivia().TakeWhile(item => item.IsKind(SyntaxKind.WhitespaceTrivia)
                || item.IsKind(SyntaxKind.EndOfLineTrivia)).Any(item => item.IsKind(SyntaxKind.EndOfLineTrivia)));
        if (!separated)
        {
            return text;
        }

        // Roslyn keeps the existing separator with the following member
        return offset == members[0].FullSpan.Start ? text + newline : newline + text;
    }

    private string? Replace(MovementPlan plan, SyntaxTree tree, List<TextChange> changes)
    {
        var text = tree.GetText().WithChanges(changes);
        if (tree.WithChangedText(text).GetRoot().ContainsDiagnostics)
        {
            return "Move would introduce syntax errors.";
        }

        plan.Replace(tree.FilePath, tree.ToString(), text.ToString());
        return null;
    }

    private ClassDeclarationSyntax? Owner(SyntaxTree tree)
    {
        var root = tree.GetRoot();
        var classes = root.DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Where(item => item.Parent is BaseNamespaceDeclarationSyntax or CompilationUnitSyntax).ToList();
        if (root.ContainsDiagnostics || root.ContainsDirectives || classes.Count != 1 || classes[0].Modifiers.Any(SyntaxKind.PartialKeyword))
        {
            return null;
        }

        return classes[0];
    }

    private MethodDeclarationSyntax? Select(ClassDeclarationSyntax owner, string selector)
    {
        var key = Compact(selector);
        var prefix = owner.Identifier.ValueText + ".";
        if (key.StartsWith(prefix, StringComparison.Ordinal))
        {
            key = key[prefix.Length..];
        }

        var matches = owner.Members.OfType<MethodDeclarationSyntax>().Where(method =>
        {
            var name = method.Identifier.ValueText;
            var parameters = method.ParameterList.Parameters.Select(parameter => parameter.Type?.ToString());
            var signature = Compact($"{name}({string.Join(",", parameters)})");
            return key == name || key == signature;
        }).ToList();
        return matches.Count == 1 ? matches[0] : null;
    }

    private string Compact(string text) => string.Concat(text.Where(character => !char.IsWhiteSpace(character)));

    private bool IsTest(MethodDeclarationSyntax method)
    {
        foreach (var attribute in method.AttributeLists.SelectMany(list => list.Attributes))
        {
            var name = attribute.Name.GetLastToken().ValueText;
            var simple = attribute.Name.DescendantNodesAndSelf().OfType<SimpleNameSyntax>().FirstOrDefault(item => item.Span.End == attribute.Name.Span.End);
            name = simple?.Identifier.ValueText ?? name;
            if (name.EndsWith("Attribute", StringComparison.Ordinal))
            {
                name = name[..^"Attribute".Length];
            }

            if (name is "Test" or "TestCase" or "TestCaseSource" or "Theory" or "Fact" or "TestMethod" or "DataTestMethod")
            {
                return true;
            }
        }

        return false;
    }

    private string? Indentation(SyntaxNode? node)
    {
        if (node == null)
        {
            return null;
        }

        var text = node.SyntaxTree.GetText();
        var start = text.Lines.GetLineFromPosition(node.SpanStart).Start;
        var prefix = text.ToString(TextSpan.FromBounds(start, node.SpanStart));
        return string.IsNullOrWhiteSpace(prefix) ? prefix : null;
    }

    private string Format(MethodDeclarationSyntax method, string newline, string indent)
    {
        var previous = Indentation(method) ?? "";
        var text = method.SyntaxTree.GetText();
        var literals = method.DescendantNodes().Where(item => item is LiteralExpressionSyntax or InterpolatedStringExpressionSyntax)
            .Select(item => item.Span).ToList();
        var result = new System.Text.StringBuilder();
        var start = method.FullSpan.Start;
        while (start < method.FullSpan.End)
        {
            var line = text.Lines.GetLineFromPosition(start);
            var end = Math.Min(line.End, method.FullSpan.End);
            var value = text.ToString(TextSpan.FromBounds(start, end));
            var literal = literals.Any(span => span.Start < start && start < span.End);
            if (!literal && value.Length > 0 && value.StartsWith(previous, StringComparison.Ordinal))
            {
                value = indent + value[previous.Length..];
            }

            var preserve = literals.Any(span => span.Contains(line.End));
            var ending = preserve ? text.ToString(TextSpan.FromBounds(line.End, line.EndIncludingLineBreak)) : newline;
            result.Append(value).Append(ending);
            start = line.EndIncludingLineBreak;
        }

        return result.ToString().TrimStart('\r', '\n').TrimEnd() + newline;
    }
}

