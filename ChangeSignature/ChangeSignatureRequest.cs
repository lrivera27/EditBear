using EditBear.Refactor;

namespace EditBear.ChangeSignature;

internal class ChangeSignatureRequest : IRefactorStep
{
    public string Selector { get; set; } = string.Empty;
    public MethodEdit Operation { get; set; }
    public List<int> Order { get; set; } = [];
    public int ArgumentIndex { get; set; }
    public string OldArgument { get; set; } = string.Empty;
    public string Parameter { get; set; } = string.Empty;
    public string Argument { get; set; } = string.Empty;
}
