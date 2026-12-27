namespace EditBear.Discovery;

public class MappedProject
{
    public required string RelativePath { get; set; }
    public IReadOnlyList<string> ProjectReferences { get; set; } = Array.Empty<string>();
    public IReadOnlyList<string> PackageReferences { get; set; } = Array.Empty<string>();
}
