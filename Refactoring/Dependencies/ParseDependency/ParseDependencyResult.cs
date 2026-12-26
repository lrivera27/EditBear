namespace EditBear.Refactoring;

public class ParseDependencyResult
{
    public required ResolveDependencyTargetsRequest Selection { get; set; }
    public required string Type { get; set; }
    public bool Create { get; set; }
    public string? Argument { get; set; }
    public int? Position { get; set; }
    public string? Documentation { get; set; }
    public bool Context { get; set; }
    public required ReadTestUsageRequest Usage { get; set; }
    public FixtureOptions? Fixture { get; set; }
}
