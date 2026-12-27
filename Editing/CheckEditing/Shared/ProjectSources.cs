using EditBear.Writing;
using Microsoft.CodeAnalysis;

namespace EditBear.Editing;

public class ProjectSources
{
    public required List<SourceChange> Files { get; set; }
    public required List<MetadataReference> Assemblies { get; set; }
    public required List<string> Dependencies { get; set; }
}
