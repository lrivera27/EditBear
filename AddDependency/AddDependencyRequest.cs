namespace EditBear.AddDependency;

internal class AddDependencyRequest
{
    public string Target { get; set; } = string.Empty;
    public string Dependency { get; set; } = string.Empty;
    public string Argument { get; set; } = string.Empty;
    public string Directory { get; set; } = string.Empty;
    public bool Preview { get; set; }
}
