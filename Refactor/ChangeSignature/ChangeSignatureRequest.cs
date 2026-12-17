namespace EditBear.Refactor;

internal class ChangeSignatureRequest : IRefactorStep
{
    public string Selector { get; set; } = string.Empty;
    public MethodEdit Operation { get; set; }
    public List<int> Order { get; set; } = [];
    public int ArgumentIndex { get; set; }
    public string GroupStart { get; set; } = string.Empty;
    public ArgumentReplacement? Replacement { get; set; }
    public string? NewMethodName { get; set; }
    public string Parameter { get; set; } = string.Empty;
    public string AddedParameterName { get; set; } = string.Empty;
    public string Argument { get; set; } = string.Empty;
}
