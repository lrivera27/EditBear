using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace EditBear.Refactoring;

public class AddUsingUseCase(MemberRelations relations) : IUseCase<AddUsingRequest, RefactoringStepResult>
{
    public Result<RefactoringStepResult> Execute(AddUsingRequest request)
    {
        var tree = request.Import.Tree;
        var root = tree.GetCompilationUnitRoot();
        var model = request.Project.Model(tree);

        // Track every resolved identifier that could be shadowed by the import
        var checks = ExistingBindings(root, model);

        // Preserve the header and insert after the last existing using directive
        var import = $"using {request.Import.Namespace};";
        var position = root.Usings.LastOrDefault()?.FullSpan.End ?? Header(root);
        var newline = request.Project.Newline(root);
        var edit = RefactoringEdit.Insert(root, position, import + newline);
        var result = new RefactoringStepResult
        {
            Edits = [edit],
            Checks = checks,
            Messages = [import],
            Summary = [$"added {import}"]
        };

        return new Result<RefactoringStepResult>.Success(result);
    }

    private List<BindingCheck> ExistingBindings(CompilationUnitSyntax root, SemanticModel model)
    {
        var checks = new List<BindingCheck>();
        var identifiers = root
            .DescendantNodes()
            .OfType<SimpleNameSyntax>();

        foreach (var identifier in identifiers)
        {
            var symbol = relations.Resolve(model, identifier);

            if (symbol != null)
                checks.Add(new BindingCheck { Name = identifier, Symbol = symbol });
        }

        return checks;
    }

    private int Header(CompilationUnitSyntax root)
    {
        foreach (var trivia in root.GetLeadingTrivia())
        {
            if (trivia.GetStructure() is DocumentationCommentTriviaSyntax)
                return trivia.FullSpan.Start;
        }

        return root.SpanStart;
    }
}
