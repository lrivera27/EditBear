using EditBear.EditSource;
using EditBear.FileEdits;
using EditBear.Refactor;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.ImplementInterface;

internal class ImplementMethodUseCase(ApplyFileEditsUseCase apply)
{
    public FileEditResult Execute(
        string contractPath,
        string classPath,
        string selector,
        string body,
        bool preview)
    {
        var load = RefactorProject.Load(".", [], SourceScope.Project);
        if (load.Project is not { } project)
        {
            return new FileEditResult { Error = load.Error };
        }

        if (project.Incomplete.Length > 0)
        {
            return new FileEditResult { Error = project.Incomplete };
        }

        if (!File.Exists(contractPath) || !File.Exists(classPath)
            || project.Find(contractPath) is not { } contract || project.Find(classPath) is not { } target
            || contract == target)
        {
            return new FileEditResult { Error = "Choose separate existing interface and class files in the current C# project." };
        }

        var root = contract.GetCompilationUnitRoot();
        var selected = CSharpMethod.Find(root, selector, requireBody: false);
        if (selected.Node is not { } method)
        {
            return new FileEditResult { Error = selected.Error };
        }

        var model = project.Snapshot.GetSemanticModel(contract);
        var member = model.GetDeclaredSymbol(method);
        if (member == null || !Supported(method, member))
        {
            return new FileEditResult { Error = "Choose a simple abstract interface method with built-in types and ordinary parameters." };
        }

        var classes = target.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Where(type => type.Parent is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax).Take(2).ToList();
        var destination = project.Snapshot.GetSemanticModel(target);
        var name = Path.GetFileNameWithoutExtension(classPath);
        if (classes is not [var declaration] || declaration.Identifier.ValueText != name
            || declaration.Modifiers.Any(SyntaxKind.PartialKeyword) || declaration.BaseList?.Types.Count != 1
            || destination.GetDeclaredSymbol(declaration) is not { IsAbstract: false, IsGenericType: false } type
            || type.Interfaces is not [var direct] || !SymbolEqualityComparer.Default.Equals(direct, member.ContainingType))
        {
            return new FileEditResult { Error = $"Choose one concrete nonpartial class named '{name}' implementing only '{member.ContainingType}'." };
        }

        if (type.FindImplementationForInterfaceMember(member) != null)
        {
            return new FileEditResult { Error = $"'{name}' already implements '{member}'." };
        }

        var content = Insert(target, method, body);
        if (content.Error.Length > 0)
        {
            return new FileEditResult { Error = content.Error };
        }

        var changes = new SourceChanges();
        changes.Replace(target, content.RemainingSource);
        var error = project.Change(changes);
        if (error.Length > 0)
        {
            return new FileEditResult { Error = error };
        }

        // The concrete class must satisfy the contract after inserting the caller's statements
        var failure = project.Snapshot.Compilation.GetDiagnostics().FirstOrDefault(item => item.Severity == DiagnosticSeverity.Error);
        if (failure != null)
        {
            return new FileEditResult { Error = $"Cannot verify the implementation. {failure}" };
        }

        var plans = project.Plans();
        return apply.Execute(plans, preview);
    }

    private static bool Supported(MethodDeclarationSyntax method, IMethodSymbol member)
    {
        return method.Parent is InterfaceDeclarationSyntax { BaseList: null, TypeParameterList: null } contract
            && !contract.Modifiers.Any(SyntaxKind.PartialKeyword)
            && member is { IsAbstract: true, IsStatic: false, IsGenericMethod: false, DeclaredAccessibility: Accessibility.Public }
            && method.AttributeLists.Count == 0 && method.ReturnType is PredefinedTypeSyntax
            && method.ParameterList.Parameters.All(parameter => parameter.Type is PredefinedTypeSyntax
                && parameter.Modifiers.Count == 0 && parameter.AttributeLists.Count == 0 && parameter.Default == null);
    }

    private static SourceEditContent Insert(SyntaxTree target, MethodDeclarationSyntax method, string body)
    {
        var source = target.GetText().ToString();
        var newline = FileContent.GetLineBreak(source);
        var signature = $"public {method.ReturnType} {method.Identifier}{method.ParameterList}";
        var declaration = $"{signature}{newline}{{{newline}}}";
        var added = CSharpMembers.Add(source, declaration, newline);
        if (added.Error.Length > 0)
        {
            return added;
        }

        return CSharpMethod.ReplaceBody(added.RemainingSource, method.Identifier.ValueText, body, newline);
    }
}
