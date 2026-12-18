namespace EditBear.Refactor;

internal class SignaturePlan
{
    public string InterfaceName { get; set; } = string.Empty;
    public int Declarations { get; set; }
    public int Calls { get; set; }
    public int Replacements { get; set; }
    public List<string> Context { get; set; } = [];
    public List<string> BindingNames { get; set; } = [];
    public List<string> ParameterSources { get; set; } = [];
    public string Error { get; set; } = string.Empty;
}
