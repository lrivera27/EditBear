namespace EditBear.Discovery;

public class MappedProject
{
    public required string RelativePath { get; set; }
    public List<string> ProjectReferences { get; set; } = [];
    public List<string> PackageReferences { get; set; } = [];
}
