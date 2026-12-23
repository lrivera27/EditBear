using EditBear.ResolveSymbol;

namespace EditBear.Refactor;

internal class ProjectLoadOptions
{
    public SourceCompilation? Sources { get; set; }
    public bool ReplaceFramework { get; set; }
    public bool ExcludeTests { get; set; }
}
