using EditBear.Refactor;

namespace EditBear.AddDependency;

internal class AddDependencyRequest : IRefactorStep
{
    public string Target { get; set; } = string.Empty;
    public string Dependency { get; set; } = string.Empty;
    public string Argument { get; set; } = string.Empty;
}
