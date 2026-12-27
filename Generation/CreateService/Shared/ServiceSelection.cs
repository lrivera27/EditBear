namespace EditBear.Generation;

public class ServiceSelection
{
    public required string ServiceName { get; set; }
    public required string Example { get; set; }
    public List<string>? Dependencies { get; set; }
    public string? Contract { get; set; }
    public string? Consumer { get; set; }
}
