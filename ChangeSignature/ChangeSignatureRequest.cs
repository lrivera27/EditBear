using EditBear.EditSource;

namespace EditBear.ChangeSignature;

internal class ChangeSignatureRequest
{
    public MethodSelector Selector { get; set; } = new(string.Empty);
    public MethodEdit Operation { get; set; }
    public string NewName { get; set; } = string.Empty;
    public int ArgumentIndex { get; set; }
    public string OldArgument { get; set; } = string.Empty;
    public string Parameter { get; set; } = string.Empty;
    public string Argument { get; set; } = string.Empty;
    public string Directory { get; set; } = ".";
    public bool Preview { get; set; }
}
