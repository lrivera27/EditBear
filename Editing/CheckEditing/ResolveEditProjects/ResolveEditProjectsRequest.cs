using EditBear.Writing;

namespace EditBear.Editing;

public class ResolveEditProjectsRequest
{
    public List<SourceChange> Changes { get; set; } = [];
    public HashSet<string> CheckedPaths { get; set; } = new(SourcePaths.Comparer);
    public bool ProjectReferences { get; set; }
}
