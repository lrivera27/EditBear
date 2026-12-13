using EditBear.EditSource;
using EditBear.FileEdits;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.ChangeSignature;

internal class ChangeSignatureUseCase
{
    public FileEditResult Execute(ChangeSignatureRequest request, out SignaturePlan plan)
    {
        plan = Plan(request);
        if (plan.Error.Length > 0)
        {
            return new FileEditResult { Error = plan.Error };
        }

        return new ApplyFileEditsUseCase().Execute(plan.Files, request.Preview);
    }

    private static SignaturePlan Plan(ChangeSignatureRequest request)
    {
        var selector = request.Selector;
        if (string.IsNullOrEmpty(selector.Owner) || !SyntaxFacts.IsValidIdentifier(selector.Method)
            || !selector.HasSignature && request.Operation != MethodEdit.Rename
            || !Directory.Exists(request.Directory))
        {
            return new SignaturePlan { Error = "Select Type.Method(types) in an existing directory." };
        }

        var parts = request.Parameter.Split(' ');
        if (request.Operation == MethodEdit.AddParameter && (parts.Length != 2 || !IsIdentifier(parts[1])
            || !SignatureArgument.IsLiteral(parts[0], request.Argument)))
        {
            return new SignaturePlan { Error = "Add a bool, int or string parameter and a matching C# literal." };
        }

        if (request.Operation == MethodEdit.Rename && (!IsIdentifier(request.NewName)
            || SyntaxFacts.GetContextualKeywordKind(request.NewName) != SyntaxKind.None
            || SignatureTarget.IsImplicitName(request.NewName)))
        {
            return new SignaturePlan { Error = "Choose an unused, non-special C# method name." };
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
        var parameterName = request.Operation == MethodEdit.AddParameter ? parts[1] : string.Empty;
        var target = SignatureTarget.Resolve(methods, selector, parameterName, types);
        if (target == null)
        {
            return new SignaturePlan { Error = $"Choose a unique C# signature with supported calls. Run find {selector.Method} to review declarations." };
        }

        if (request.Operation == MethodEdit.ReplaceArgument && !target.CanReplaceArgument(request))
        {
            return new SignaturePlan { Error = "Choose a one-based argument and two distinct bool, int or string literals of its type." };
        }

        return PlanEdits(request, target, references);
    }

    private static SignaturePlan PlanEdits(
        ChangeSignatureRequest request,
        SignatureTarget target,
        List<SyntaxToken> references)
    {
        var callsOnly = request.Operation == MethodEdit.ReplaceArgument;
        var plan = new SignaturePlan { InterfaceName = target.InterfaceName };
        foreach (var group in references.GroupBy(token => token.SyntaxTree!))
        {
            var changes = new List<TextChange>();
            foreach (var token in group)
            {
                if (token.Parent is MethodDeclarationSyntax declaration)
                {
                    if (callsOnly || !target.Includes(declaration))
                    {
                        continue;
                    }

                    var parameters = declaration.ParameterList;
                    changes.Add(request.Operation == MethodEdit.Rename
                        ? new TextChange(token.Span, request.NewName)
                        : Append(parameters.CloseParenToken, parameters.Parameters.Count, request.Parameter));
                    plan.Declarations++;
                    continue;
                }

                var call = target.ResolveCall(token, out var selected);
                if (call == null)
                {
                    var line = token.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                    return new SignaturePlan { Error = $"Review unresolved '{request.Selector.Method}' at {group.Key.FilePath}:{line}. No files written." };
                }

                if (!selected)
                {
                    continue;
                }

                var arguments = call.ArgumentList;
                if (callsOnly)
                {
                    var expression = arguments.Arguments[request.ArgumentIndex].Expression;
                    if (expression is not LiteralExpressionSyntax literal || literal.Token.Text != request.OldArgument)
                    {
                        continue;
                    }

                    changes.Add(new TextChange(literal.Span, request.Argument));
                }
                else
                {
                    changes.Add(request.Operation == MethodEdit.Rename
                        ? new TextChange(token.Span, request.NewName)
                        : Append(arguments.CloseParenToken, arguments.Arguments.Count, request.Argument));
                }

                plan.Calls++;
            }

            if (changes.Count > 0)
            {
                plan.Files.Add(CSharpProject.PlanFile(group.Key, changes));
            }
        }

        if (callsOnly && plan.Calls == 0)
        {
            plan.Error = "No call sites matched the requested argument.";
        }

        return plan;
    }

    private static bool IsIdentifier(string name)
    {
        return SyntaxFacts.IsValidIdentifier(name) && SyntaxFactory.ParseToken(name).ValueText == name
            && SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None;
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
        foreach (var file in CSharpProject.Files(request.Directory))
        {
            var source = SourceFiles.Read(file.FullName);
            if (file.Extension.Equals(".vb", StringComparison.OrdinalIgnoreCase))
            {
                if (VisualBasicSource.MayReferenceMethod(source, selector.Method))
                {
                    return $"Review possible VB reference in '{file.FullName}'. Method edits require C# callers.";
                }

                continue;
            }

            if (!source.Contains(selector.Method) && !source.Contains(selector.Owner!)
                && (request.Operation != MethodEdit.Rename || !source.Contains(request.NewName))
                && !source.Contains("interface") && !source.Contains("global") && !source.Contains(':')
                && !source.Contains(@"\u") && !source.Contains(@"\U") && System.Text.Ascii.IsValid(source))
            {
                continue;
            }

            if (!CSharpProject.TryParse(source, file.FullName, out var root, out var error))
            {
                return error;
            }

            foreach (var token in root.DescendantTokens().Where(token => token.IsKind(SyntaxKind.IdentifierToken)))
            {
                if (token.Parent is BaseTypeDeclarationSyntax or TypeParameterSyntax or DelegateDeclarationSyntax
                    || token.Parent?.Parent is BaseTypeSyntax)
                {
                    types.Add(token);
                }

                if (request.Operation == MethodEdit.Rename && token.ValueText == request.NewName)
                {
                    return $"Review existing identifier '{request.NewName}' in '{file.FullName}'.";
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
