namespace EditBear.Refactor;

internal class SharedDependencyRequest : IRefactorStep
{
    public List<string> Targets { get; set; } = [];
    public string Dependency { get; set; } = string.Empty;
    public bool Create { get; set; }
    public bool ShowContext { get; set; }
    public List<string> TestInputs { get; set; } = [];
    public string FixtureName { get; set; } = string.Empty;
    public string EnvironmentKey { get; set; } = string.Empty;
}
