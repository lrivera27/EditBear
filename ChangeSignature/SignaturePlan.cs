namespace EditBear.ChangeSignature;

internal class SignaturePlan
{
    public string InterfaceName { get; set; } = string.Empty;
    public int Declarations { get; set; }
    public int Calls { get; set; }
    public int Replacements { get; set; }
    public string Error { get; set; } = string.Empty;
}
