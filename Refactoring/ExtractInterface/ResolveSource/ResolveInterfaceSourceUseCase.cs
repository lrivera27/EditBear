using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class ResolveInterfaceSourceUseCase : IUseCase<RefactoringStepRequest, ResolveInterfaceSourceResult>
{
    private const string InvalidPaths = "Choose a class file and sibling interface file.";
    private const string InvalidSource = "Choose one public nonpartial class and a sibling interface.";

    public Result<ResolveInterfaceSourceResult> Execute(RefactoringStepRequest request)
    {
        // Resolve the source within the current compilation
        var project = request.Project;

        if (request.Arguments is not [_, var source, var target] || project.Tree(source) is not SyntaxTree tree)
            return new Result<ResolveInterfaceSourceResult>.Failure(InvalidPaths);

        var traversal = target
            .Split('/', '\\')
            .Contains("..");

        if (traversal || Path.GetExtension(target) != ".cs")
            return new Result<ResolveInterfaceSourceResult>.Failure(InvalidPaths);

        // A bare filename is relative to the class, an explicit path to the project
        var directory = Path.GetDirectoryName(tree.FilePath) ?? project.Root;
        var parent = Path.GetFileName(target) == target ? directory : project.Root;
        var destination = Path.GetFullPath(target, parent);
        var name = Path.GetFileNameWithoutExtension(target);

        if (!project.Identifier(name) || Path.GetDirectoryName(destination) != directory)
            return new Result<ResolveInterfaceSourceResult>.Failure(InvalidSource);

        // Exclude nested, partial and static classes
        var declaration = PublicClass(tree);

        if (declaration == null)
            return new Result<ResolveInterfaceSourceResult>.Failure(InvalidSource);

        // Check the new type name against all members, including implicit symbols
        var model = project.Model(tree);
        var owner = model.GetDeclaredSymbol(declaration);

        if (owner == null || owner.GetMembers(name).Length > 0)
            return new Result<ResolveInterfaceSourceResult>.Failure("The interface name conflicts with a class member.");

        var result = new ResolveInterfaceSourceResult
        {
            Declaration = declaration,
            Name = name,
            Destination = destination,
            Namespace = owner.ContainingNamespace.IsGlobalNamespace ? null : owner.ContainingNamespace.ToDisplayString()
        };

        return new Result<ResolveInterfaceSourceResult>.Success(result);
    }

    private ClassDeclarationSyntax? PublicClass(SyntaxTree tree)
    {
        var classes = tree
            .GetCompilationUnitRoot()
            .DescendantNodes()
            .OfType<ClassDeclarationSyntax>()
            .Where(node => node.Modifiers.Any(SyntaxKind.PublicKeyword))
            .Take(2)
            .ToList();

        if (classes is not [var type] || type.Parent is TypeDeclarationSyntax)
            return null;

        var unsupported = type.Modifiers.Any(SyntaxKind.PartialKeyword) || type.Modifiers.Any(SyntaxKind.StaticKeyword);

        return unsupported ? null : type;
    }
}
