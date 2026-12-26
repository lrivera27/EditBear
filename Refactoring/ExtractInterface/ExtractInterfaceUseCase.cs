using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class ExtractInterfaceUseCase
{
    public Result<RefactoringPlan> Execute(RefactoringPlan plan, List<string> args)
    {
        if (args.Count != 3 || plan.Tree(args[1]) is not SyntaxTree tree || Path.GetExtension(args[2]) != ".cs" || args[2].Split('/', '\\').Contains(".."))
        {
            return new Result<RefactoringPlan>.Failure("Choose a class file and sibling interface file.");
        }

        var root = tree.GetCompilationUnitRoot();
        var classes = root.DescendantNodes().OfType<ClassDeclarationSyntax>().Where(node => node.Modifiers.Any(SyntaxKind.PublicKeyword)).ToList();
        var name = Path.GetFileNameWithoutExtension(args[2]);
        var directory = Path.GetDirectoryName(tree.FilePath) ?? plan.Root;
        var destination = Path.GetFullPath(args[2], Path.GetFileName(args[2]) == args[2] ? directory : plan.Root);
        if (classes is not [var type] || type.Modifiers.Any(SyntaxKind.PartialKeyword) || type.Modifiers.Any(SyntaxKind.StaticKeyword) ||
            !plan.Identifier(name) || Path.GetDirectoryName(destination) != directory || type.Parent is TypeDeclarationSyntax)
        {
            return new Result<RefactoringPlan>.Failure("Choose one public nonpartial class and a sibling interface.");
        }

        var model = plan.Model(tree);
        var owner = model.GetDeclaredSymbol(type);
        if (owner == null || owner.GetMembers(name).Length > 0)
        {
            return new Result<RefactoringPlan>.Failure("The interface name conflicts with a class member.");
        }

        var newline = plan.Newline(root);
        var lines = root.Usings.Select(u => u.ToString()).ToList();
        if (owner?.ContainingNamespace.IsGlobalNamespace == false)
        {
            lines.Add($"namespace {owner.ContainingNamespace};");
            lines.Add("");
        }

        var generic = type.TypeParameterList?.ToString() ?? "";
        var constraints = string.Join(" ", type.ConstraintClauses);
        lines.Add($"public interface {name}{generic} {constraints}".TrimEnd());
        lines.Add("{");
        foreach (var member in type.Members.Where(m => m.Modifiers.Any(SyntaxKind.PublicKeyword) && !m.Modifiers.Any(SyntaxKind.StaticKeyword)))
        {
            var declaration = Declaration(member);
            if (declaration != null)
            {
                lines.Add("    " + declaration);
            }
        }

        lines.Add("}");
        var start = type.BaseList?.Span.End ?? type.ParameterList?.Span.End ?? type.TypeParameterList?.Span.End ?? type.Identifier.Span.End;
        var prefix = type.BaseList == null ? " : " : ", ";
        plan.Insert(type, start, prefix + name + generic);
        plan.Summary.Add($"extracted interface {name}");
        var text = string.Join(newline, lines) + newline;
        return Result<RefactoringPlan>.FromValidation(plan, plan.Create(destination, text, tree.FilePath));
    }

    private string? Declaration(MemberDeclarationSyntax member)
    {
        return member switch
        {
            MethodDeclarationSyntax m => $"{m.ReturnType} {m.Identifier}{m.TypeParameterList}{m.ParameterList} {string.Join(" ", m.ConstraintClauses)}".TrimEnd() + ";",
            PropertyDeclarationSyntax p => $"{p.Type} {p.Identifier} " + Accessors(p),
            IndexerDeclarationSyntax i => $"{i.Type} this{i.ParameterList} " + Accessors(i),
            EventDeclarationSyntax e => $"event {e.Type} {e.Identifier};",
            EventFieldDeclarationSyntax f => $"event {f.Declaration.Type} {string.Join(", ", f.Declaration.Variables.Select(v => v.Identifier))};",
            _ => null
        };
    }

    private string Accessors(BasePropertyDeclarationSyntax member)
    {
        var accessors = member.AccessorList?.Accessors.Where(a => a.Modifiers.Count == 0).Select(a => a.Keyword.Text + ";") ?? ["get;"];
        return "{ " + string.Join(" ", accessors) + " }";
    }
}
