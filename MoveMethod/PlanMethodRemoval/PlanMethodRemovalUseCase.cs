using EditBear.EditSource;
using EditBear.FileEdits;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.MoveMethod;

internal class PlanMethodRemovalUseCase(PlanSourceEditUseCase planSourceEdit)
{
    public MethodRemovalPlan Execute(MoveMethodRequest request)
    {
        var plan = new MethodRemovalPlan();
        plan.Edit = planSourceEdit.Execute(request.Source, source => Remove(source, request, plan.Methods));
        return plan;
    }

    private static SourceEditContent Remove(
        string source,
        MoveMethodRequest request,
        List<MethodDeclarationSyntax> methods)
    {
        var parsed = CSharpMethod.Parse(source);
        if (parsed.Node is not { } root)
        {
            return new SourceEditContent { Error = parsed.Error };
        }

        var positions = new HashSet<int>();
        foreach (var selector in request.Selectors)
        {
            if (string.IsNullOrWhiteSpace(selector))
            {
                return new SourceEditContent { Error = MethodSelector.MissingName };
            }

            var lookup = CSharpMethod.Find(root, selector);
            if (lookup.Node is not { } method)
            {
                return new SourceEditContent { Error = lookup.Error };
            }

            if (method.Parent is not ClassDeclarationSyntax || method.ExplicitInterfaceSpecifier != null
                || method.Modifiers.Any(SyntaxKind.PartialKeyword))
            {
                return new SourceEditContent { Error = "Choose an ordinary class method." };
            }

            if (request.UpdateCallers && !method.Modifiers.Any(SyntaxKind.StaticKeyword))
            {
                return new SourceEditContent { Error = "Choose a static method for --update-callers." };
            }

            if (request.TestsOnly && !HasTestAttribute(method))
            {
                return new SourceEditContent { Error = $"'{selector}' has no recognized test attribute. Use move-method for helpers." };
            }

            if (!positions.Add(method.SpanStart))
            {
                return new SourceEditContent { Error = $"'{selector}' selects a method more than once." };
            }

            methods.Add(method);
        }

        // Preserve source order regardless of the order in which tests were requested
        methods.Sort((first, second) => first.SpanStart.CompareTo(second.SpanStart));
        var removals = methods.Select(method => new TextChange(method.FullSpan, string.Empty));
        var remaining = root.SyntaxTree.GetText().WithChanges(removals).ToString();
        return new SourceEditContent { RemainingSource = remaining };
    }

    private static bool HasTestAttribute(MethodDeclarationSyntax method)
    {
        var attributes = method.AttributeLists.SelectMany(list => list.Attributes);
        return attributes.Any(attribute =>
        {
            var name = attribute.Name switch
            {
                QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
                AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
                SimpleNameSyntax simple => simple.Identifier.ValueText,
                _ => string.Empty,
            };

            if (name.EndsWith("Attribute", StringComparison.Ordinal))
            {
                name = name[..^"Attribute".Length];
            }

            return name is "Test" or "TestCase" or "TestCaseSource" or "Theory" or "Fact" or "TestMethod" or "DataTestMethod";
        });
    }
}
