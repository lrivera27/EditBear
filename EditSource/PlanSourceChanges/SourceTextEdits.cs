using EditBear.FileEdits;
using EditBear.Refactor;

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

    internal static int EndOfTextChanges(List<SourceChange> changes, int start)
    {
        // Adjacent text edits can leave incomplete syntax between replacements
        var next = changes.FindIndex(start, item => item.RequiresCSharpModel);
        return next < 0 ? changes.Count : next;
    }

    internal static string PlanText(EditedTree edit, EditSourceRequest request, int start, int end)
    {
        var source = edit.Text;
        var result = PlanText(source, request, start, end, edit);
        if (result.Error.Length > 0)
        {
            return result.Error;
        }

        edit.Parse(result.RemainingSource);
        return string.Empty;
    }

    internal static SourceEditContent PlanText(
        string source,
        EditSourceRequest request,
        int start,
        int end,
        EditedTree? file = null)
    {
        var isVisualBasic = request.SourcePath.EndsWith(".vb", StringComparison.OrdinalIgnoreCase);
        var text = source;
        var newline = FileContent.GetLineBreak(source);
        var literals = new LiteralEdits(newline, isVisualBasic, file);
        var methods = new MethodSelection(isVisualBasic);
        var replacements = new MethodBatch(isVisualBasic, literals, methods, file, newline);
        var index = start;
        while (index < end)
        {
            var change = request.Changes[index];
            var next = methods.EndOfGroup(request.Changes, index, end);
            var literalBatch = change.IsLiteral && (change.HasPattern || next > index + 1);
            var csharpBody = !isVisualBasic && change.Operation == EditOperation.Body;
            var result = literalBatch || csharpBody
                ? replacements.Apply(text, request.Changes, index, next)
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
        var result = change.IsLiteral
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
            EditOperation.AddMethod => CSharpMembers.Add(text, change.Text, newline),
            EditOperation.Properties => CSharpMembers.Properties(text, change.Properties, newline),
            EditOperation.AddDependency => CSharpMembers.AddDependency(text, change.Text, newline, change.DependencyPosition),
            EditOperation.Extract => CSharpRefactor.Extract(text, change.Scope, change.Text, newline),
            _ => new SourceEditContent { Error = "Unknown edit operation." },
        };
    }
}
