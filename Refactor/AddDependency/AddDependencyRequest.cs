namespace EditBear.Refactor;

internal class AddDependencyRequest : IRefactorStep
{
    public string Target { get; set; } = string.Empty;
    public string Dependency { get; set; } = string.Empty;
    public int? Position { get; set; }
    public string? ParameterDoc { get; set; }
    public string Argument { get; set; } = string.Empty;
}
