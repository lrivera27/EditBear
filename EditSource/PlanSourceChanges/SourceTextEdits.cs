using EditBear.FileEdits;

namespace EditBear.EditSource;

internal class SourceTextEdits(SourceEditPlanner planSourceEdit)
{
    public PlannedSourceEdit Plan(EditSourceRequest request)
    {
        return planSourceEdit.Plan(request.SourcePath, source =>
        {
            var result = PlanText(source, request, 0, request.Changes.Count);
            if (result.Error.Length == 0 && result.RemainingSource == source)
            {
                result.Error = "The requested changes leave the source unchanged.";
            }

            return result;
        });
    }

    internal static SourceEditContent PlanText(string source, EditSourceRequest request, int start, int end)
    {
        var isVisualBasic = request.SourcePath.EndsWith(".vb", StringComparison.OrdinalIgnoreCase);
        var text = source;
        var newline = FileContent.GetLineBreak(source);
        var literals = new LiteralEdits(newline, isVisualBasic);
        var methods = new MethodBatch(isVisualBasic, literals);
        var index = start;
        while (index < end)
        {
            var change = request.Changes[index];
            var next = methods.EndOfGroup(request.Changes, index, end);
            var result = change.HasPattern || next > index + 1
                ? methods.Apply(text, request.Changes, index, next)
                : ApplySingle(text, change, index, literals, newline, isVisualBasic);
            if (result.Error.Length > 0)
            {
                return result;
            }

            text = result.RemainingSource;
            index = next;
        }

        return new SourceEditContent { RemainingSource = text };
    }

    private static SourceEditContent ApplySingle(
        string text,
        SourceChange change,
        int index,
        LiteralEdits literals,
        string newline,
        bool isVisualBasic)
    {
        var literal = change.Operation is EditOperation.Replace or EditOperation.ReplaceComment
            or EditOperation.Between or EditOperation.Before or EditOperation.After;
        var result = literal
            ? literals.Apply(text, change)
            : ApplyStructuralChange(text, change, newline, isVisualBasic);
        if (result.Error.Length > 0)
        {
            result.Error = $"{change.ChangeLabel(index)} {result.Error}";
        }

        return result;
    }

    private static SourceEditContent ApplyStructuralChange(string text, SourceChange change, string newline, bool isVisualBasic)
    {
        if (isVisualBasic)
        {
            return change.Operation switch
            {
                EditOperation.Body => VisualBasicSource.ReplaceBody(text, change.Find, change.Text, newline),
                EditOperation.AddMethod => VisualBasicSource.Add(text, change.Text, newline),
                EditOperation.Properties => VisualBasicSource.Properties(text, change.Properties, newline),
                EditOperation.AddDependency when change.DependencyPosition != null =>
                    new SourceEditContent { Error = "--position requires a C# constructor." },
                EditOperation.AddDependency => VisualBasicSource.AddDependency(text, change.Text, newline),
                EditOperation.Rename or EditOperation.Extract => VisualBasicRefactor.Execute(text, change, newline),
                _ => new SourceEditContent { Error = "Unknown edit operation." },
            };
        }

        return change.Operation switch
        {
            EditOperation.Body => CSharpMethod.ReplaceBody(text, change.Find, change.Text, newline),
            EditOperation.AddMethod => CSharpMembers.Add(text, change.Text, newline),
            EditOperation.Properties => CSharpMembers.Properties(text, change.Properties, newline),
            EditOperation.AddDependency => CSharpMembers.AddDependency(text, change.Text, newline, change.DependencyPosition),
            EditOperation.Extract => CSharpRefactor.Extract(text, change.Scope, change.Text, newline),
            _ => new SourceEditContent { Error = "Unknown edit operation." },
        };
    }
}
