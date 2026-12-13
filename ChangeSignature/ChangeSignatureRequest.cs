using EditBear.EditSource;

namespace EditBear.ChangeSignature;

internal class ChangeSignatureRequest
{
    public MethodSelector Selector { get; set; } = new(string.Empty);
    public string Parameter { get; set; } = string.Empty;
    public string Argument { get; set; } = string.Empty;
    public string Directory { get; set; } = ".";
    public bool Preview { get; set; }
}
