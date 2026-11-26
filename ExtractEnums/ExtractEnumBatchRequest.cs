namespace EditBear.ExtractEnums;

public class ExtractEnumBatchRequest
{
    public List<ExtractEnumsRequest> Steps { get; set; } = [];
    public bool Preview { get; set; }
}
