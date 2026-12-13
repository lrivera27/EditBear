using EditBear.EditSource;
using EditBear.FileEdits;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace EditBear.AddDependency;

internal class AddDependencyUseCase
{
    public FileEditResult Execute(AddDependencyRequest request, out int calls)
    {
        var plans = Plan(request, out calls);
        return new ApplyFileEditsUseCase().Execute(plans, request.Preview);
    }

    private static List<PlannedSourceEdit> Plan(AddDependencyRequest request, out int calls)
    {
        calls = 0;
        if (!IsName(request.Target) || !IsName(request.Dependency) || !IsName(request.Argument)
            || request.Target == request.Dependency || !Directory.Exists(request.Directory))
        {
            return Failure("Use distinct simple C# types and a parameter name in an existing directory.");
        }

        TypeDeclarationSyntax? dependency;
        var references = new List<SyntaxToken>();
        try
        {
            var error = Collect(request, references, out dependency);
            if (error.Length > 0)
            {
                return Failure(error);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return Failure($"Search incomplete. {error.Message}");
        }

        var classes = references.Select(token => token.Parent).OfType<ClassDeclarationSyntax>().ToList();
        if (classes.Count != 1 || classes[0].Parent is not (CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)
            || classes[0].TypeParameterList != null || classes[0].Modifiers.Any(SyntaxKind.AbstractKeyword)
            || classes[0].Modifiers.Any(SyntaxKind.FileKeyword))
        {
            return Failure($"Choose one top-level, concrete, nongeneric C# class named '{request.Target}'.");
        }

        var target = classes[0];
        if (dependency != null && !CSharpProject.SameNamespace(target, dependency))
        {
            return Failure($"Choose a dependency in the namespace of '{request.Target}'.");
        }

        return PlanEdits(request, target, references, out calls);
    }

    private static List<PlannedSourceEdit> PlanEdits(
        AddDependencyRequest request,
        ClassDeclarationSyntax target,
        List<SyntaxToken> references,
        out int calls)
    {
        calls = 0;
        SourceEditContent AddDependency(string source)
        {
            var newline = FileContent.GetLineBreak(source);
            return CSharpMembers.AddDependency(source, request.Dependency, newline);
        }

        var constructor = target.Members.OfType<ConstructorDeclarationSyntax>()
            .FirstOrDefault(member => !member.Modifiers.Any(SyntaxKind.StaticKeyword));
        var parameterCount = constructor?.ParameterList.Parameters.Count ?? 0;
        var plans = new List<PlannedSourceEdit>();
        foreach (var group in references.GroupBy(token => token.SyntaxTree!))
        {
            var changes = new List<TextChange>();
            foreach (var token in group)
            {
                if (IsDeclaration(token, target))
                {
                    continue;
                }

                if (token.Parent is not IdentifierNameSyntax { Parent: ObjectCreationExpressionSyntax creation } name
                    || creation.Type != name || creation.ArgumentList is not { } arguments
                    || arguments.Arguments.Count != parameterCount || !CanForward(creation, target, request))
                {
                    var line = token.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                    return Failure($"Review unresolved '{request.Target}' at {group.Key.FilePath}:{line}. No files written.");
                }

                var position = arguments.CloseParenToken.GetPreviousToken().Span.End;
                var text = parameterCount == 0 ? request.Argument : ", " + request.Argument;
                changes.Add(new TextChange(new TextSpan(position, 0), text));
            }

            var declaresTarget = group.Key == target.SyntaxTree;
            if (declaresTarget || changes.Count > 0)
            {
                calls += changes.Count;
                plans.Add(CSharpProject.PlanFile(group.Key, changes, declaresTarget ? AddDependency : null));
            }
        }

        return plans;
    }

    private static bool IsDeclaration(SyntaxToken token, ClassDeclarationSyntax target)
    {
        return token.Parent switch
        {
            ClassDeclarationSyntax type => type == target,
            ConstructorDeclarationSyntax constructor => constructor.Parent == target,
            IdentifierNameSyntax { Parent: MethodDeclarationSyntax method } name => method.ReturnType == name,
            IdentifierNameSyntax { Parent: VariableDeclarationSyntax variable } name => variable.Type == name,
            IdentifierNameSyntax { Parent: PropertyDeclarationSyntax property } name => property.Type == name,
            _ => false,
        };
    }

    private static bool IsName(string name)
    {
        return SyntaxFacts.IsValidIdentifier(name) && SyntaxFactory.ParseToken(name).ValueText == name
            && SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None && SyntaxFacts.GetContextualKeywordKind(name) == SyntaxKind.None;
    }

    private static string Collect(
        AddDependencyRequest request,
        List<SyntaxToken> references,
        out TypeDeclarationSyntax? dependency)
    {
        dependency = null;
        foreach (var file in CSharpProject.Files(request.Directory))
        {
            var source = SourceFiles.Read(file.FullName);
            if (file.Extension.Equals(".vb", StringComparison.OrdinalIgnoreCase))
            {
                if (source.Contains(request.Target, StringComparison.OrdinalIgnoreCase))
                {
                    return $"Review possible VB reference in '{file.FullName}'. Adding a constructor dependency requires C# callers.";
                }

                continue;
            }

            if (!source.Contains(request.Target) && !source.Contains(request.Dependency)
                && !source.Contains(@"\u") && !source.Contains(@"\U") && System.Text.Ascii.IsValid(source))
            {
                continue;
            }

            if (!CSharpProject.TryParse(source, file.FullName, out var root, out var error))
            {
                return error;
            }

            var before = references.Count;
            foreach (var token in root.DescendantTokens().Where(token => token.IsKind(SyntaxKind.IdentifierToken)))
            {
                if (token.ValueText == request.Target)
                {
                    references.Add(token);
                }

                if (token.ValueText != request.Dependency
                    || token.Parent is not (BaseTypeDeclarationSyntax or DelegateDeclarationSyntax or TypeParameterSyntax))
                {
                    continue;
                }

                if (dependency != null || token.Parent is not TypeDeclarationSyntax type
                    || type.Parent is TypeDeclarationSyntax || type.TypeParameterList != null
                    || type.Modifiers.Any(SyntaxKind.FileKeyword) || type.Modifiers.Any(SyntaxKind.StaticKeyword))
                {
                    return $"Review ambiguous dependency '{request.Dependency}' in '{file.FullName}'.";
                }

                dependency = type;
            }

            if (references.Count > before && root.DescendantNodes().OfType<ImplicitObjectCreationExpressionSyntax>().Any())
            {
                return $"Review target-typed construction in '{file.FullName}'. Use explicit constructor calls.";
            }
        }

        return string.Empty;
    }

    private static bool CanForward(
        ObjectCreationExpressionSyntax creation,
        ClassDeclarationSyntax target,
        AddDependencyRequest request)
    {
        if (!CSharpProject.SameNamespace(creation, target)
            || creation.ArgumentList!.Arguments.Any(item => item.NameColon != null || item.RefKindKeyword.RawKind != 0))
        {
            return false;
        }

        var scope = creation.Ancestors().FirstOrDefault(node => node is BaseMethodDeclarationSyntax
            or AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax or QueryExpressionSyntax);
        if (scope is not BaseMethodDeclarationSyntax caller || caller is not (MethodDeclarationSyntax or ConstructorDeclarationSyntax))
        {
            return false;
        }

        return caller.ParameterList.Parameters.Any(item => item.Identifier.ValueText == request.Argument
            && item.Type?.ToString() == request.Dependency && item.Modifiers.Count == 0);
    }

    private static List<PlannedSourceEdit> Failure(string error)
    {
        return [new PlannedSourceEdit { Error = error }];
    }
}
