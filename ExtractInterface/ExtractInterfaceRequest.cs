using EditBear.Refactor;

namespace EditBear.ExtractInterface;

internal class ExtractInterfaceRequest : IRefactorStep
{
    public string Source { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
}
