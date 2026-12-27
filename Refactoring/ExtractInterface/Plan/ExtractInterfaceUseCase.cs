using EditBear.Writing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class ExtractInterfaceUseCase : IUseCase<ExtractInterfaceRequest, RefactoringStepResult>
{
    public Result<RefactoringStepResult> Execute(ExtractInterfaceRequest request)
    {
        var source = request.Source;
        var type = source.Declaration;
        var newline = request.Project.Newline(type);
        var generic = type.TypeParameterList?.ToString() ?? "";

        // Copy the public instance contract with the source file's line endings
        var text = RenderInterface(source, generic, newline);

        // Preserve the class encoding and refuse to overwrite a planned or existing file
        var created = request.Project.CreateFile(source.Destination, text, type.SyntaxTree.FilePath);

        if (created is not Result<SourceChange>.Success { Value: var file })
            return created.PropagateFailure<RefactoringStepResult>();

        // Append the interface after any primary constructor or existing base list
        var start = type.BaseList?.Span.End ?? type.ParameterList?.Span.End ?? type.TypeParameterList?.Span.End ?? type.Identifier.Span.End;
        var prefix = type.BaseList == null ? " : " : ", ";
        var edit = RefactoringEdit.Insert(type, start, prefix + source.Name + generic);
        var result = new RefactoringStepResult
        {
            Edits = [edit],
            Created = [file],
            Summary = [$"extracted interface {source.Name}"]
        };

        return new Result<RefactoringStepResult>.Success(result);
    }

    private string RenderInterface(ResolveInterfaceSourceResult source, string generic, string newline)
    {
        var type = source.Declaration;
        var root = type.SyntaxTree.GetCompilationUnitRoot();
        var lines = root.Usings
            .Select(directive => directive.ToString())
            .ToList();

        if (source.Namespace != null)
        {
            lines.Add($"namespace {source.Namespace};");
            lines.Add("");
        }

        var constraints = string.Join(" ", type.ConstraintClauses);
        var header = $"public interface {source.Name}{generic} {constraints}".TrimEnd();
        lines.Add(header);
        lines.Add("{");

        foreach (var member in type.Members)
        {
            var visible = member.Modifiers.Any(SyntaxKind.PublicKeyword) && !member.Modifiers.Any(SyntaxKind.StaticKeyword);

            if (!visible)
                continue;

            var declaration = Declaration(member);

            if (declaration != null)
                lines.Add("    " + declaration);
        }

        lines.Add("}");

        return string.Join(newline, lines) + newline;
    }

    private string? Declaration(MemberDeclarationSyntax member)
    {
        return member switch
        {
            MethodDeclarationSyntax m => $"{m.ReturnType} {m.Identifier}{m.TypeParameterList}{m.ParameterList} {string.Join(" ", m.ConstraintClauses)}".TrimEnd() + ";",
            PropertyDeclarationSyntax p => $"{p.Type} {p.Identifier} " + Accessors(p),
            IndexerDeclarationSyntax i => $"{i.Type} this{i.ParameterList} " + Accessors(i),
            EventDeclarationSyntax e => $"event {e.Type} {e.Identifier};",
            EventFieldDeclarationSyntax field => EventDeclaration(field),
            _ => null
        };
    }

    private string EventDeclaration(EventFieldDeclarationSyntax field)
    {
        var names = field.Declaration.Variables.Select(variable => variable.Identifier);

        return $"event {field.Declaration.Type} {string.Join(", ", names)};";
    }

    private string Accessors(BasePropertyDeclarationSyntax member)
    {
        var accessors = member.AccessorList?.Accessors
            .Where(a => a.Modifiers.Count == 0)
            .Select(a => a.Keyword.Text + ";") ?? ["get;"];

        return "{ " + string.Join(" ", accessors) + " }";
    }
}
