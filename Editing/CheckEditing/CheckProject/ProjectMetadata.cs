using Microsoft.CodeAnalysis;

namespace EditBear.Editing;

public class ProjectMetadata
{
    public List<MetadataReference> Original { get; set; } = [];
    public List<MetadataReference> Current { get; set; } = [];
}
