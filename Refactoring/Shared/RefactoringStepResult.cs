using EditBear.Writing;

namespace EditBear.Refactoring;

public class RefactoringStepResult
{
    public List<RefactoringEdit> Edits { get; set; } = [];
    public Dictionary<string, string> Replacements { get; set; } = new(SourcePaths.Comparer);
    public HashSet<string> FormatPaths { get; set; } = new(SourcePaths.Comparer);
    public List<SourceChange> Created { get; set; } = [];
    public List<BindingCheck> Checks { get; set; } = [];
    public List<string> Messages { get; set; } = [];
    public List<string> Summary { get; set; } = [];
    public List<string> PreferredOrder { get; set; } = [];
}
