using EditBear.EditSource;
using EditBear.FileEdits;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.ChangeSignature;

internal class PlanSignatureChangeUseCase
{
    public SignaturePlan Execute(ChangeSignatureRequest request)
    {
        var selector = request.Selector;
        if (string.IsNullOrEmpty(selector.Owner) || !selector.HasSignature || !SyntaxFacts.IsValidIdentifier(selector.Method)
            || !Directory.Exists(request.Directory))
        {
            return new SignaturePlan { Error = "Select Type.Method(types) in an existing directory." };
        }

        var parts = request.Parameter.Split(' ');
        if (parts.Length != 2 || !SyntaxFacts.IsValidIdentifier(parts[1])
            || SyntaxFactory.ParseToken(parts[1]).ValueText != parts[1] || SyntaxFacts.GetKeywordKind(parts[1]) != SyntaxKind.None
            || !SignatureArgument.IsLiteral(parts[0], request.Argument))
        {
            return new SignaturePlan { Error = "Add a bool, int or string parameter and a matching C# literal." };
        }

        var references = new List<SyntaxToken>();
        var types = new List<SyntaxToken>();
        try
        {
            var error = Collect(request, references, types);
            if (error.Length > 0)
            {
                return new SignaturePlan { Error = error };
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return new SignaturePlan { Error = $"Search incomplete. {error.Message}" };
        }

        var methods = references.Select(token => token.Parent).OfType<MethodDeclarationSyntax>().ToList();
        var target = SignatureTarget.Resolve(methods, selector, parts[1], types);
        if (target == null)
        {
            return new SignaturePlan { Error = $"Choose one non-overloaded C# method without name conflicts. Run find {selector.Method} to review declarations." };
        }

        var plan = new SignaturePlan { Declarations = methods.Count };
        foreach (var group in references.GroupBy(token => token.SyntaxTree!))
        {
            var changes = new List<TextChange>();
            foreach (var token in group)
            {
                if (token.Parent is MethodDeclarationSyntax declaration)
                {
                    changes.Add(Append(declaration.ParameterList.CloseParenToken, declaration.ParameterList.Parameters.Count, request.Parameter));
                    continue;
                }

                var call = target.ResolveCall(token);
                if (call == null)
                {
                    var line = token.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                    return new SignaturePlan { Error = $"Review unresolved '{selector.Method}' at {group.Key.FilePath}:{line}. No files written." };
                }

                changes.Add(Append(call.ArgumentList.CloseParenToken, call.ArgumentList.Arguments.Count, request.Argument));
                plan.Calls++;
            }

            plan.Files.Add(PlanFile(group.Key, changes));
        }

        return plan;
    }

    private static PlannedSourceEdit PlanFile(SyntaxTree tree, List<TextChange> changes)
    {
        var original = tree.GetText();
        var updated = original.WithChanges(changes.OrderBy(change => change.Span.Start)).ToString();
        return new PlanSourceEditUseCase().Execute(tree.FilePath, source =>
        {
            if (source != original.ToString())
            {
                return new SourceEditContent { Error = "Source changed during lookup. Retry the request." };
            }

            return CSharpMethod.TryParse(updated, out _, out var error)
                ? new SourceEditContent { RemainingSource = updated }
                : new SourceEditContent { Error = error };
        });
    }

    private static TextChange Append(SyntaxToken close, int count, string value)
    {
        return new TextChange(new TextSpan(close.GetPreviousToken().Span.End, 0), count == 0 ? value : ", " + value);
    }

    private static string Collect(
        ChangeSignatureRequest request,
        List<SyntaxToken> references,
        List<SyntaxToken> types)
    {
        var selector = request.Selector;
        foreach (var file in SourceFiles.Enumerate(new DirectoryInfo(request.Directory)))
        {
            var source = SourceFiles.Read(file.FullName);
            if (file.Extension.Equals(".vb", StringComparison.OrdinalIgnoreCase))
            {
                if (source.Contains(selector.Method, StringComparison.OrdinalIgnoreCase))
                {
                    return $"Review possible VB reference in '{file.FullName}'. Signature changes require C# callers.";
                }

                continue;
            }

            if (!source.Contains(selector.Method) && !source.Contains(selector.Owner!)
                && !source.Contains("interface") && !source.Contains("global") && !source.Contains(':')
                && !source.Contains(@"\u") && !source.Contains(@"\U") && System.Text.Ascii.IsValid(source))
            {
                continue;
            }

            if (!CSharpMethod.TryParse(source, out var root, out var error, file.FullName))
            {
                return $"{file.FullName}: {error}";
            }

            if (root.DescendantNodes().OfType<UsingDirectiveSyntax>().Any(item => item.Alias != null || item.StaticKeyword.RawKind != 0))
            {
                return $"Review alias or static import in '{file.FullName}'.";
            }

            foreach (var token in root.DescendantTokens().Where(token => token.IsKind(SyntaxKind.IdentifierToken)))
            {
                if (token.Parent is BaseTypeDeclarationSyntax or TypeParameterSyntax or DelegateDeclarationSyntax
                    || token.Parent?.Parent is BaseTypeSyntax)
                {
                    types.Add(token);
                }

                if (token.ValueText == selector.Method)
                {
                    references.Add(token);
                }

                if (token.ValueText == selector.Owner && token.Parent is not (IdentifierNameSyntax or ClassDeclarationSyntax
                    or ConstructorDeclarationSyntax or DestructorDeclarationSyntax))
                {
                    return $"Review possible shadowing of '{selector.Owner}' in '{file.FullName}'.";
                }
            }
        }

        return string.Empty;
    }
}
